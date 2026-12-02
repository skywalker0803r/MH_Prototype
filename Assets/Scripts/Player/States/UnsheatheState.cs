using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 拔刀（不攻擊）。武器在 drawSwapTime 到手上；UseAnimationEvents 時改由 WeaponToHand 事件觸發。
    /// drawCancelStart 後可翻滾取消；若在換手前被取消，保持納刀。
    /// </summary>
    public class UnsheatheState : PlayerState
    {
        static readonly Vector3 LiftEuler = new Vector3(-40f, 0f, 0f);

        bool _swapped;
        bool _fallbackAnim;   // 用攻擊的舉劍段代替拔刀動畫

        public UnsheatheState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.Unsheathe;
        public override string DebugInfo => $"{StateTime:F2}/{Ctx.Weapon.drawDuration:F2}s  {(_swapped ? "in hand" : "on back")}";

        protected override void OnEnter()
        {
            _swapped = false;
            Ctx.WeaponPose?.BlendTo(LiftEuler);
            _fallbackAnim = false;
            var anim = Ctx.Anim;
            if (anim != null
                && !anim.PlayFitted(AnimStates.Draw, Ctx.Weapon.drawDuration)
                && !anim.PlayReversed(AnimStates.Sheathe, Ctx.Weapon.drawDuration))
            {
                // 沒有拔刀動畫：手舉過肩（到肩上握住劍）→ 換手 → 回拔刀待機
                _fallbackAnim = anim.PlayAttackWindup(Ctx.Weapon.primaryAttack, Ctx.Weapon.drawSwapTime);
            }
        }

        protected override void OnTick(float dt)
        {
            var w = Ctx.Weapon;
            MoveWithInput(w.drawMoveSpeed, w.drawnTurnSpeed, dt);

            if (!_swapped && !Ctx.UseAnimationEvents && StateTime >= w.drawSwapTime)
                Swap();

            if (StateTime >= w.drawCancelStart
                && Ctx.Buffer.TryConsume(CommandMask.Dodge, out var command)
                && TryDodge(command))
                return;

            if (StateTime >= w.drawDuration)
                ReturnToLocomotion();
        }

        public override void OnAnimEvent(AnimEventType e)
        {
            if (e == AnimEventType.WeaponToHand && !_swapped) Swap();
        }

        void Swap()
        {
            _swapped = true;
            Ctx.IsWeaponDrawn = true;
            Ctx.WeaponPose?.BlendToDrawn();
            if (_fallbackAnim) Ctx.Anim?.PlayLoop(AnimStates.LocoDrawn, 0.25f);
            Debug.Log("<color=#b0e0ff>[Weapon]</color> 拔刀完成（武器到手）");
        }

        protected override void OnExit()
        {
            if (!_swapped) Ctx.WeaponPose?.BlendToSheathed();
        }
    }
}
