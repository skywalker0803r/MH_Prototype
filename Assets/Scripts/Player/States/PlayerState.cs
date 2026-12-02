using MH.Combat;
using MH.Core;
using MH.Data;
using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 玩家狀態基底。子類別覆寫 OnEnter / OnTick / OnExit。
    /// StateTime 以角色本地時間累加（頓幀時不前進）。
    /// </summary>
    public abstract class PlayerState : IState
    {
        protected readonly PlayerContext Ctx;
        protected readonly PlayerStateMachine Machine;

        protected PlayerState(PlayerContext ctx, PlayerStateMachine machine)
        {
            Ctx = ctx;
            Machine = machine;
        }

        public abstract PlayerStateId Id { get; }

        /// <summary>進入此狀態後經過的角色本地時間（秒）。</summary>
        public float StateTime { get; private set; }

        /// <summary>為 true 時耐力不恢復（衝刺、翻滾）。</summary>
        public virtual bool BlocksStaminaRegen => false;

        /// <summary>耐力恢復倍率（喘氣時加快）。</summary>
        public virtual float StaminaRegenMultiplier => 1f;

        /// <summary>受到此命中時是否進入硬直。霸體中回傳 false（仍會受傷）。</summary>
        public virtual bool CanBeInterrupted(in HitInfo hit) => true;

        /// <summary>受到的傷害倍率（霸體減傷）。</summary>
        public virtual float DamageTakenMultiplier => 1f;

        /// <summary>HUD 顯示用：目前是否霸體。</summary>
        public virtual bool IsHyperArmorActive => false;

        /// <summary>接收 Animation Event（經 AnimationEventRelay → PlayerController 轉送）。</summary>
        public virtual void OnAnimEvent(AnimEventType e) { }

        /// <summary>Debug HUD 顯示的額外資訊。</summary>
        public virtual string DebugInfo => string.Empty;

        public void Enter()
        {
            StateTime = 0f;
            OnEnter();
        }

        public void Exit() => OnExit();

        public void Tick(float dt)
        {
            StateTime += dt;
            OnTick(dt);
        }

        public void FixedTick(float dt) => OnFixedTick(dt);

        protected virtual void OnEnter() { }
        protected virtual void OnExit() { }
        protected virtual void OnTick(float dt) { }
        protected virtual void OnFixedTick(float dt) { }

        // ───── 共用轉換輔助 ─────

        /// <summary>帶著「按下當下的搖桿方向」進入翻滾（不檢查耐力）。</summary>
        protected void RequestDodge(in BufferedCommand command)
        {
            Machine.GetState<DodgeRollState>(PlayerStateId.DodgeRoll).Prepare(command.MoveInput);
            Machine.ChangeState(PlayerStateId.DodgeRoll);
        }

        /// <summary>檢查耐力後翻滾；耐力不足時記錄並回傳 false。</summary>
        protected bool TryDodge(in BufferedCommand command)
        {
            if (!Ctx.Stamina.CanAfford(Ctx.Dodge.staminaCost))
            {
                Debug.Log($"<color=#ffe066>[Stamina]</color> 耐力不足（{Ctx.Stamina.Current:F0}），無法翻滾");
                return false;
            }
            RequestDodge(command);
            return true;
        }

        /// <summary>依招式是否可蓄力，進入 ChargeSlash 或 WideSlash（一般攻擊）狀態。</summary>
        protected bool RequestAttack(AttackActionSO action, bool isDrawAttack = false)
        {
            if (action == null) return false;

            var id = action.isChargeable ? PlayerStateId.ChargeSlash : PlayerStateId.WideSlash;
            Machine.GetState<AttackStateBase>(id).Prepare(action, isDrawAttack);
            Machine.ChangeState(id);
            return true;
        }

        /// <summary>使用目前選擇的道具（只能在納刀時呼叫）。不能用時在 HUD 顯示原因並回傳 false。</summary>
        protected bool TryUseItem()
        {
            var inv = Ctx.Inventory;
            if (inv == null) return false;
            if (!inv.CanUseSelected(out string reason))
            {
                inv.NotifyUseFailed(reason);
                return false;
            }
            Machine.GetState<UseItemState>(PlayerStateId.UseItem).Prepare(inv.Selected.item);
            Machine.ChangeState(PlayerStateId.UseItem);
            return true;
        }

        /// <summary>依目前拔刀/納刀回到對應的移動狀態。</summary>
        protected void ReturnToLocomotion()
        {
            Machine.ChangeState(Ctx.IsWeaponDrawn ? PlayerStateId.DrawnLocomotion : PlayerStateId.SheathedLocomotion);
        }

        // ───── 共用移動輔助 ─────

        /// <summary>以指定速度依搖桿移動並轉向（拔刀慢走、收刀中移動等）。回傳搖桿推動量。</summary>
        protected float MoveWithInput(float speed, float turnSpeed, float dt)
        {
            var cfg = Ctx.Locomotion;
            Vector2 input = Ctx.Input.Move;
            float magnitude = input.magnitude;

            if (magnitude < cfg.inputDeadzone)
            {
                Decelerate(dt);
                return 0f;
            }

            Vector3 dir = Ctx.CameraRelative(input).normalized;
            float targetSpeed = speed * Mathf.Clamp01(magnitude);
            float accel = targetSpeed >= Ctx.Motor.PlanarSpeed ? cfg.acceleration : cfg.deceleration;
            Ctx.Motor.MoveTowardsVelocity(dir * targetSpeed, accel, dt);
            Ctx.Motor.RotateTowards(dir, turnSpeed, dt);
            return magnitude;
        }

        /// <summary>原地依搖桿方向轉向（蓄力中、出招前段）。</summary>
        protected void RotateWithInput(float turnSpeed, float dt)
        {
            Vector2 input = Ctx.Input.Move;
            if (input.magnitude < Ctx.Locomotion.inputDeadzone) return;
            Ctx.Motor.RotateTowards(Ctx.CameraRelative(input), turnSpeed, dt);
        }

        protected void Decelerate(float dt)
            => Ctx.Motor.MoveTowardsVelocity(Vector3.zero, Ctx.Locomotion.deceleration, dt);
    }
}
