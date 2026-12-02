using System.Collections.Generic;
using MH.Data;
using MH.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// MH ▸ Animation ▸ 3. Build Animator Controller
    /// 依 PlayerAnimationSet 產生 Assets/Animations/Player/MH_Player.controller：
    /// - 參數：Speed（m/s，移動 BlendTree 用）、ActionSpeed（拉伸播放速度）
    /// - 狀態：Loco_Sheathed / Loco_Drawn（1D BlendTree）、Draw、Sheathe、Roll、Exhausted、Hit_*、每招攻擊（名稱 = actionId）
    /// - 沒有任何轉換線：由 PlayerAnimator 以 CrossFade 切換。
    /// 重複執行會「就地」清空重建（保留資產 GUID，場景引用不會斷）。
    /// </summary>
    public static class AnimatorControllerBuilder
    {
        [MenuItem("MH/Animation/3. Build Animator Controller", priority = 103)]
        public static void Build()
        {
            var set = AssetDatabase.LoadAssetAtPath<PlayerAnimationSetSO>(AnimationPipeline.AnimationSetPath);
            if (set == null)
            {
                EditorUtility.DisplayDialog("MH", "找不到 PlayerAnimationSet。請先執行 2. Auto-Fill Animation Set。", "OK");
                return;
            }

            EditorAssetUtil.EnsureFolder(AnimationPipeline.ControllerFolder);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimationPipeline.ControllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(AnimationPipeline.ControllerPath);
            else
                Clear(controller);

            controller.AddParameter(AnimStates.SpeedParam, AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = AnimStates.ActionSpeedParam,
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f,
            });

            var sm = controller.layers[0].stateMachine;
            var locomotion = AssetDatabase.LoadAssetAtPath<PlayerLocomotionConfigSO>("Assets/Data/Player/PlayerLocomotionConfig.asset");
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponDataSO>(AnimationPipeline.WeaponFolder + "/GS_Weapon.asset");

            float walk = locomotion != null ? locomotion.walkSpeed : 1.8f;
            float jog = locomotion != null ? locomotion.jogSpeed : 4.2f;
            float sprint = locomotion != null ? locomotion.sprintSpeed : 6.5f;
            float drawnWalk = weapon != null ? weapon.drawnWalkSpeed : 1.7f;

            var created = new List<string>();

            var sheathedLoco = AddBlend(controller, AnimStates.LocoSheathed,
                (set.idle, 0f), (set.walk, walk), (set.jog, jog), (set.sprint, sprint));
            if (sheathedLoco != null) { sm.defaultState = sheathedLoco; created.Add(AnimStates.LocoSheathed); }

            if (AddBlend(controller, AnimStates.LocoDrawn, (set.drawnIdle, 0f), (set.drawnWalk, drawnWalk)) != null)
                created.Add(AnimStates.LocoDrawn);

            AddAction(sm, AnimStates.Draw, set.draw, created);
            AddAction(sm, AnimStates.Sheathe, set.sheathe, created);
            AddAction(sm, AnimStates.Roll, set.roll, created);
            AddAction(sm, AnimStates.Exhausted, set.exhausted, created);
            AddAction(sm, AnimStates.HitFlinch, set.hitFlinch, created);
            AddAction(sm, AnimStates.HitKnockback, set.hitKnockback, created);
            AddAction(sm, AnimStates.HitKnockdown, set.hitKnockdown, created);
            AddAction(sm, AnimStates.GetUp, set.getUp, created);
            AddAction(sm, AnimStates.Drink, set.drink, created);

            if (set.attacks != null)
            {
                foreach (var entry in set.attacks)
                {
                    if (entry.action == null || entry.clip == null) continue;
                    if (AddAction(sm, entry.action.actionId, entry.clip, created))
                    {
                        entry.action.animStateName = entry.action.actionId;
                        EditorUtility.SetDirty(entry.action);
                    }
                }
            }

            // 預設狀態：沒有移動動畫時用第一個狀態
            if (sm.defaultState == null && sm.states.Length > 0) sm.defaultState = sm.states[0].state;

            LayoutStates(sm);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            // 場景中已設定好的 PlayerAnimator 自動指向這個 Controller
            foreach (var pa in Resources.FindObjectsOfTypeAll<PlayerAnimator>())
            {
                if (EditorUtility.IsPersistent(pa)) continue;   // 只處理場景中的物件
                if (pa.Animator != null && pa.Animator.runtimeAnimatorController != controller)
                {
                    Undo.RecordObject(pa.Animator, "Assign Animator Controller");
                    pa.Animator.runtimeAnimatorController = controller;
                }
            }

            Selection.activeObject = controller;
            Debug.Log($"[MH] Animator Controller 已產生：{AnimationPipeline.ControllerPath}\n狀態：{string.Join(", ", created)}");
        }

        static void Clear(AnimatorController controller)
        {
            var sm = controller.layers[0].stateMachine;
            foreach (var child in sm.states) sm.RemoveState(child.state);
            foreach (var sub in sm.stateMachines) sm.RemoveStateMachine(sub.stateMachine);

            controller.parameters = new AnimatorControllerParameter[0];

            // 移除舊的 BlendTree 子資產
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(AnimationPipeline.ControllerPath))
                if (obj is BlendTree) Object.DestroyImmediate(obj, true);
        }

        static AnimatorState AddBlend(AnimatorController controller, string name, params (AnimationClip clip, float threshold)[] children)
        {
            var valid = new List<(AnimationClip clip, float threshold)>();
            foreach (var c in children) if (c.clip != null) valid.Add(c);
            if (valid.Count == 0) return null;

            var sm = controller.layers[0].stateMachine;
            if (valid.Count == 1)
            {
                var single = sm.AddState(name);
                single.motion = valid[0].clip;
                return single;
            }

            var state = controller.CreateBlendTreeInController(name, out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = AnimStates.SpeedParam;
            tree.useAutomaticThresholds = false;
            foreach (var c in valid) tree.AddChild(c.clip, c.threshold);
            return state;
        }

        static bool AddAction(AnimatorStateMachine sm, string name, AnimationClip clip, List<string> created)
        {
            if (clip == null) return false;
            foreach (var existing in sm.states)
                if (existing.state.name == name) return false;

            var state = sm.AddState(name);
            state.motion = clip;
            state.speedParameterActive = true;
            state.speedParameter = AnimStates.ActionSpeedParam;
            state.writeDefaultValues = true;
            created.Add(name);
            return true;
        }

        static void LayoutStates(AnimatorStateMachine sm)
        {
            var states = sm.states;
            for (int i = 0; i < states.Length; i++)
            {
                states[i].position = new Vector3(250f + (i % 4) * 230f, 60f + (i / 4) * 70f, 0f);
            }
            sm.states = states;
        }
    }
}
