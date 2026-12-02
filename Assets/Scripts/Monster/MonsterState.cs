using MH.Core;
using MH.Data;

namespace MH.Monster
{
    public enum MonsterStateId
    {
        Idle,
        Chase,
        Attack,
        Flinch,
        Down,
        Dead,
        Retreat,
    }

    public class MonsterStateMachine : StateMachine<MonsterStateId, MonsterState>
    {
        public void Register(MonsterState state) => Register(state.Id, state);

        public void RequestAttack(MonsterAttackSO attack)
        {
            if (attack == null) return;
            GetState<MonsterAttackState>(MonsterStateId.Attack).Prepare(attack);
            ChangeState(MonsterStateId.Attack);
        }
    }

    public abstract class MonsterState : IState
    {
        protected readonly MonsterContext Ctx;
        protected readonly MonsterStateMachine Machine;

        protected MonsterState(MonsterContext ctx, MonsterStateMachine machine)
        {
            Ctx = ctx;
            Machine = machine;
        }

        public abstract MonsterStateId Id { get; }
        public float StateTime { get; private set; }

        /// <summary>部位硬直 / 倒地能否打斷這個狀態。</summary>
        public virtual bool CanBeInterrupted => true;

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

        public void FixedTick(float dt) { }

        protected virtual void OnEnter() { }
        protected virtual void OnExit() { }
        protected virtual void OnTick(float dt) { }

        protected void Decelerate(float dt) => Ctx.Motor.MoveTowardsVelocity(UnityEngine.Vector3.zero, Ctx.Data.acceleration * 1.5f, dt);
    }
}
