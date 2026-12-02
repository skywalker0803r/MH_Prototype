using System.Collections.Generic;
using System.Linq;
using System.Text;
using MH.Enemy;
using MH.Monster;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Cleanup ▸ Remove Placeholder Primitives
    /// 移除原型期用 Cube / Sphere / Cylinder / Capsule / Plane 拼出來的替身：
    ///   - 舊測試地板、柱子、牆（叢林地形已取代）
    ///   - 方塊訓練木樁（含地面預警圈）、方塊岩顎龍
    ///   - 獵人的膠囊替身與「鼻子」（已有角色模型時）
    ///   - 三個 Cube 拼的大劍 → 換成程式產生的大劍網格（判定點不動）
    ///   - 其餘任何還在用內建基本形狀網格的 Renderer（只拿掉外觀，保留物件與碰撞）
    /// 執行對象：Jungle_Arena（正式狩獵場景）。完成後存檔，並把純方塊的 SampleScene 從 Build 清單移除（檔案保留）。
    /// </summary>
    public static class PlaceholderCleanup
    {
        const string ArenaScene = "Assets/Scenes/Jungle_Arena.unity";
        const string LegacyTestScene = "Assets/Scenes/SampleScene.unity";
        const string Day1Root = "[Day1 Test]";

        static readonly string[] JunkNames = { "Ground", "Pillar_A", "Pillar_B", "Wall", "TrainingDummy", "Rockjaw" };
        static readonly HashSet<string> PrimitiveMeshNames = new HashSet<string> { "Cube", "Sphere", "Capsule", "Cylinder", "Plane", "Quad" };

        [MenuItem("MH/Cleanup/Remove Placeholder Primitives（移除方塊・圓球替身）", priority = 400)]
        public static void RunOnArena()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = SceneManager.GetActiveScene();
            if (scene.path != ArenaScene)
                scene = EditorSceneManager.OpenScene(ArenaScene, OpenSceneMode.Single);

            string report = CleanCurrentScene();
            EditorSceneManager.SaveScene(scene);
            RemoveFromBuildSettings(LegacyTestScene);

            Debug.Log(report);
        }

        /// <summary>清理目前開啟的場景（Rebuild / 叢林建置流程也會呼叫）。回傳報告文字。</summary>
        public static string CleanCurrentScene()
        {
            var scene = SceneManager.GetActiveScene();
            var log = new StringBuilder($"[MH] 替身清理（{scene.name}）：\n");

            // ── 1. 舊測試物件、木樁、方塊怪物 ──
            foreach (var dummy in Object.FindObjectsByType<DummyController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Remove(dummy.gameObject, log);
            foreach (var pose in Object.FindObjectsByType<MonsterPoseDriver>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Remove(pose.GetComponentInParent<MonsterController>() != null ? pose.GetComponentInParent<MonsterController>().gameObject : pose.gameObject, log);

            var day1 = scene.GetRootGameObjects().FirstOrDefault(g => g.name == Day1Root);
            if (day1 != null)
            {
                foreach (var name in JunkNames)
                {
                    var t = day1.transform.Find(name);
                    if (t != null) Remove(t.gameObject, log);
                }

                // 留下來的（例如夢魘角龍）移到場景根目錄，再刪掉空的 [Day1 Test]
                for (int i = day1.transform.childCount - 1; i >= 0; i--)
                {
                    var child = day1.transform.GetChild(i);
                    Undo.SetTransformParent(child, null, "Remove Placeholders");
                    log.AppendLine($"  ↳ 保留並移到根目錄：{child.name}");
                }
                Remove(day1, log);
            }

            // ── 2. 獵人：膠囊替身、大劍 ──
            var player = Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            if (player != null)
            {
                var pso = new SerializedObject(player);
                var visual = pso.FindProperty("visualRoot").objectReferenceValue as Transform;
                bool hasModel = player.transform.Find("Model") != null;

                if (visual != null && hasModel)
                {
                    var nose = visual.Find("Nose");
                    if (nose != null) Remove(nose.gameObject, log);
                    StripPrimitiveVisual(visual.gameObject, log);
                }
                else if (!hasModel)
                {
                    log.AppendLine("  ⚠ 獵人還沒有角色模型（Model），保留膠囊替身以免角色隱形。");
                }

                var weaponPose = pso.FindProperty("weaponPose").objectReferenceValue as WeaponPoseDriver;
                if (weaponPose != null)
                {
                    GreatswordMeshFactory.ApplyTo(weaponPose.transform);
                    log.AppendLine("  ✓ 大劍：三個 Cube → 程式產生的大劍網格（Assets/Art/Weapons/Greatsword/）");
                }
            }

            // ── 3. 掃描：其餘仍使用內建基本形狀網格的外觀 ──
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mf == null || mf.gameObject.scene != scene || !IsBuiltInPrimitive(mf.sharedMesh)) continue;
                StripPrimitiveVisual(mf.gameObject, log);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            return log.ToString();
        }

        static bool IsBuiltInPrimitive(Mesh mesh)
        {
            if (mesh == null || !PrimitiveMeshNames.Contains(mesh.name)) return false;
            return AssetDatabase.GetAssetPath(mesh) == "Library/unity default resources";
        }

        /// <summary>拿掉 MeshRenderer + MeshFilter（物件本身與其他元件保留）。</summary>
        static void StripPrimitiveVisual(GameObject go, StringBuilder log)
        {
            var mr = go.GetComponent<MeshRenderer>();
            var mf = go.GetComponent<MeshFilter>();
            if (mr == null && mf == null) return;
            if (mr != null) Undo.DestroyObjectImmediate(mr);
            if (mf != null) Undo.DestroyObjectImmediate(mf);
            log.AppendLine($"  ✓ 移除外觀：{Path(go.transform)}");
        }

        static void Remove(GameObject go, StringBuilder log)
        {
            if (go == null) return;
            log.AppendLine($"  ✓ 刪除：{Path(go.transform)}");
            Undo.DestroyObjectImmediate(go);
        }

        static string Path(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        static void RemoveFromBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.RemoveAll(s => s.path == path) > 0)
            {
                EditorBuildSettings.scenes = scenes.ToArray();
                Debug.Log($"[MH] 已將 {path} 從 Build Settings 移除（檔案保留，可當純方塊測試場景）。");
            }
        }
    }
}
