using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 拔刀移動：大劍拔刀時只能慢走、不能衝刺。
    /// 按衝刺會自動收刀（原作行為）。
    /// </summary>
    public class DrawnLocomotionState : PlayerState
    {
        const CommandMask Allowed = CommandMask.Dodge | CommandMask.Attack | CommandMask.Special | CommandMask.Sheathe | CommandMask.UseItem;

        public DrawnLocomotionState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.DrawnLocomotion;
        public override string DebugInfo => $"Drawn  {Ctx.Motor.PlanarSpeed:F1} m/s";

        protected override void OnEnter()
        {
            Ctx.WeaponPose?.BlendToDrawn();
            Ctx.Anim?.PlayLoop(AnimStates.LocoDrawn, 0.15f);
        }

        protected override void OnTick(float dt)
        {
            if (Ctx.Buffer.TryConsume(Allowed, out var command) && HandleCommand(command))
                return;

            bool moving = Ctx.Input.Move.magnitude >= Ctx.Locomotion.inputDeadzone;
            if (Ctx.Input.SprintHeld && moving)
            {
                Debug.Log("<color=#9be59b>[Locomotion]</color> 拔刀中按衝刺 → 自動收刀");
                Machine.ChangeState(PlayerStateId.Sheathe);
                return;
            }

            MoveWithInput(Ctx.Weapon.drawnWalkSpeed, Ctx.Weapon.drawnTurnSpeed, dt);
            Ctx.Anim?.SetMoveSpeed(Ctx.Motor.PlanarSpeed, dt);
        }

        bool HandleCommand(in BufferedCommand command)
        {
            switch (command.Type)
            {
                case CommandType.Dodge:
                    return TryDodge(command);
                case CommandType.Attack:
                    return RequestAttack(Ctx.Weapon.primaryAttack);
                case CommandType.Special:
                    return RequestAttack(Ctx.Weapon.specialAttack);
                case CommandType.Sheathe:
                    Machine.ChangeState(PlayerStateId.Sheathe);
                    return true;
                case CommandType.UseItem:
                    // 大劍拔刀時不能喝藥：自動收刀，收完再喝
                    if (Ctx.Inventory == null) return false;
                    if (!Ctx.Inventory.CanUseSelected(out string reason))
                    {
                        Ctx.Inventory.NotifyUseFailed(reason);
                        return false;
                    }
                    Ctx.PendingItemUseTime = Time.time;
                    Machine.ChangeState(PlayerStateId.Sheathe);
                    return true;
            }
            return false;
        }
    }
}
