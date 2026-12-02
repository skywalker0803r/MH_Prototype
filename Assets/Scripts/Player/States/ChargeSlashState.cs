using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 蓄力斬（任何 isChargeable 的招式：蓄力斬、強蓄力斬、拔刀蓄力斬…）。
    ///
    ///   Windup ──▶ Charging ──(放開 Attack / 過度蓄力 / 達上限)──▶ Release
    ///
    /// - 進入時若 Attack 已放開（例如在前一招後搖「點一下」被緩衝），舉劍後直接以 Lv0 出招。
    /// - 每跨過一個 threshold 等級 +1（劍身變色 + Log）。
    /// - 最高段後再按住超過 overchargeGrace → 過度蓄力：自動出招、倍率退回 overchargeFallbackLevel、後搖延長。
    /// - 舉劍 / 蓄力中按 Special → 鐵山靠（帶霸體），之後按 Attack 接 chainNextCharge。
    /// </summary>
    public class ChargeSlashState : AttackStateBase
    {
        enum Phase { Windup, Charging, Release }

        static readonly Color[] LevelColors =
        {
            new Color(0.75f, 0.78f, 0.82f),   // Lv0（原色）
            new Color(1.00f, 0.95f, 0.55f),   // Lv1 淡黃
            new Color(1.00f, 0.60f, 0.20f),   // Lv2 橘
            new Color(1.00f, 0.22f, 0.12f),   // Lv3 紅
        };
        static readonly Color OverchargeColor = new Color(0.35f, 0.35f, 0.40f);

        Phase _phase;
        float _phaseTime;
        float _holdTime;
        int _level;
        Vector3 _startEuler;

        public ChargeSlashState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.ChargeSlash;

        /// <summary>HUD 用：是否正在蓄力（按住攻擊鍵、尚未出招）。</summary>
        public bool IsCharging => _phase == Phase.Charging;
        /// <summary>HUD 用：目前蓄力等級（0 = 未達一段）。</summary>
        public int ChargeLevel => _level;
        /// <summary>HUD 用：這一招的最高蓄力等級。</summary>
        public int MaxChargeLevel => Action != null ? Action.MaxChargeLevel : 0;
        /// <summary>HUD 用：已按住秒數 / 最後一段門檻。</summary>
        public float ChargeProgress => Action != null && Action.LastThreshold > 0f ? Mathf.Clamp01(_holdTime / Action.LastThreshold) : 0f;

        public override string DebugInfo => _phase == Phase.Release
            ? ReleaseDebugInfo
            : $"{CurrentActionId}  {_phase}  Lv{_level}  hold {_holdTime:F2}s";

        protected override void OnAttackEnter()
        {
            _phase = Phase.Windup;
            _phaseTime = 0f;
            _holdTime = 0f;
            _level = 0;

            var pose = Ctx.WeaponPose;
            _startEuler = pose != null ? pose.LastEuler : Vector3.zero;
            // 拔刀攻擊：從背上往上拔（-225° ≡ 135°），避免劍從身體前方繞過
            if (IsDrawAttack && pose != null) _startEuler = pose.SheathedEuler - new Vector3(360f, 0f, 0f);

            // 角色動畫：舉劍段 = clipStart ~ chargeHold，拉伸到 windupDuration
            if (HasAnim)
            {
                var e = AnimEntry;
                Ctx.Anim.PlayFitted(Action.actionId, Mathf.Max(0.05f, Action.windupDuration), e.clipStart, e.SafeHold, 0.08f);
                AnimWindupPlayed = true;
            }
        }

        protected override void OnTick(float dt)
        {
            switch (_phase)
            {
                case Phase.Windup:
                    TickWindup(dt);
                    break;
                case Phase.Charging:
                    TickCharging(dt);
                    break;
                case Phase.Release:
                    TickRelease(dt);
                    break;
            }
        }

        void TickWindup(float dt)
        {
            _phaseTime += dt;
            Decelerate(dt);
            RotateWithInput(Ctx.Weapon.drawnTurnSpeed, dt);

            float windup = Mathf.Max(Action.windupDuration, 0.0001f);
            Ctx.WeaponPose?.SetImmediateEuler(
                Vector3.Lerp(_startEuler, Action.placeholderSwing.windupEuler, Smooth(_phaseTime / windup)));

            if (TryDodgeWhileCharging()) return;
            if (_phaseTime < Action.windupDuration) return;

            if (Action.ChargeLevelCount > 1 && Ctx.Input.AttackHeld)
            {
                _phase = Phase.Charging;
                if (HasAnim) Ctx.Anim.Hold();   // 停在舉劍最高點
                Debug.Log("<color=#ff9f80>[ChargeSlash]</color> 開始蓄力…");
            }
            else
            {
                Release(0, false);
            }
        }

        void TickCharging(float dt)
        {
            _holdTime += dt;
            Decelerate(dt);
            RotateWithInput(Action.chargeTurnSpeed, dt);

            int level = Action.EvaluateChargeLevel(_holdTime);
            if (level > _level)
            {
                _level = level;
                Ctx.WeaponPose?.SetTint(LevelColors[Mathf.Min(level, LevelColors.Length - 1)]);
                Debug.Log($"<color=#ff9f80>[ChargeSlash]</color> 蓄力 Lv{level}  ({_holdTime:F2}s)");
            }

            // 蓄力顫抖（等級越高越明顯）
            if (Ctx.WeaponPose != null)
            {
                float amp = 0.6f + _level * 0.9f;
                var shake = new Vector3(Mathf.Sin(_holdTime * 61f), 0f, Mathf.Sin(_holdTime * 47f)) * amp;
                Ctx.WeaponPose.SetImmediateEuler(Action.placeholderSwing.windupEuler + shake);
            }

            if (TryDodgeWhileCharging()) return;

            if (_holdTime > Action.LastThreshold + Action.overchargeGrace)
            {
                int fallback = Action.ClampLevel(Action.overchargeFallbackLevel);
                Ctx.WeaponPose?.SetTint(OverchargeColor);
                Debug.Log($"<color=#aaaaaa>[ChargeSlash]</color> 過度蓄力！自動出招，退回 Lv{fallback}");
                Release(fallback, true);
                return;
            }

            if (_holdTime >= Action.maxHoldTime || !Ctx.Input.AttackHeld)
                Release(_level, false);
        }

        /// <summary>舉劍 / 蓄力中可接受的指令：翻滾、鐵山靠（Special）。</summary>
        bool TryDodgeWhileCharging()
        {
            var mask = CommandMask.None;
            if (Action.canDodgeWhileCharging) mask |= CommandMask.Dodge;
            if (Action.followUpOnSpecialWhileCharging != null) mask |= CommandMask.Special;
            if (mask == CommandMask.None) return false;

            if (!Ctx.Buffer.TryConsume(mask, out var command)) return false;

            if (command.Type == CommandType.Special)
            {
                // 鐵山靠：記住連段的下一個蓄力招式（蓄力斬 → 強蓄力斬 → 真蓄力斬）
                Ctx.PendingChargeChain = Action.chainNextCharge;
                Debug.Log($"<color=#ff9f80>[ChargeSlash]</color> 蓄力中派生 → {Action.followUpOnSpecialWhileCharging.actionId}" +
                          (Action.chainNextCharge != null ? $"（之後可接 {Action.chainNextCharge.actionId}）" : string.Empty));
                return RequestAttack(Action.followUpOnSpecialWhileCharging);
            }

            return TryDodge(command);
        }

        void Release(int level, bool overcharged)
        {
            _phase = Phase.Release;
            // 出招從舉劍姿勢開始（去掉顫抖）
            Ctx.WeaponPose?.SetImmediateEuler(Action.placeholderSwing.windupEuler);
            BeginRelease(level, overcharged);
        }
    }
}
