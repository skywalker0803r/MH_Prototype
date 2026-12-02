using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 收刀。大劍收刀慢，期間只能慢速移動，是承擔風險的設計點。
    /// 隨時可翻滾取消；在換手（sheatheSwapTime 或 WeaponToBack 事件）之前取消則保持拔刀。
    /// </summary>
    public class SheatheState : PlayerState
    {
        static readonly Vector3 LiftEuler = new Vector3(-30f, 0f, 0f);

        bool _swapped;
        bool _fallbackAnim;   // 用攻擊的舉劍段代替收刀動畫

        public SheatheState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.Sheathe;
        public override string DebugInfo => $"{StateTime:F2}/{Ctx.Weapon.sheatheDuration:F2}s  {(_swapped ? "on back" : "in hand")}";

        protected override void OnEnter()
        {
            _swapped = false;
            Ctx.WeaponPose?.BlendTo(LiftEuler);
            _fallbackAnim = false;
            var anim = Ctx.Anim;
            if (anim != null
                && !anim.PlayFitted(AnimStates.Sheathe, Ctx.Weapon.sheatheDuration)
                && !anim.PlayReversed(AnimStates.Draw, Ctx.Weapon.sheatheDuration))
            {
                // 沒有收刀動畫：把劍舉過肩 → 放到背上（換手）→ 回納刀待機
                _fallbackAnim = anim.PlayAttackWindup(Ctx.Weapon.primaryAttack, Ctx.Weapon.sheatheSwapTime);
            }
        }

        protected override void OnTick(float dt)
        {
            var w = Ctx.Weapon;
            MoveWithInput(w.sheatheMoveSpeed, w.drawnTurnSpeed, dt);

            if (!_swapped && !Ctx.UseAnimationEvents && StateTime >= w.sheatheSwapTime)
                Swap();

            if (Ctx.Buffer.TryConsume(CommandMask.Dodge, out var command) && TryDodge(command))
                return;

            if (StateTime >= w.sheatheDuration)
                ReturnToLocomotion();
        }

        public override void OnAnimEvent(AnimEventType e)
        {
            if (e == AnimEventType.WeaponToBack && !_swapped) Swap();
        }

        void Swap()
        {
            _swapped = true;
            Ctx.IsWeaponDrawn = false;
            Ctx.WeaponPose?.BlendToSheathed();
            if (_fallbackAnim) Ctx.Anim?.PlayLoop(AnimStates.LocoSheathed, 0.3f);
            Debug.Log("<color=#b0e0ff>[Weapon]</color> 收刀完成（武器回背上）");
        }

        protected override void OnExit()
        {
            if (!_swapped) Ctx.WeaponPose?.BlendToDrawn();
        }
    }
}
