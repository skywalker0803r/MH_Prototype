using MH.Data;
using MH.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// MH ▸ Animation ▸ 4. Setup Character Model
    /// - 把 PlayerAnimationSet.characterModel 放進 Hunter（子物件「Model」），套上 Animator Controller，關閉 Root Motion
    /// - 加上 PlayerAnimator、AnimationEventRelay（必須和 Animator 同一個物件）
    /// - 在右手骨與上胸骨建立 Socket_Hand / Socket_Back，武器（WeaponPivot）交給 WeaponSocketSwitcher 依拔刀狀態切換
    /// - 隱藏膠囊替身（保留物件，移除 Model 即可回到替身模式）
    /// 可重複執行。
    /// </summary>
    public static class CharacterModelSetup
    {
        const string ModelName = "Model";

        [MenuItem("MH/Animation/4. Setup Character Model", priority = 104)]
        public static void Setup()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                EditorUtility.DisplayDialog("MH", "場景中找不到 PlayerController。請先執行 MH ▸ Rebuild Full Test Scene。", "OK");
                return;
            }

            var set = AssetDatabase.LoadAssetAtPath<PlayerAnimationSetSO>(AnimationPipeline.AnimationSetPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimationPipeline.ControllerPath);
            if (set == null || set.characterModel == null || controller == null)
            {
                EditorUtility.DisplayDialog("MH", "缺少 PlayerAnimationSet（含 Character Model）或 Animator Controller。\n請先執行步驟 1 ~ 3。", "OK");
                return;
            }

            var hunter = player.transform;
            var pso = new SerializedObject(player);

            // ── 移除舊模型，武器先移回替身 Visual 底下以免被一起刪掉 ──
            var visual = pso.FindProperty("visualRoot").objectReferenceValue as Transform;
            var pose = pso.FindProperty("weaponPose").objectReferenceValue as WeaponPoseDriver;
            var weaponRoot = pose != null ? pose.transform : null;

            var old = hunter.Find(ModelName);
            if (old != null)
            {
                if (weaponRoot != null && weaponRoot.IsChildOf(old) && visual != null)
                    Undo.SetTransformParent(weaponRoot, visual, "Setup Character Model");
                Undo.DestroyObjectImmediate(old.gameObject);
            }

            // ── 建立模型 ──
            var model = (GameObject)PrefabUtility.InstantiatePrefab(set.characterModel);
            Undo.RegisterCreatedObjectUndo(model, "Setup Character Model");
            model.name = ModelName;
            model.transform.SetParent(hunter, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (animator.avatar == null)
            {
                var avatarPath = AssetDatabase.GetAssetPath(set.characterModel);
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(avatarPath))
                    if (obj is Avatar av) { animator.avatar = av; break; }
            }

            if (animator.avatar == null || !animator.isHuman)
            {
                EditorUtility.DisplayDialog("MH", "角色沒有有效的 Humanoid Avatar。請先執行 1. Fix Mixamo Imports。", "OK");
                return;
            }

            HideBuiltInProps(model);

            var playerAnimator = model.AddComponent<PlayerAnimator>();
            var paso = new SerializedObject(playerAnimator);
            paso.FindProperty("animator").objectReferenceValue = animator;
            paso.FindProperty("animationSet").objectReferenceValue = set;
            paso.ApplyModifiedPropertiesWithoutUndo();

            model.AddComponent<AnimationEventRelay>();
            if (visual != null)
            {
                var oldRelay = visual.GetComponent<AnimationEventRelay>();
                if (oldRelay != null) Undo.DestroyObjectImmediate(oldRelay);
            }

            // ── 插槽 ──
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var back = animator.GetBoneTransform(HumanBodyBones.UpperChest)
                       ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                       ?? animator.GetBoneTransform(HumanBodyBones.Spine);

            if (hand == null || back == null)
            {
                EditorUtility.DisplayDialog("MH", "找不到右手或胸部骨骼（Avatar 對應有問題）。", "OK");
                return;
            }

            var handSocket = CreateSocket(hand, "Socket_Hand");
            var backSocket = CreateSocket(back, "Socket_Back");

            // ── 武器切換 ──
            var switcher = hunter.GetComponent<WeaponSocketSwitcher>();
            if (switcher == null) switcher = Undo.AddComponent<WeaponSocketSwitcher>(hunter.gameObject);
            var sso = new SerializedObject(switcher);
            sso.FindProperty("player").objectReferenceValue = player;
            sso.FindProperty("weaponRoot").objectReferenceValue = weaponRoot;
            sso.FindProperty("handSocket").objectReferenceValue = handSocket;
            sso.FindProperty("backSocket").objectReferenceValue = backSocket;
            sso.ApplyModifiedPropertiesWithoutUndo();

            // 依手指骨骼自動計算握劍角度（只在偏移還是預設值時，避免覆蓋你 Capture 過的數值）
            var weaponData = pso.FindProperty("weapon").objectReferenceValue as WeaponDataSO;
            if (weaponData != null && IsDefaultOffsets(weaponData))
                AutoFitGrip(animator, weaponData, model.transform);

            if (weaponRoot != null)
            {
                var weapon = weaponData;
                Undo.SetTransformParent(weaponRoot, backSocket, "Setup Character Model");
                if (weapon != null)
                {
                    weaponRoot.localPosition = weapon.backPositionOffset;
                    weaponRoot.localRotation = Quaternion.Euler(weapon.backEulerOffset);
                }
            }

            // ── 隱藏膠囊替身 ──
            if (visual != null)
            {
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                {
                    if (weaponRoot != null && r.transform.IsChildOf(weaponRoot)) continue;
                    Undo.RecordObject(r, "Hide Capsule");
                    r.enabled = false;
                }
            }

            pso.Update();
            pso.FindProperty("playerAnimator").objectReferenceValue = playerAnimator;
            pso.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(hunter.gameObject.scene);
            Selection.activeGameObject = model;
            Debug.Log("[MH] 角色模型設定完成。按 Play；若大劍握持角度不對，見 MIXAMO_SETUP.md「調整握劍位置」。");
        }

        // ───── 自動握劍 ─────

        static readonly Vector3 DefaultHandPos = new Vector3(0f, 0.08f, 0.02f);
        static readonly Vector3 DefaultBackPos = new Vector3(0.15f, 0.3f, -0.2f);

        static bool IsDefaultOffsets(WeaponDataSO w)
            => (w.handPositionOffset - DefaultHandPos).sqrMagnitude < 1e-6f && w.handEulerOffset == Vector3.zero
               && (w.backPositionOffset - DefaultBackPos).sqrMagnitude < 1e-6f;

        [MenuItem("MH/Animation/Auto-Fit Sword Grip", priority = 111)]
        static void AutoFitGripMenu()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            var model = player != null ? player.transform.Find(ModelName) : null;
            var animator = model != null ? model.GetComponent<Animator>() : null;
            if (animator == null || player.Weapon == null)
            {
                EditorUtility.DisplayDialog("MH", "請先執行 4. Setup Character Model。", "OK");
                return;
            }

            AutoFitGrip(animator, player.Weapon, model);
            var switcher = player.GetComponent<WeaponSocketSwitcher>();
            if (switcher != null) switcher.Attach(false);
        }

        /// <summary>
        /// 依角色 T-Pose 的手指骨骼算出握劍方向（存進 WeaponDataSO）：
        /// - 劍身方向 = 小指根 → 食指根（拳頭握住劍柄時，劍從虎口那一側伸出去）
        /// - 刃的方向 = 手指方向（指節對著刀刃）
        /// - 握把中心 = 手腕與中指根的中點
        /// 背上：握把在右肩後上方，劍身斜向左下（角色座標），劍面朝後。
        /// </summary>
        static void AutoFitGrip(Animator animator, WeaponDataSO weapon, Transform modelRoot)
        {
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            var little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            var middle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            var back = animator.GetBoneTransform(HumanBodyBones.UpperChest)
                       ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                       ?? animator.GetBoneTransform(HumanBodyBones.Spine);

            Undo.RecordObject(weapon, "Auto-Fit Sword Grip");

            if (hand != null && index != null && little != null && middle != null)
            {
                Vector3 bladeDir = (index.position - little.position).normalized;
                Vector3 fingers = (middle.position - hand.position).normalized;
                Vector3 flatNormal = Vector3.Cross(bladeDir, fingers).normalized;   // 劍面法線（WeaponPivot 的 Y）
                Vector3 grip = (hand.position + middle.position) * 0.5f;

                var worldRot = Quaternion.LookRotation(bladeDir, flatNormal);
                weapon.handPositionOffset = hand.InverseTransformPoint(grip);
                weapon.handEulerOffset = (Quaternion.Inverse(hand.rotation) * worldRot).eulerAngles;
            }
            else
            {
                Debug.LogWarning("[MH] 角色缺少手指骨骼，無法自動計算握劍角度，請在 Play 中手動調整後 Capture。");
            }

            if (back != null)
            {
                // 角色座標：+X = 右、+Y = 上、+Z = 前
                Vector3 rootRight = modelRoot.right, rootUp = modelRoot.up, rootFwd = modelRoot.forward;
                Vector3 bladeDir = (-rootRight * 0.45f - rootUp * 0.9f).normalized;          // 往左下
                Vector3 grip = back.position + rootRight * 0.2f + rootUp * 0.25f - rootFwd * 0.22f;
                var worldRot = Quaternion.LookRotation(bladeDir, -rootFwd);                     // 劍面朝後
                weapon.backPositionOffset = back.InverseTransformPoint(grip);
                weapon.backEulerOffset = (Quaternion.Inverse(back.rotation) * worldRot).eulerAngles;
            }

            EditorUtility.SetDirty(weapon);
            AssetDatabase.SaveAssets();
            Debug.Log($"[MH] 已依骨骼自動計算握劍：手 pos {weapon.handPositionOffset} rot {weapon.handEulerOffset}；背 pos {weapon.backPositionOffset} rot {weapon.backEulerOffset}");
        }

        static readonly string[] PropHints = { "sword", "shield", "prop", "weapon", "blade", "axe", "spear" };

        /// <summary>Mixamo 的「W/Prop」角色自帶武器 / 盾牌，會和我們的大劍重疊：依名稱隱藏。</summary>
        static void HideBuiltInProps(GameObject model)
        {
            var names = new System.Collections.Generic.List<string>();
            var hidden = new System.Collections.Generic.List<string>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                names.Add(r.name);
                var n = r.name.ToLowerInvariant();
                foreach (var hint in PropHints)
                {
                    if (!n.Contains(hint)) continue;
                    r.enabled = false;
                    hidden.Add(r.name);
                    break;
                }
            }

            Debug.Log($"[MH] 角色網格：{string.Join(", ", names)}" +
                      (hidden.Count > 0 ? $"\n已隱藏自帶道具：{string.Join(", ", hidden)}" : "\n（未偵測到自帶道具；若仍看到多一把劍，請改下載不含 Prop 的角色版本）"));
        }

        /// <summary>重建測試場景時呼叫：動畫資產已就緒才套用，否則安靜略過（維持膠囊）。</summary>
        public static void SetupIfAssetsReady()
        {
            var set = AssetDatabase.LoadAssetAtPath<PlayerAnimationSetSO>(AnimationPipeline.AnimationSetPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimationPipeline.ControllerPath);
            if (set != null && set.characterModel != null && controller != null) Setup();
        }

        static Transform CreateSocket(Transform bone, string name)
        {
            var existing = bone.Find(name);
            if (existing != null) return existing;

            var socket = new GameObject(name).transform;
            Undo.RegisterCreatedObjectUndo(socket.gameObject, "Setup Character Model");
            socket.SetParent(bone, false);
            socket.localPosition = Vector3.zero;
            socket.localRotation = Quaternion.identity;
            return socket;
        }

        [MenuItem("MH/Animation/Revert To Capsule", priority = 120)]
        static void RevertToCapsule()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null) return;

            var pso = new SerializedObject(player);
            var visual = pso.FindProperty("visualRoot").objectReferenceValue as Transform;
            var pose = pso.FindProperty("weaponPose").objectReferenceValue as WeaponPoseDriver;

            if (pose != null && visual != null)
            {
                Undo.SetTransformParent(pose.transform, visual, "Revert To Capsule");
                pose.transform.localPosition = new Vector3(0.38f, 0.4f, -0.05f);
                pose.transform.localRotation = Quaternion.Euler(135f, 0f, 0f);
            }

            var model = player.transform.Find(ModelName);
            if (model != null) Undo.DestroyObjectImmediate(model.gameObject);

            var switcher = player.GetComponent<WeaponSocketSwitcher>();
            if (switcher != null) Undo.DestroyObjectImmediate(switcher);

            if (visual != null)
            {
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true)) { Undo.RecordObject(r, "Show Capsule"); r.enabled = true; }
                if (visual.GetComponent<AnimationEventRelay>() == null) Undo.AddComponent<AnimationEventRelay>(visual.gameObject);
            }

            pso.Update();
            pso.FindProperty("playerAnimator").objectReferenceValue = null;
            pso.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
            Debug.Log("[MH] 已回到膠囊替身模式。");
        }
    }
}
