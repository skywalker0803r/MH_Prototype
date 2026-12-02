using MH.Combat;
using MH.Data;
using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 攻擊共通邏輯：播放 AttackActionSO、Release 段的位移 / 轉向 / 判定 / 霸體 / 取消窗口 / 派生。
    /// 子類別只決定「何時進入 Release、用哪個蓄力等級」。
    ///
    /// 時間軸（Release 段，正規化 0 ~ 1 = duration）：
    ///   hitWindows     → HitboxOn / HitboxOff（無動畫時的 Animation Event 替代品）
    ///   cancelWindows  → 吃緩衝指令派生；過度蓄力時整體延後 penalty 秒
    ///   hyperArmor     → 受擊不硬直 + 減傷
    /// UseAnimationEvents = true 時，判定改由 AnimationEventRelay 驅動。
    /// </summary>
    public abstract class AttackStateBase : PlayerState
    {
        AttackActionSO _preparedAction;
        bool _preparedIsDraw;

        float _penalty;
        Vector3 _releaseFromEuler;
        bool _tintCleared;
        uint _windowsStarted;
        uint _windowsEnded;
        float _activeMvScale = 1f;
        bool _hyperArmorLogged;

        // 角色動畫（沒有對應 clip 時 HasAnim = false，維持程式化揮劍）
        protected bool HasAnim { get; private set; }
        protected AttackAnimEntry AnimEntry { get; private set; }
        /// <summary>ChargeSlash 已播放舉劍段（Release 時改為「從停住的那格繼續播」）。</summary>
        protected bool AnimWindupPlayed { get; set; }

        protected AttackStateBase(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        protected AttackActionSO Action { get; private set; }
        protected bool IsDrawAttack { get; private set; }

        protected bool InRelease { get; private set; }
        protected float ReleaseTime { get; private set; }
        protected int ReleaseLevel { get; private set; }
        protected bool ReleaseOvercharged { get; private set; }

        protected float ReleaseNormalized => Action != null ? Mathf.Clamp01(ReleaseTime / Action.duration) : 0f;

        public string CurrentActionId => Action != null ? Action.actionId : "—";

        public override bool IsHyperArmorActive
            => Action != null && InRelease && Action.IsHyperArmorActive(ReleaseNormalized);

        public override bool CanBeInterrupted(in HitInfo hit) => !IsHyperArmorActive;

        public override float DamageTakenMultiplier => IsHyperArmorActive ? Action.hyperArmorDamageScale : 1f;

        /// <summary>在 ChangeState 之前呼叫，指定要執行的招式。</summary>
        public void Prepare(AttackActionSO action, bool isDrawAttack)
        {
            _preparedAction = action;
            _preparedIsDraw = isDrawAttack;
        }

        protected sealed override void OnEnter()
        {
            Action = _preparedAction;
            IsDrawAttack = _preparedIsDraw;
            _preparedAction = null;
            _preparedIsDraw = false;

            InRelease = false;
            ReleaseTime = 0f;
            ReleaseLevel = 0;
            ReleaseOvercharged = false;
            _penalty = 0f;
            _tintCleared = false;
            _windowsStarted = 0;
            _windowsEnded = 0;
            _hyperArmorLogged = false;
            HasAnim = false;
            AnimWindupPlayed = false;

            if (Action == null)
            {
                Debug.LogError($"[{Id}] 進入攻擊狀態但沒有 AttackActionSO（請先呼叫 Prepare）。");
                ReturnToLocomotion();
                return;
            }

            // 蓄力連段只保留給「會使用它的招式」（鐵山靠）
            if (!Action.usesChargeChain) Ctx.PendingChargeChain = null;

            if (IsDrawAttack)
            {
                Ctx.IsWeaponDrawn = true;
                Debug.Log("<color=#b0e0ff>[Weapon]</color> 拔刀攻擊");
            }

            if (Action.staminaCost > 0f) Ctx.Stamina.Drain(Action.staminaCost);

            if (Ctx.Anim != null && Ctx.Anim.AnimationSet != null
                && Ctx.Anim.AnimationSet.TryGetAttack(Action, out var entry)
                && Ctx.Anim.Has(Action.actionId))
            {
                HasAnim = true;
                AnimEntry = entry;
            }

            // 出招瞬間朝搖桿方向
            Vector2 input = Ctx.Input.Move;
            if (input.magnitude >= Ctx.Locomotion.inputDeadzone)
                Ctx.Motor.SnapRotation(Ctx.CameraRelative(input));

            Debug.Log($"<color=#ff9f80>[Attack]</color> {Action.actionId}");
            OnAttackEnter();
        }

        protected sealed override void OnExit()
        {
            Ctx.Tracer?.EndTrace();
            Ctx.WeaponPose?.ClearTint();
            OnAttackExit();
        }

        protected virtual void OnAttackEnter() { }
        protected virtual void OnAttackExit() { }

        // ───── Animation Event（接上 Animator 後使用）─────

        public override void OnAnimEvent(AnimEventType e)
        {
            if (!InRelease || Ctx.Tracer == null) return;

            switch (e)
            {
                case AnimEventType.HitboxOn:
                    Ctx.Tracer.BeginTrace(BuildAttackContext(1f));
                    break;
                case AnimEventType.HitboxOff:
                    Ctx.Tracer.EndTrace();
                    break;
                case AnimEventType.ResetHitList:
                    Ctx.Tracer.ResetHitList();
                    break;
            }
        }

        // ───── Release ─────

        protected void BeginRelease(int level, bool overcharged)
        {
            level = Action.ClampLevel(level);
            ReleaseLevel = level;
            ReleaseOvercharged = overcharged;
            _penalty = overcharged ? Action.overchargeRecoveryPenalty : 0f;
            InRelease = true;
            ReleaseTime = 0f;
            _releaseFromEuler = Ctx.WeaponPose != null ? Ctx.WeaponPose.LastEuler : Vector3.zero;

            if (HasAnim)
            {
                var e = AnimEntry;
                if (Action.isChargeable && AnimWindupPlayed)
                    Ctx.Anim.ResumeFitted(Action.actionId, Action.duration, e.SafeHold, e.SafeEnd);   // 從舉劍那格繼續
                else
                    Ctx.Anim.PlayFitted(Action.actionId, Action.duration, e.ReleaseStart(Action.isChargeable), e.SafeEnd, 0.06f);
            }

            float mv = Action.GetMotionValue(level);
            float mult = Action.GetMultiplier(level);
            string lv = Action.isChargeable ? $" Lv{level}" : string.Empty;
            string over = overcharged ? " <color=#aaaaaa>(過度蓄力)</color>" : string.Empty;
            Debug.Log($"<color=#ff9f80>[Attack]</color> {Action.actionId} Release{lv}{over}  " +
                      $"MV {mv:F0} × {mult:F2}  頓幀 {Action.GetHitstop(level):F2}s  反應 {Action.GetHitReaction(level)}");
        }

        protected void TickRelease(float dt)
        {
            ReleaseTime += dt;
            float duration = Action.duration;
            float n = ReleaseNormalized;

            if (n < Action.rotationLockNormalized)
                RotateWithInput(Ctx.Weapon != null ? Ctx.Weapon.drawnTurnSpeed : 540f, dt);

            // 踏步位移
            float stepWindow = (Action.stepEnd - Action.stepStart) * duration;
            if (!Action.useRootMotion && Action.stepDistance > 0f && stepWindow > 0f
                && n >= Action.stepStart && n < Action.stepEnd)
                Ctx.Motor.SetPlanarVelocity(Ctx.Root.forward * (Action.stepDistance / stepWindow));
            else
                Decelerate(dt);

            UpdatePlaceholderPose(n);

            if (!Ctx.UseAnimationEvents) TickHitWindows(n);
            LogHyperArmor();

            if (TryCancel(duration)) return;

            if (ReleaseTime >= duration + _penalty)
                ReturnToLocomotion();
        }

        void TickHitWindows(float n)
        {
            var windows = Action.hitWindows;
            if (windows == null || Ctx.Tracer == null) return;

            int count = Mathf.Min(windows.Length, 32);
            for (int i = 0; i < count; i++)
            {
                uint bit = 1u << i;
                var w = windows[i];

                if ((_windowsStarted & bit) == 0 && n >= w.startNormalized)
                {
                    _windowsStarted |= bit;
                    _activeMvScale = w.motionValueScale > 0f ? w.motionValueScale : 1f;
                    Ctx.Tracer.BeginTrace(BuildAttackContext(_activeMvScale));   // 每段都清空 HitList → 多段攻擊
                }

                if ((_windowsStarted & bit) != 0 && (_windowsEnded & bit) == 0 && n >= w.endNormalized)
                {
                    _windowsEnded |= bit;
                    Ctx.Tracer.EndTrace();
                }
            }
        }

        void LogHyperArmor()
        {
            bool active = IsHyperArmorActive;
            if (active == _hyperArmorLogged) return;
            _hyperArmorLogged = active;
            Debug.Log($"<color=#ffd700>[HyperArmor]</color> {(active ? "ON" : "OFF")}  ({Action.actionId})");
        }

        protected AttackContext BuildAttackContext(float motionValueScale)
        {
            int level = ReleaseLevel;
            return new AttackContext
            {
                Attacker = Ctx.Root.gameObject,
                AttackerClock = Ctx.Controller,
                ActionId = Action.actionId,
                ChargeLevel = level,
                Overcharged = ReleaseOvercharged,
                RawAttack = Ctx.Weapon != null ? Ctx.Weapon.attack : 100f,
                Affinity = Ctx.Weapon != null ? Ctx.Weapon.affinity : 0f,
                MotionValue = Action.GetMotionValue(level) * motionValueScale,
                Multiplier = Action.GetMultiplier(level),
                Hitstop = Action.GetHitstop(level),
                HitstopTargetToo = Action.hitstopTargetToo,
                Reaction = Action.GetHitReaction(level),
                DamageType = Action.damageType,
                CameraShake = Action.cameraShake * (1f + 0.5f * level),
            };
        }

        // ───── 取消 / 派生 ─────

        bool TryCancel(float duration)
        {
            var windows = Action.cancelWindows;
            if (windows == null) return false;

            for (int i = 0; i < windows.Length; i++)
            {
                var w = windows[i];
                float start = w.startNormalized * duration + _penalty;
                float end = w.endNormalized * duration + _penalty;
                if (ReleaseTime < start || ReleaseTime > end) continue;

                var mask = FilterAvailable(w.allowed);
                if (mask == CommandMask.None) continue;

                if (Ctx.Buffer.TryConsume(mask, out var command) && HandleCancelCommand(command))
                    return true;
            }
            return false;
        }

        AttackActionSO AttackFollowUp
            => Action.usesChargeChain && Ctx.PendingChargeChain != null ? Ctx.PendingChargeChain : Action.followUpOnAttack;

        /// <summary>移除目前無法執行的指令，讓它們留在緩衝裡自然過期，而不是被白白吃掉。</summary>
        CommandMask FilterAvailable(CommandMask mask)
        {
            if (AttackFollowUp == null) mask &= ~CommandMask.Attack;
            if (Action.followUpOnSpecial == null) mask &= ~CommandMask.Special;
            if (!Ctx.Stamina.CanAfford(Ctx.Dodge.staminaCost)) mask &= ~CommandMask.Dodge;
            return mask;
        }

        bool HandleCancelCommand(in BufferedCommand command)
        {
            switch (command.Type)
            {
                case CommandType.Dodge:
                    RequestDodge(command);
                    return true;
                case CommandType.Attack:
                    return RequestAttack(AttackFollowUp);
                case CommandType.Special:
                    return RequestAttack(Action.followUpOnSpecial);
                case CommandType.Sheathe:
                    Machine.ChangeState(PlayerStateId.Sheathe);
                    return true;
            }
            return false;
        }

        // ───── 膠囊替身揮劍 ─────

        void UpdatePlaceholderPose(float n)
        {
            var pose = Ctx.WeaponPose;
            if (pose == null) return;

            var sw = Action.placeholderSwing;
            float swingStart = sw.swingStart;
            float swingEnd = Mathf.Max(sw.swingEnd, swingStart + 0.0001f);

            Vector3 euler;
            if (n < swingStart)
            {
                // 預備：從目前姿勢移到舉劍
                float t = Smooth(n / swingStart);
                euler = Vector3.Lerp(_releaseFromEuler, sw.windupEuler, t);
            }
            else if (n < swingEnd)
            {
                // 揮擊：加速（ease-in）
                float t = (n - swingStart) / (swingEnd - swingStart);
                euler = Vector3.Lerp(sw.windupEuler, sw.endEuler, t * t);
            }
            else
            {
                // 後搖：停留一下再回到拔刀待機姿勢
                if (!_tintCleared)
                {
                    _tintCleared = true;
                    pose.ClearTint();
                }
                float recoverStart = Mathf.Lerp(swingEnd, 1f, 0.45f);
                float t = Smooth(Mathf.InverseLerp(recoverStart, 1f, n));
                euler = Vector3.Lerp(sw.endEuler, pose.DrawnEuler, t);
            }

            pose.SetImmediateEuler(euler);
        }

        protected static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        protected string ReleaseDebugInfo
            => $"{CurrentActionId}  Release n={ReleaseNormalized:F2}" +
               (Action != null && Action.isChargeable ? $"  Lv{ReleaseLevel}" : string.Empty) +
               (ReleaseOvercharged ? "  (過度蓄力)" : string.Empty) +
               (IsHyperArmorActive ? "  <color=#ffd700>霸體</color>" : string.Empty);
    }
}
