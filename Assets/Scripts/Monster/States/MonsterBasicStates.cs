using System.Collections.Generic;
using MH.Data;
using UnityEngine;

namespace MH.Monster
{
    /// <summary>待機：還沒發現獵人。獵人進入感知範圍（或被打）→ 咆哮 → 追擊。</summary>
    public class MonsterIdleState : MonsterState
    {
        public MonsterIdleState(MonsterContext ctx, MonsterStateMachine machine) : base(ctx, machine) { }
        public override MonsterStateId Id => MonsterStateId.Idle;

        protected override void OnEnter()
        {
            Ctx.Visual.SetPose(MonsterPose.Locomotion);
        }

        protected override void OnTick(float dt)
        {
            Decelerate(dt);
            Ctx.Visual.SetMoveSpeed(Ctx.Motor.PlanarSpeed);

            bool sees = Ctx.HasTarget && Ctx.DistanceToTarget <= Ctx.Data.detectRange;
            if (!sees && !Ctx.Discovered) return;

            if (!Ctx.Discovered)
            {
                Ctx.Discovered = true;
                Debug.Log($"<color=#ff7043>[Monster]</color> {Ctx.Data.displayName} 發現獵人！");
            }

            if (Ctx.Data.roar != null) Machine.RequestAttack(Ctx.Data.roar);
            else Machine.ChangeState(MonsterStateId.Chase);
        }
    }

    /// <summary>
    /// 追擊：朝獵人移動 / 轉向，每 decisionInterval 評估一次可用招式（距離、角度、冷卻、權重隨機）。
    /// 每招結束後會發呆 pauseAfterAttack 秒 —— 這是給獵人的破綻。
    /// </summary>
    public class MonsterChaseState : MonsterState
    {
        readonly List<MonsterAttackSO> _candidates = new();
        float _decisionTimer;

        public MonsterChaseState(MonsterContext ctx, MonsterStateMachine machine) : base(ctx, machine) { }
        public override MonsterStateId Id => MonsterStateId.Chase;
        public override string DebugInfo => $"dist {Ctx.DistanceToTarget:F1}m  angle {Ctx.AngleToTarget:F0}°  think {_decisionTimer:F2}s";

        protected override void OnEnter()
        {
            var p = Ctx.Data.pauseAfterAttack;
            _decisionTimer = Machine.PreviousId == MonsterStateId.Attack || Machine.PreviousId == MonsterStateId.Flinch
                ? Random.Range(p.x, p.y) * Ctx.CooldownMultiplier
                : 0.2f;
            Ctx.Visual.SetPose(MonsterPose.Locomotion);
        }

        protected override void OnTick(float dt)
        {
            var data = Ctx.Data;

            if (Ctx.RetreatDestination.HasValue)
            {
                Machine.ChangeState(MonsterStateId.Retreat);
                return;
            }

            if (!Ctx.HasTarget || Ctx.DistanceToTarget > data.loseRange)
            {
                Debug.Log($"<color=#ff7043>[Monster]</color> 失去目標，回到待機");
                Ctx.Discovered = false;
                Machine.ChangeState(MonsterStateId.Idle);
                return;
            }

            if (Ctx.PendingRoar && data.roar != null)
            {
                Ctx.PendingRoar = false;
                Machine.RequestAttack(data.roar);
                return;
            }

            _decisionTimer -= dt;
            if (_decisionTimer <= 0f)
            {
                var attack = ChooseAttack();
                if (attack != null)
                {
                    Machine.RequestAttack(attack);
                    return;
                }
                _decisionTimer = data.decisionInterval;
            }

            // ── 移動：朝目標轉向，沿面向前進（大型怪物不會橫移） ──
            Vector3 to = Ctx.ToTarget;
            float dist = to.magnitude;
            Ctx.Motor.RotateTowards(to, data.turnSpeed * Ctx.SpeedMultiplier, dt);

            float speed = dist > data.runDistance ? data.runSpeed : data.walkSpeed;
            if (dist <= data.stopDistance) speed = 0f;
            // 角度太大時先轉身再走
            float angle = Ctx.AngleToTarget;
            speed *= Mathf.Clamp01(1f - (angle - 40f) / 80f);

            Ctx.Motor.MoveTowardsVelocity(Ctx.Root.forward * (speed * Ctx.SpeedMultiplier), data.acceleration, dt);
            Ctx.Visual.SetMoveSpeed(Ctx.Motor.PlanarSpeed);
        }

        MonsterAttackSO ChooseAttack()
        {
            _candidates.Clear();
            float total = 0f;
            float dist = Ctx.DistanceToTarget;
            float angle = Ctx.AngleToTarget;

            foreach (var a in Ctx.Data.attacks)
            {
                if (a == null || a.weight <= 0f || Ctx.IsOnCooldown(a)) continue;
                if (a.onlyWhenEnraged && !Ctx.Enraged) continue;
                if (dist < a.minRange || dist > a.maxRange) continue;
                if (angle < a.minAngle || angle > a.maxAngle) continue;
                _candidates.Add(a);
                total += a.weight;
            }

            if (_candidates.Count == 0) return null;

            float roll = Random.value * total;
            foreach (var a in _candidates)
            {
                roll -= a.weight;
                if (roll <= 0f) return a;
            }
            return _candidates[_candidates.Count - 1];
        }
    }

    /// <summary>部位硬直：短暫停止動作（會打斷大部分攻擊）。</summary>
    public class MonsterFlinchState : MonsterState
    {
        public MonsterFlinchState(MonsterContext ctx, MonsterStateMachine machine) : base(ctx, machine) { }
        public override MonsterStateId Id => MonsterStateId.Flinch;
        public override bool CanBeInterrupted => true;
        public override string DebugInfo => $"{StateTime:F2}/{Ctx.Data.flinchDuration:F2}s";

        protected override void OnEnter()
        {
            Ctx.Visual.SetPose(MonsterPose.Flinch);
            Ctx.Motor.Stop();
        }

        protected override void OnTick(float dt)
        {
            Decelerate(dt);
            Ctx.Visual.SetPoseT(StateTime / Ctx.Data.flinchDuration);
            Ctx.Visual.SetMoveSpeed(0f);
            if (StateTime >= Ctx.Data.flinchDuration) Machine.ChangeState(MonsterStateId.Chase);
        }
    }

    /// <summary>倒地（腳部累積傷害）：長時間無法動作，是獵人的蓄力大好機會。</summary>
    public class MonsterDownState : MonsterState
    {
        public MonsterDownState(MonsterContext ctx, MonsterStateMachine machine) : base(ctx, machine) { }
        public override MonsterStateId Id => MonsterStateId.Down;
        public override bool CanBeInterrupted => false;
        public override string DebugInfo => $"{StateTime:F2}/{Ctx.Data.downDuration:F2}s";

        protected override void OnEnter()
        {
            Ctx.Visual.SetPose(MonsterPose.Down);
            Ctx.Motor.Stop();
            Debug.Log($"<color=#ff7043>[Monster]</color> {Ctx.Data.displayName} 倒地！（{Ctx.Data.downDuration:F1} 秒）");
        }

        protected override void OnTick(float dt)
        {
            Decelerate(dt);
            Ctx.Visual.SetMoveSpeed(0f);
            // 最後 0.8 秒起身
            if (StateTime >= Ctx.Data.downDuration - 0.8f) Ctx.Visual.SetPose(MonsterPose.Locomotion);
            if (StateTime >= Ctx.Data.downDuration) Machine.ChangeState(MonsterStateId.Chase);
        }
    }

    /// <summary>討伐：倒下，respawnDelay 秒後重生（原型）。</summary>
    public class MonsterDeadState : MonsterState
    {
        public MonsterDeadState(MonsterContext ctx, MonsterStateMachine machine) : base(ctx, machine) { }
        public override MonsterStateId Id => MonsterStateId.Dead;
        public override bool CanBeInterrupted => false;
        public override string DebugInfo => $"重生 {Mathf.Max(0f, Ctx.Data.respawnDelay - StateTime):F1}s";

        protected override void OnEnter()
        {
            Ctx.Visual.SetPose(MonsterPose.Dead);
            Ctx.Motor.Stop();
            Ctx.CurrentAttack = null;
            foreach (var t in Ctx.Tracers.Values) t.EndTrace();
        }

        protected override void OnTick(float dt)
        {
            Ctx.Visual.SetMoveSpeed(0f);
            if (Ctx.Controller.AutoRespawn && Ctx.Data.respawnDelay > 0f && StateTime >= Ctx.Data.respawnDelay)
                Ctx.Controller.Respawn();
        }
    }
}
