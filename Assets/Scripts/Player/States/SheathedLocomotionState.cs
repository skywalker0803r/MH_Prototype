using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 納刀移動：Idle / Walk / Jog / Sprint。
    /// 納刀狀態沒有硬直，任何緩衝指令都能立即中斷。
    /// </summary>
    public class SheathedLocomotionState : PlayerState
    {
        public enum Mode { Idle, Walk, Jog, Sprint }

        const CommandMask Allowed = CommandMask.Dodge | CommandMask.Attack | CommandMask.Sheathe | CommandMask.UseItem;
        const float PendingItemUseWindow = 1.5f;

        Mode _mode;
        bool _warnedNoWeapon;

        public SheathedLocomotionState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.SheathedLocomotion;
        public override bool BlocksStaminaRegen => _mode == Mode.Sprint;
        public override string DebugInfo => $"{_mode}  {Ctx.Motor.PlanarSpeed:F1} m/s";

        public Mode CurrentMode => _mode;

        protected override void OnEnter()
        {
            // 依進入時的速度決定初始模式，避免翻滾後多印一行 Idle → Jog
            _mode = Ctx.Motor.PlanarSpeed > 0.1f ? Mode.Jog : Mode.Idle;
            Ctx.WeaponPose?.BlendToSheathed();
            Ctx.Anim?.PlayLoop(AnimStates.LocoSheathed, 0.15f);

            // 拔刀中按了使用道具 → 收刀完成後立刻使用
            if (Time.time - Ctx.PendingItemUseTime <= PendingItemUseWindow)
            {
                Ctx.PendingItemUseTime = -99f;
                TryUseItem();
            }
        }

        protected override void OnTick(float dt)
        {
            if (Ctx.Buffer.TryConsume(Allowed, out var command) && HandleCommand(command))
                return;

            var cfg = Ctx.Locomotion;
            Vector2 input = Ctx.Input.Move;
            float magnitude = input.magnitude;

            Mode newMode;
            float targetSpeed;
            if (magnitude < cfg.inputDeadzone)
            {
                newMode = Mode.Idle;
                targetSpeed = 0f;
            }
            else if (Ctx.Input.SprintHeld && !Ctx.Stamina.IsDepleted)
            {
                newMode = Mode.Sprint;
                targetSpeed = cfg.sprintSpeed;
            }
            else if (magnitude < cfg.walkThreshold)
            {
                newMode = Mode.Walk;
                targetSpeed = cfg.walkSpeed;
            }
            else
            {
                newMode = Mode.Jog;
                targetSpeed = cfg.jogSpeed;
            }

            Vector3 moveDir = magnitude >= cfg.inputDeadzone
                ? Ctx.CameraRelative(input).normalized
                : Vector3.zero;

            float accel = targetSpeed >= Ctx.Motor.PlanarSpeed ? cfg.acceleration : cfg.deceleration;
            Ctx.Motor.MoveTowardsVelocity(moveDir * targetSpeed, accel, dt);
            Ctx.Anim?.SetMoveSpeed(Ctx.Motor.PlanarSpeed, dt);

            if (newMode != Mode.Idle)
            {
                float turn = newMode == Mode.Sprint ? cfg.sprintTurnSpeed : cfg.turnSpeed;
                Ctx.Motor.RotateTowards(moveDir, turn, dt);
            }

            if (newMode != _mode)
            {
                if (Ctx.LogLocomotionModes)
                    Debug.Log($"<color=#9be59b>[Locomotion]</color> {_mode} → {newMode}");
                _mode = newMode;
            }

            // 衝刺耗耐力；歸零立即喘氣
            if (_mode == Mode.Sprint)
            {
                Ctx.Stamina.Drain(Ctx.StaminaConfig.sprintCostPerSecond * dt);
                if (Ctx.Stamina.IsDepleted)
                    Machine.ChangeState(PlayerStateId.Exhausted);
            }
        }

        bool HandleCommand(in BufferedCommand command)
        {
            switch (command.Type)
            {
                case CommandType.Dodge:
                    return TryDodge(command);

                case CommandType.Attack:
                    if (!Ctx.HasWeapon) { WarnNoWeapon(); return false; }
                    return RequestAttack(Ctx.Weapon.drawAttack, isDrawAttack: true);

                case CommandType.Sheathe:
                    if (!Ctx.HasWeapon) { WarnNoWeapon(); return false; }
                    Machine.ChangeState(PlayerStateId.Unsheathe);
                    return true;

                case CommandType.UseItem:
                    return TryUseItem();
            }
            return false;
        }

        void WarnNoWeapon()
        {
            if (_warnedNoWeapon) return;
            _warnedNoWeapon = true;
            Debug.LogWarning("[Player] 尚未指定武器資料。請執行選單 MH ▸ Day 2 ▸ Setup Greatsword。");
        }
    }
}
