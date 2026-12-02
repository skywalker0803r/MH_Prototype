using System.Collections.Generic;
using MH.Core;
using MH.Data;
using UnityEngine;

namespace MH.Player
{
    /// <summary>Animator 狀態名稱（由 AnimatorControllerBuilder 產生，必須一致）。攻擊狀態名 = AttackActionSO.actionId。</summary>
    public static class AnimStates
    {
        public const string LocoSheathed = "Loco_Sheathed";
        public const string LocoDrawn = "Loco_Drawn";
        public const string Draw = "Draw";
        public const string Sheathe = "Sheathe";
        public const string Roll = "Roll";
        public const string Exhausted = "Exhausted";
        public const string HitFlinch = "Hit_Flinch";
        public const string HitKnockback = "Hit_Knockback";
        public const string HitKnockdown = "Hit_Knockdown";
        public const string GetUp = "Hit_GetUp";
        public const string Drink = "Drink";

        public const string SpeedParam = "Speed";
        public const string ActionSpeedParam = "ActionSpeed";
    }

    /// <summary>
    /// Animator 包裝：程式直接 CrossFade 到指定狀態（Animator Controller 不畫轉換線）。
    /// - PlayFitted：把動畫的某一段拉伸到指定秒數播完（以遊戲邏輯時間為主）。
    /// - Hold / ResumeFitted：蓄力時停在舉劍那一格，放開後接著播完。
    /// - 頓幀：角色 LocalClock 凍結時 animator.speed = 0。
    /// 沒有對應動畫的狀態會直接略過（膠囊替身時整個元件不存在，狀態也照常運作）。
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAnimator : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash(AnimStates.SpeedParam);
        static readonly int ActionSpeedId = Animator.StringToHash(AnimStates.ActionSpeedParam);

        [SerializeField] Animator animator;
        [SerializeField] PlayerAnimationSetSO animationSet;
        [SerializeField] float defaultFade = 0.1f;
        [SerializeField] float speedDampTime = 0.08f;
        [SerializeField] bool logMissingStates = true;

        struct StateInfo
        {
            public int Hash;
            public float Length;
        }

        readonly Dictionary<string, StateInfo> _states = new();
        readonly HashSet<string> _warned = new();
        LocalClock _clock;
        string _current;

        public Animator Animator => animator;
        public PlayerAnimationSetSO AnimationSet => animationSet;
        public bool IsReady => animator != null && animator.runtimeAnimatorController != null && animationSet != null;

        void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            BuildTable();
        }

        void OnDestroy()
        {
            if (_clock != null) _clock.OnFrozenChanged -= HandleFrozen;
        }

        public void Bind(LocalClock clock)
        {
            if (_clock != null) _clock.OnFrozenChanged -= HandleFrozen;
            _clock = clock;
            if (_clock != null) _clock.OnFrozenChanged += HandleFrozen;
        }

        void HandleFrozen(bool frozen)
        {
            if (animator != null) animator.speed = frozen ? 0f : 1f;
        }

        void BuildTable()
        {
            _states.Clear();
            var set = animationSet;
            if (set == null) return;

            Add(AnimStates.Draw, set.draw);
            Add(AnimStates.Sheathe, set.sheathe);
            Add(AnimStates.Roll, set.roll);
            Add(AnimStates.Exhausted, set.exhausted);
            Add(AnimStates.HitFlinch, set.hitFlinch);
            Add(AnimStates.HitKnockback, set.hitKnockback);
            Add(AnimStates.HitKnockdown, set.hitKnockdown);
            Add(AnimStates.GetUp, set.getUp);
            Add(AnimStates.Drink, set.drink);
            Add(AnimStates.LocoSheathed, set.idle != null ? set.idle : set.jog);
            Add(AnimStates.LocoDrawn, set.drawnIdle != null ? set.drawnIdle : set.drawnWalk);

            if (set.attacks != null)
                foreach (var entry in set.attacks)
                    if (entry.action != null && entry.clip != null)
                        Add(entry.action.actionId, entry.clip);
        }

        void Add(string key, AnimationClip clip)
        {
            if (clip == null) return;
            _states[key] = new StateInfo { Hash = Animator.StringToHash(key), Length = Mathf.Max(0.01f, clip.length) };
        }

        public bool Has(string key)
        {
            if (!IsReady || string.IsNullOrEmpty(key) || !_states.TryGetValue(key, out var info)) return false;
            if (animator.HasState(0, info.Hash)) return true;

            if (logMissingStates && _warned.Add(key))
                Debug.LogWarning($"[PlayerAnimator] Animator 中沒有狀態「{key}」，請重新執行 MH ▸ Animation ▸ 3. Build Animator Controller。", this);
            return false;
        }

        // ───── 播放 ─────

        /// <summary>以原速播放（Loop 類：移動、喘氣）。</summary>
        public bool PlayLoop(string key, float fade = -1f)
        {
            if (!Has(key)) return false;
            SetActionSpeed(1f);
            CrossFade(key, _states[key].Hash, fade, 0f);
            return true;
        }

        /// <summary>把 clip 的 [fromN, toN] 段拉伸到 duration 秒播完。</summary>
        public bool PlayFitted(string key, float duration, float fromN = 0f, float toN = 1f, float fade = -1f)
        {
            if (!Has(key)) return false;
            var info = _states[key];
            SetActionSpeed(FitSpeed(info, duration, fromN, toN));
            CrossFade(key, info.Hash, fade, fromN * info.Length);
            return true;
        }

        /// <summary>倒著播：把整支 clip 從尾到頭拉伸到 duration 秒（例如沒有收刀動畫時，倒播拔刀）。</summary>
        public bool PlayReversed(string key, float duration, float fade = -1f)
        {
            if (!Has(key)) return false;
            var info = _states[key];
            SetActionSpeed(-info.Length / Mathf.Max(0.01f, duration));
            CrossFade(key, info.Hash, fade, info.Length * 0.999f);
            return true;
        }

        /// <summary>
        /// 播放某招攻擊的「舉劍段」（clipStart → chargeHold）：手把劍舉過肩。
        /// 沒有拔刀 / 收刀動畫時的替代品（大劍的拔刀、收刀本來就是把劍從肩上拿下 / 放上）。
        /// </summary>
        public bool PlayAttackWindup(AttackActionSO action, float duration, float fade = 0.12f)
        {
            if (action == null || animationSet == null) return false;
            if (!animationSet.TryGetAttack(action, out var entry) || !Has(action.actionId)) return false;

            float hold = entry.SafeHold;
            if (hold - entry.clipStart < 0.02f) return false;    // 尚未偵測舉劍段（chargeHold 為 0）
            return PlayFitted(action.actionId, duration, entry.clipStart, hold, fade);
        }

        /// <summary>不重播，只調整播放速度：從目前位置（應在 fromN）以 duration 秒播到 toN。</summary>
        public void ResumeFitted(string key, float duration, float fromN, float toN)
        {
            if (!Has(key)) return;
            SetActionSpeed(FitSpeed(_states[key], duration, fromN, toN));
        }

        /// <summary>停在目前這一格（蓄力）。</summary>
        public void Hold() => SetActionSpeed(0f);

        public void SetMoveSpeed(float metersPerSecond, float dt)
        {
            if (!IsReady) return;
            animator.SetFloat(SpeedId, metersPerSecond, speedDampTime, Mathf.Max(dt, 0.0001f));
        }

        public void SetActionSpeed(float speed)
        {
            if (!IsReady) return;
            animator.SetFloat(ActionSpeedId, speed);
        }

        static float FitSpeed(StateInfo info, float duration, float fromN, float toN)
        {
            float segment = info.Length * Mathf.Max(0.001f, toN - fromN);
            return segment / Mathf.Max(0.01f, duration);
        }

        void CrossFade(string key, int hash, float fade, float timeOffsetSeconds)
        {
            if (fade < 0f) fade = defaultFade;

            // 自我轉換（連滾、硬直中再被打）：直接從頭重播，避免 CrossFade 到自己無效
            if (_current == key && !animator.IsInTransition(0))
            {
                var info = _states[key];
                animator.Play(hash, 0, timeOffsetSeconds / info.Length);
            }
            else
            {
                animator.CrossFadeInFixedTime(hash, fade, 0, timeOffsetSeconds);
            }
            _current = key;
        }
    }
}
