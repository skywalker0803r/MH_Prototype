using MH.Monster;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Monster ▸ Ground Monsters（修正怪物浮空）
    ///
    /// 與獵人相同的貼地做法：
    ///   CharacterController 底部 = 角色根物件原點；模型原點（素材本身就在腳底）直接放在這個位置，
    ///   之後的高度完全交給 CharacterController + 重力（踩在地形上），動畫只在原地播放。
    ///
    /// 之前生成龍時用 Renderer.bounds 去「量腳底」再把模型抬高，但蒙皮網格的 bounds 不準，模型就被抬到半空。
    /// 素材包自己的展示場景也是把龍直接擺在 y = 0，所以不需要量，對齊原點即可。
    /// </summary>
    public static class MonsterGrounding
    {
        [MenuItem("MH/Monster/Ground Monsters（修正怪物浮空）", priority = 203)]
        static void Menu()
        {
            int count = 0;
            foreach (var ma in Object.FindObjectsByType<MonsterAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (Align(ma, out string log)) count++;
                Debug.Log(log, ma);
                EditorSceneManager.MarkSceneDirty(ma.gameObject.scene);
            }
            if (count == 0) Debug.Log("[MH] 沒有需要調整的怪物模型。");
        }

        /// <summary>把怪物模型的原點（腳底）對齊 CharacterController 底部（扣掉 Skin Width）。回傳是否有調整。</summary>
        public static bool Align(MonsterAnimator monster, out string log)
        {
            log = $"[MH] {monster.name}：";
            var animator = monster.Animator != null ? monster.Animator : monster.GetComponentInChildren<Animator>();
            if (animator == null) { log += "找不到 Animator，略過。"; return false; }

            var model = animator.transform;
            var root = monster.transform;
            if (model == root) { log += "模型與根物件相同，無法單獨移動，略過。"; return false; }

            // CharacterController 底部（根物件的區域座標），再往下扣 Skin Width：CC 站在地上時會浮起這段距離
            float bottomLocal = 0f;
            var cc = root.GetComponent<CharacterController>();
            if (cc != null)
                bottomLocal = cc.center.y - cc.height * 0.5f - cc.skinWidth;

            Vector3 targetWorld = root.TransformPoint(new Vector3(0f, bottomLocal, 0f));
            Vector3 before = model.position;
            Vector3 after = new Vector3(targetWorld.x, targetWorld.y, targetWorld.z);

            if ((after - before).sqrMagnitude < 0.0001f) { log += "模型已在腳底位置，不需調整。"; return false; }

            Undo.RecordObject(model, "Ground Monster");
            model.position = after;
            EditorUtility.SetDirty(model);

            log += $"模型原點對齊碰撞體底部：高度 {before.y - root.position.y:+0.00;-0.00} → {after.y - root.position.y:+0.00;-0.00} m（同獵人做法）";
            return true;
        }
    }
}
