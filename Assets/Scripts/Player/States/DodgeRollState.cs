using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 翻滾：方向取「按下翻滾那一刻」的搖桿方向（無輸入則向前），瞬間轉向。
    /// 位移由 DodgeConfigSO.speedCurve 驅動（不依賴 Root Motion）。
    /// 無敵幀以時間控制：iFrameStart ≤ StateTime ≤ iFrameEnd。
    /// cancelStart 之後可吃緩衝的 Dodge 連滾。翻滾消耗耐力，結束時若耐力歸零則進入喘氣。
    /// </summary>
    public class DodgeRollState : PlayerState
    {
        const CommandMask CancelAllowed = CommandMask.Dodge;

        Vector2 _preparedInput;
        Vector3 _direction;
        bool _iFrameActive;

        public DodgeRollState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.DodgeRoll;
        public override bool BlocksStaminaRegen => true;

        public override string DebugInfo
        {
            get
            {
                var cfg = Ctx.Dodge;
                string phase = StateTime < cfg.cancelStart ? "Committed" : "Cancelable";
                return $"{StateTime:F2}/{cfg.duration:F2}s  {phase}";
            }
        }

        /// <summary>在 ChangeState(DodgeRoll) 之前呼叫，傳入按鍵當下的搖桿值。</summary>
        public void Prepare(Vector2 moveInputAtPress)
        {
            _preparedInput = moveInputAtPress;
        }

        protected override void OnEnter()
        {
            Vector3 dir = Ctx.CameraRelative(_preparedInput);
            if (dir.sqrMagnitude < Ctx.Locomotion.inputDeadzone * Ctx.Locomotion.inputDeadzone)
                dir = Ctx.Root.forward;
            dir.y = 0f;
            _direction = dir.normalized;

            Ctx.Motor.SnapRotation(_direction);
            Ctx.Stamina.TrySpend(Ctx.Dodge.staminaCost);
            Ctx.Anim?.PlayFitted(AnimStates.Roll, Ctx.Dodge.duration, 0f, 1f, 0.05f);
            Ctx.Motor.SetPlanarVelocity(_direction * Ctx.Dodge.speed * Ctx.Dodge.speedCurve.Evaluate(0f));

            _iFrameActive = false;
            _preparedInput = Vector2.zero;
        }

        protected override void OnTick(float dt)
        {
            var cfg = Ctx.Dodge;
            float t = Mathf.Clamp01(StateTime / cfg.duration);

            // 位移
            Ctx.Motor.SetPlanarVelocity(_direction * (cfg.speed * cfg.speedCurve.Evaluate(t)));

            // 無敵幀
            bool inIFrames = StateTime >= cfg.iFrameStart && StateTime <= cfg.iFrameEnd;
            if (inIFrames != _iFrameActive)
            {
                _iFrameActive = inIFrames;
                Ctx.IsInvulnerable = inIFrames;
                Debug.Log($"<color=#ffd27f>[DodgeRoll]</color> I-Frames {(inIFrames ? "ON" : "OFF")}  (t={StateTime:F3}s)");
            }

            // 膠囊替身的前翻表現（之後換成翻滾動畫即可移除）
            if (Ctx.Visual != null)
                Ctx.Visual.localRotation = Quaternion.AngleAxis(cfg.visualSpinDegrees * EaseOutQuad(t), Vector3.right);

            // 取消窗口：連滾（耐力不足時 TryDodge 會記錄並略過）
            if (StateTime >= cfg.cancelStart
                && Ctx.Buffer.TryConsume(CancelAllowed, out var command)
                && TryDodge(command))
                return;

            if (StateTime >= cfg.duration)
            {
                // 翻滾做完才喘氣，不打斷動作本身
                if (Ctx.Stamina.IsDepleted) Machine.ChangeState(PlayerStateId.Exhausted);
                else ReturnToLocomotion();
            }
        }

        protected override void OnExit()
        {
            if (_iFrameActive)
                Debug.Log($"<color=#ffd27f>[DodgeRoll]</color> I-Frames OFF  (interrupted)");
            _iFrameActive = false;
            Ctx.IsInvulnerable = false;

            if (Ctx.Visual != null)
                Ctx.Visual.localRotation = Quaternion.identity;
        }

        static float EaseOutQuad(float t) => 1f - (1f - t) * (1f - t);
    }
}
