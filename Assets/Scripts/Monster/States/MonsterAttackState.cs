using System.Collections.Generic;
using MH.Combat;
using MH.Data;
using UnityEngine;

namespace MH.Monster
{
    /// <summary>
    /// 執行一招 MonsterAttackSO：
    ///   Windup（追蹤轉向、眼睛閃光預告）→ Active（判定 + 前衝 / 旋轉）→ Recover（破綻）
    /// 判定：Tracer = 該部位的 WeaponTracer 軌跡採樣；Sphere = 範圍（咆哮）。
    /// </summary>
    public class MonsterAttackState : MonsterState
    {
        enum Phase { Windup, Active, Recover }

        static readonly Color WarnColor = new Color(1f, 0.95f, 0.85f);
        static readonly Color NormalEye = new Color(1f, 0.85f, 0.2f);
        static readonly Color EnragedEye = new Color(1f, 0.1f, 0.05f);

        readonly Collider[] _results = new Collider[16];
        readonly HashSet<IDamageable> _sphereHits = new();

        MonsterAttackSO _prepared;
        MonsterAttackSO _attack;
        Phase _phase;
        float _phaseTime;
        readonly List<WeaponTracer> _tracers = new();
        bool _logged;

        public MonsterAttackState(MonsterContext ctx, MonsterStateMachine machine) : base(ctx, machine) { }

        public override MonsterStateId Id => MonsterStateId.Attack;
        public override bool CanBeInterrupted => _attack == null || _attack.canBeFlinched;
        public override string DebugInfo => _attack != null ? $"{_attack.attackId}  {_phase}  {_phaseTime:F2}s" : "—";

        public void Prepare(MonsterAttackSO attack) => _prepared = attack;

        protected override void OnEnter()
        {
            _attack = _prepared;
            _prepared = null;
            _phase = Phase.Windup;
            _phaseTime = 0f;
            _tracers.Clear();
            _logged = false;
            Ctx.CurrentAttack = _attack;

            if (_attack == null)
            {
                Machine.ChangeState(MonsterStateId.Chase);
                return;
            }

            // tracerName 可用逗號列出多個部位（例如 "ClawL,ClawR"）
            if (_attack.hitShape == MonsterHitShape.Tracer && !string.IsNullOrEmpty(_attack.tracerName))
            {
                foreach (var raw in _attack.tracerName.Split(','))
                {
                    var key = raw.Trim();
                    if (key.Length > 0 && Ctx.Tracers.TryGetValue(key, out var tracer)) _tracers.Add(tracer);
                }
            }

            Ctx.Visual.SetPose(WindupPose(_attack.type));
            Ctx.Visual.OnAttackPhase(_attack, 0, _attack.windup);
            Ctx.Visual.SetEyes(WarnColor);
            Debug.Log($"<color=#ff7043>[Monster]</color> {Ctx.Data.displayName} → {_attack.attackId}" +
                      (Ctx.Enraged ? "（憤怒）" : string.Empty));
        }

        protected override void OnExit()
        {
            EndTracers();
            Ctx.CurrentAttack = null;
            Ctx.Visual.SetEyes(Ctx.Enraged ? EnragedEye : NormalEye);

            if (_attack != null)
                Ctx.Cooldowns[_attack] = _attack.cooldown * Ctx.CooldownMultiplier;
        }

        protected override void OnTick(float dt)
        {
            if (_attack == null) return;
            _phaseTime += dt;

            switch (_phase)
            {
                case Phase.Windup:
                    Decelerate(dt);
                    if (_attack.trackTargetDuringWindup && Ctx.HasTarget)
                        Ctx.Motor.RotateTowards(Ctx.ToTarget, _attack.trackTurnSpeed * Ctx.SpeedMultiplier, dt);

                    Ctx.Visual.SetPoseT(_attack.windup > 0f ? _phaseTime / _attack.windup : 1f);
                    if (_phaseTime >= _attack.windup) BeginActive();
                    break;

                case Phase.Active:
                    float t = _phaseTime / _attack.active;
                    Ctx.Visual.SetPoseT(t);

                    if (_attack.moveSpeed > 0f)
                        Ctx.Motor.SetPlanarVelocity(Ctx.Root.forward * (_attack.moveSpeed * Ctx.SpeedMultiplier));
                    else
                        Decelerate(dt);

                    if (Mathf.Abs(_attack.spinDegrees) > 0.01f)
                        Ctx.Motor.RotateBy(_attack.spinDegrees / _attack.active * dt);

                    if (_attack.hitShape == MonsterHitShape.Sphere) SphereCheck();

                    if (_phaseTime >= _attack.active) BeginRecover();
                    break;

                case Phase.Recover:
                    Decelerate(dt);
                    Ctx.Visual.SetPoseT(_attack.recover > 0f ? _phaseTime / _attack.recover : 1f);
                    if (_phaseTime >= _attack.recover) Machine.ChangeState(MonsterStateId.Chase);
                    break;
            }

            Ctx.Visual.SetMoveSpeed(Ctx.Motor.PlanarSpeed);
        }

        void BeginActive()
        {
            _phase = Phase.Active;
            _phaseTime = 0f;
            Ctx.Visual.SetPose(ActivePose(_attack.type));
            Ctx.Visual.OnAttackPhase(_attack, 1, _attack.active);
            Ctx.Visual.SetEyes(Ctx.Enraged ? EnragedEye : NormalEye);
            _sphereHits.Clear();

            if (_attack.hitShape == MonsterHitShape.Tracer)
            {
                if (_tracers.Count > 0)
                {
                    var ctx = BuildContext();
                    foreach (var t in _tracers) t.BeginTrace(ctx);
                }
                else if (!_logged)
                {
                    _logged = true;
                    Debug.LogWarning($"[Monster] 找不到名為「{_attack.tracerName}」的判定（WeaponTracer）。");
                }
            }
        }

        void BeginRecover()
        {
            _phase = Phase.Recover;
            _phaseTime = 0f;
            EndTracers();
            Ctx.Visual.OnAttackPhase(_attack, 2, _attack.recover);   // 方塊版：回到移動姿勢；動畫版：播收招段
        }

        void EndTracers()
        {
            foreach (var t in _tracers) t.EndTrace();
        }

        AttackContext BuildContext() => new AttackContext
        {
            Attacker = Ctx.Root.gameObject,
            AttackerClock = Ctx.Controller,
            ActionId = _attack.attackId,
            RawAttack = _attack.damage * Ctx.DamageMultiplier,
            MotionValue = 100f,
            Multiplier = 1f,
            Affinity = 0f,
            Hitstop = _attack.hitstop,
            HitstopTargetToo = true,
            Reaction = _attack.reaction,
            DamageType = DamageType.Blunt,
            CameraShake = _attack.cameraShake,
        };

        void SphereCheck()
        {
            Vector3 center = Ctx.Root.TransformPoint(_attack.sphereOffset);
            int count = Physics.OverlapSphereNonAlloc(center, _attack.sphereRadius, _results, Ctx.TargetMask, QueryTriggerInteraction.Collide);
            var ctx = BuildContext();

            for (int i = 0; i < count; i++)
            {
                if (!Hurtbox.TryGet(_results[i], out var hurtbox)) continue;
                var owner = hurtbox.Owner;
                if (owner == null || owner.Root == Ctx.Root.gameObject) continue;
                if (!_sphereHits.Add(owner)) continue;

                Vector3 dir = owner.Root.transform.position - Ctx.Root.position;
                var hit = DamageCalculator.Build(ctx, hurtbox, _results[i].ClosestPoint(center), dir);
                if (_attack.damage <= 0f) hit.Damage = 0f;   // 咆哮：只有反應、沒有傷害

                if (owner.ReceiveHit(hit))
                    HitstopService.Apply(Ctx.Controller, owner.Root.GetComponent<IClockOwner>(), hit.Hitstop, true);
            }
        }

        static MonsterPose WindupPose(MonsterAttackType type) => type switch
        {
            MonsterAttackType.Bite => MonsterPose.BiteWindup,
            MonsterAttackType.TailSpin => MonsterPose.TailWindup,
            MonsterAttackType.Charge => MonsterPose.ChargeWindup,
            MonsterAttackType.Roar => MonsterPose.RoarWindup,
            _ => MonsterPose.Locomotion,
        };

        static MonsterPose ActivePose(MonsterAttackType type) => type switch
        {
            MonsterAttackType.Bite => MonsterPose.BiteStrike,
            MonsterAttackType.TailSpin => MonsterPose.TailSpin,
            MonsterAttackType.Charge => MonsterPose.Charging,
            MonsterAttackType.Roar => MonsterPose.Roar,
            _ => MonsterPose.Locomotion,
        };
    }
}
