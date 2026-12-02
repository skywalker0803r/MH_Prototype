using System.Collections.Generic;
using MH.Core;
using MH.Data;
using UnityEngine;

namespace MH.Monster
{
    /// <summary>
    /// 怪物模型動畫（IMonsterVisual 的 Animator 版本）。
    /// - 移動：Locomotion BlendTree（參數 Speed = m/s）
    /// - 攻擊：同一支 clip 分三段（預備 / 出手 / 收招）各自拉伸到 AI 的時間軸 → AI 的時機永遠為主
    /// - 衝撞：出手段改播跑步循環
    /// - 頓幀：LocalClock 凍結時 animator.speed = 0
    /// - lockRootBoneXZ：每幀把根骨骼的水平位移歸零，動畫原地播放，位移完全由 MonsterMotor 控制
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public class MonsterAnimator : MonoBehaviour, IMonsterVisual
    {
        public const string LocomotionState = "Locomotion";
        public const string FlinchState = "Flinch";
        public const string DownState = "Down";
        public const string DieState = "Die";
        public const string SpeedParam = "Speed";
        public const string ActionSpeedParam = "ActionSpeed";

        static readonly int SpeedId = Animator.StringToHash(SpeedParam);
        static readonly int ActionSpeedId = Animator.StringToHash(ActionSpeedParam);
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] Animator animator;
        [SerializeField] MonsterAnimationSetSO animationSet;
        [SerializeField] float defaultFade = 0.15f;
        [SerializeField] float speedDampTime = 0.15f;
        [Tooltip("根骨骼（素材的 Root）。動畫若帶水平位移，會在這裡被歸零。")]
        [SerializeField] Transform rootBone;
        [SerializeField] bool lockRootBoneXZ = true;
        [Tooltip("眼睛 / 發光部位（可留空）：預告與憤怒時改變發光色")]
        [SerializeField] Renderer[] glowRenderers = System.Array.Empty<Renderer>();

        readonly Dictionary<string, float> _lengths = new();
        LocalClock _clock;
        MonsterDataSO _data;
        Vector3 _rootBindPos;
        string _current;
        MonsterPose _pose = MonsterPose.Locomotion;
        MaterialPropertyBlock _mpb;

        public bool IsReady => animator != null && animator.runtimeAnimatorController != null && animationSet != null;
        public Animator Animator => animator;
        public MonsterAnimationSetSO AnimationSet => animationSet;

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            if (rootBone != null) _rootBindPos = rootBone.localPosition;
            _mpb = new MaterialPropertyBlock();
            BuildTable();
        }

        void OnDestroy()
        {
            if (_clock != null) _clock.OnFrozenChanged -= HandleFrozen;
        }

        void LateUpdate()
        {
            if (lockRootBoneXZ && rootBone != null)
            {
                var p = rootBone.localPosition;
                rootBone.localPosition = new Vector3(_rootBindPos.x, p.y, _rootBindPos.z);
            }
        }

        void BuildTable()
        {
            _lengths.Clear();
            if (animationSet == null) return;
            Add(FlinchState, animationSet.flinch);
            Add(DownState, animationSet.down);
            Add(DieState, animationSet.die);
            if (animationSet.attacks != null)
                foreach (var e in animationSet.attacks)
                    if (e.attack != null && e.clip != null) Add(e.attack.attackId, e.clip);
        }

        void Add(string key, AnimationClip clip)
        {
            if (clip != null) _lengths[key] = Mathf.Max(0.01f, clip.length);
        }

        // ───── IMonsterVisual ─────

        public void Bind(LocalClock clock, MonsterDataSO data)
        {
            if (_clock != null) _clock.OnFrozenChanged -= HandleFrozen;
            _clock = clock;
            _data = data;
            if (_clock != null) _clock.OnFrozenChanged += HandleFrozen;
        }

        void HandleFrozen(bool frozen)
        {
            if (animator != null) animator.speed = frozen ? 0f : 1f;
        }

        public void SetPose(MonsterPose pose)
        {
            if (!IsReady) return;
            var previous = _pose;
            _pose = pose;

            switch (pose)
            {
                case MonsterPose.Locomotion:
                    // 攻擊中的 Locomotion 由 OnAttackPhase 處理；其餘情況回到移動
                    if (previous != MonsterPose.Locomotion || _current != LocomotionState) PlayLoop(LocomotionState, 0.25f);
                    break;
                case MonsterPose.Flinch:
                    PlayFitted(FlinchState, _data != null ? _data.flinchDuration : 1f, 0f, 1f, 0.08f);
                    break;
                case MonsterPose.Down:
                    PlayLoop(DownState, 0.3f);
                    break;
                case MonsterPose.Dead:
                    PlayLoop(DieState, 0.2f);
                    break;
                // 攻擊專用姿勢（BiteWindup…）由 OnAttackPhase 播放對應動畫
            }
        }

        public void SetPoseT(float t) { }

        public void SetMoveSpeed(float metersPerSecond)
        {
            if (!IsReady) return;
            animator.SetFloat(SpeedId, metersPerSecond, speedDampTime, Mathf.Max(Time.deltaTime, 0.0001f));
        }

        public void SetEyes(Color color)
        {
            foreach (var r in glowRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionId, color * 1.5f);
                r.SetPropertyBlock(_mpb);
            }
        }

        public void OnAttackPhase(MonsterAttackSO attack, int phase, float duration)
        {
            if (!IsReady || attack == null) return;
            if (!animationSet.TryGetAttack(attack, out var e) || !Has(attack.attackId))
            {
                if (phase == 2) PlayLoop(LocomotionState, 0.25f);
                return;
            }

            string key = attack.attackId;
            float h0 = e.SafeHitStart, h1 = e.SafeHitEnd;
            _pose = MonsterPose.BiteWindup;   // 標記為攻擊中（避免 SetPose(Locomotion) 打斷）

            switch (phase)
            {
                case 0:
                    PlayFitted(key, duration, 0f, h0, 0.12f);
                    break;
                case 1:
                    if (e.useRunDuringActive)
                    {
                        PlayLoop(LocomotionState, 0.15f);
                        animator.SetFloat(SpeedId, animationSet.runAnimSpeed * 1.3f);
                    }
                    else
                    {
                        ResumeFitted(key, duration, h0, h1);
                    }
                    break;
                case 2:
                    if (e.useRunDuringActive) PlayFitted(key, duration, h1, 1f, 0.15f);
                    else ResumeFitted(key, duration, h1, 1f);
                    break;
            }
        }

        public void Tick(float dt) { }

        // ───── 播放 ─────

        bool Has(string key)
        {
            if (!IsReady) return false;
            return animator.HasState(0, Animator.StringToHash(key));
        }

        void PlayLoop(string key, float fade)
        {
            if (!Has(key)) return;
            animator.SetFloat(ActionSpeedId, 1f);
            CrossFade(key, fade, 0f);
        }

        void PlayFitted(string key, float duration, float fromN, float toN, float fade)
        {
            if (!Has(key) || !_lengths.TryGetValue(key, out var len)) return;
            animator.SetFloat(ActionSpeedId, len * Mathf.Max(0.001f, toN - fromN) / Mathf.Max(0.01f, duration));
            CrossFade(key, fade, fromN * len);
        }

        void ResumeFitted(string key, float duration, float fromN, float toN)
        {
            if (!_lengths.TryGetValue(key, out var len)) return;
            if (_current != key) { PlayFitted(key, duration, fromN, toN, 0.05f); return; }
            animator.SetFloat(ActionSpeedId, len * Mathf.Max(0.001f, toN - fromN) / Mathf.Max(0.01f, duration));
        }

        void CrossFade(string key, float fade, float offsetSeconds)
        {
            int hash = Animator.StringToHash(key);
            if (_current == key && !animator.IsInTransition(0) && _lengths.TryGetValue(key, out var len))
                animator.Play(hash, 0, offsetSeconds / len);
            else
                animator.CrossFadeInFixedTime(hash, fade < 0f ? defaultFade : fade, 0, offsetSeconds);
            _current = key;
        }
    }
}
