using System.Collections.Generic;
using System.Linq;
using MH.Data;
using MH.Hunt;
using MH.Monster;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Hunt ▸ Setup Hunt In Current Scene（建立狩獵流程）
    /// 在目前場景建立 [Hunt]：
    ///   - HuntManager（任務規則）+ HuntHUD（正式 HUD）
    ///   - Camp：營地 = 獵人目前位置（力盡後在這裡重生）
    ///   - RetreatPoints：怪物逃跑的 3 個區域（自動挑選：在邊界內、離出生點遠、彼此分散、避開樹木岩石與水池）
    ///   - 任務資產 Assets/Data/Quests/Quest_&lt;怪物&gt;.asset（已存在就沿用，不覆蓋你調過的數值）
    ///   - 打擊感 [Feedback]（同 MH ▸ Feedback ▸ Setup Hit Feedback）
    ///   - 道具：獵人的道具欄與回復藥（同 MH ▸ Items ▸ Setup Items）
    /// 可重複執行（會先刪掉舊的 [Hunt]）。區域位置可以直接在 Scene 拖曳調整（橘色圓圈）。
    /// </summary>
    public static class HuntSetup
    {
        const string RootName = "[Hunt]";
        const string QuestFolder = "Assets/Data/Quests";

        [MenuItem("MH/Hunt/Setup Hunt In Current Scene（建立狩獵流程）", priority = 500)]
        public static void Setup()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            var monster = Object.FindAnyObjectByType<MonsterController>();
            if (player == null || monster == null)
            {
                EditorUtility.DisplayDialog("MH", "場景中需要一個獵人（PlayerController）和一隻怪物（MonsterController）。", "OK");
                return;
            }

            var scene = player.gameObject.scene;
            var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);

            // ── 任務資產 ──
            var monsterData = monster.Data;
            string key = monsterData != null ? monsterData.name.Replace("_Data", string.Empty) : monster.name;
            var quest = EditorAssetUtil.LoadOrCreate<HuntQuestSO>(QuestFolder, $"Quest_{key}", out bool created);
            if (created)
            {
                string target = monsterData != null ? monsterData.displayName : monster.name;
                quest.questName = "叢林的夢魘";
                quest.objective = $"討伐{target}";
                EditorUtility.SetDirty(quest);
                AssetDatabase.SaveAssets();
            }

            // ── 場景物件 ──
            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Setup Hunt");

            var camp = new GameObject("Camp").transform;
            camp.SetParent(root.transform, false);
            camp.SetPositionAndRotation(player.transform.position, player.transform.rotation);

            var areaRoot = new GameObject("RetreatPoints").transform;
            areaRoot.SetParent(root.transform, false);
            var points = PickRetreatPoints(monster.transform.position, player.transform.position, 3);
            var areas = new List<Transform>();
            for (int i = 0; i < points.Count; i++)
            {
                var t = new GameObject($"Area_{(char)('A' + i)}").transform;
                t.SetParent(areaRoot, false);
                t.position = points[i];
                areas.Add(t);
            }

            var manager = root.AddComponent<HuntManager>();
            var mso = new SerializedObject(manager);
            mso.FindProperty("quest").objectReferenceValue = quest;
            mso.FindProperty("player").objectReferenceValue = player;
            mso.FindProperty("target").objectReferenceValue = monster;
            mso.FindProperty("camp").objectReferenceValue = camp;
            var arr = mso.FindProperty("retreatPoints");
            arr.arraySize = areas.Count;
            for (int i = 0; i < areas.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = areas[i];
            mso.ApplyModifiedPropertiesWithoutUndo();

            var hud = root.AddComponent<HuntHUD>();
            var hso = new SerializedObject(hud);
            hso.FindProperty("manager").objectReferenceValue = manager;
            hso.ApplyModifiedPropertiesWithoutUndo();

            // 道具（回復藥）
            ItemSetup.SetupOnPlayer();

            // 打擊感（特效、音效、刀光）
            FeedbackSetup.SetupInScene();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = root;

            Debug.Log($"[MH] 狩獵流程建立完成：{quest.questName}（{quest.objective}）。" +
                      $"營地 = 獵人目前位置，逃跑區域 {areas.Count} 個（Scene 中橘色圓圈，可拖曳調整）。" +
                      $"任務設定：{AssetDatabase.GetAssetPath(quest)}");
        }

        // ───────── 自動挑選逃跑區域 ─────────

        static List<Vector3> PickRetreatPoints(Vector3 monsterPos, Vector3 playerPos, int count)
        {
            var terrain = Object.FindAnyObjectByType<Terrain>();
            Physics.SyncTransforms();

            // 可活動範圍：邊界牆的中心與最近距離；沒有牆時用地形大小估計
            Vector3 center;
            float radius;
            var walls = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                .Where(b => b.name.StartsWith("Wall_")).Select(b => b.transform.position).ToList();
            if (walls.Count >= 8)
            {
                center = walls.Aggregate(Vector3.zero, (a, b) => a + b) / walls.Count;
                radius = walls.Min(w => Flat(w - center).magnitude);
            }
            else if (terrain != null)
            {
                var size = terrain.terrainData.size;
                center = terrain.transform.position + new Vector3(size.x * 0.5f, 0f, size.z * 0.5f);
                radius = Mathf.Min(size.x, size.z) * 0.4f;
            }
            else
            {
                center = (monsterPos + playerPos) * 0.5f;
                radius = 40f;
            }

            Bounds? pond = null;
            var water = GameObject.Find("Pond_Water");
            if (water != null && water.TryGetComponent<Renderer>(out var wr))
            {
                var b = wr.bounds;
                b.Expand(new Vector3(6f, 50f, 6f));
                pond = b;
            }

            // 候選點：兩圈環狀取樣
            var candidates = new List<Vector3>();
            foreach (float ring in new[] { 0.45f, 0.65f })
            {
                for (int i = 0; i < 20; i++)
                {
                    float a = i * Mathf.PI * 2f / 20f;
                    var p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius * ring);
                    if (terrain != null) p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
                    if (pond.HasValue && pond.Value.Contains(p)) continue;
                    if (Blocked(p)) continue;
                    candidates.Add(p);
                }
            }

            // 最遠點取樣：第一個離怪物出生點最遠，之後每個都離已選的點（含出生點、營地）最遠
            var chosen = new List<Vector3>();
            var avoid = new List<Vector3> { monsterPos, playerPos };
            for (int n = 0; n < count && candidates.Count > 0; n++)
            {
                Vector3 best = candidates[0];
                float bestScore = -1f;
                foreach (var c in candidates)
                {
                    float score = float.MaxValue;
                    foreach (var q in avoid) score = Mathf.Min(score, Flat(c - q).magnitude);
                    foreach (var q in chosen) score = Mathf.Min(score, Flat(c - q).magnitude);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = c;
                    }
                }
                chosen.Add(best);
                candidates.Remove(best);
            }

            if (chosen.Count == 0)
                Debug.LogWarning("[MH] 找不到適合的逃跑區域（被樹木 / 岩石擋住）。請在 [Hunt]/RetreatPoints 底下手動建立空物件並指定給 HuntManager。");
            return chosen;
        }

        /// <summary>周圍 5 m 內有樹木 / 岩石等實心碰撞體（忽略地形與角色）。</summary>
        static bool Blocked(Vector3 p)
        {
            foreach (var col in Physics.OverlapSphere(p + Vector3.up * 3f, 5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (col is TerrainCollider || col is CharacterController) continue;
                if (col.name.StartsWith("Wall_")) continue;
                return true;
            }
            return false;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
