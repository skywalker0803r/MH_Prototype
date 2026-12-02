using System.Collections.Generic;
using MH.Combat;
using MH.Core;
using MH.Data;
using UnityEngine;

namespace MH.Monster
{
    /// <summary>怪物狀態共用的依賴容器（同 PlayerContext 的概念）。</summary>
    public class MonsterContext
    {
        public MonsterController Controller;
        public Transform Root;
        public MonsterDataSO Data;
        public MonsterMotor Motor;
        public IMonsterVisual Visual = NullMonsterVisual.Instance;
        public LocalClock Clock;
        public DamageReceiver Receiver;
        public MonsterPartTracker Parts;
        public LayerMask TargetMask;

        public readonly Dictionary<string, WeaponTracer> Tracers = new();
        public readonly Dictionary<MonsterAttackSO, float> Cooldowns = new();

        public Transform Target;
        public DamageReceiver TargetReceiver;

        public bool Discovered;
        public bool Enraged;
        public float EnrageTimer;
        public float DamageSinceEnrage;
        public bool PendingRoar;
        public MonsterAttackSO CurrentAttack;

        /// <summary>逃跑目的地（有值 = 正在換區域）。到達後清除。</summary>
        public Vector3? RetreatDestination;

        public float SpeedMultiplier => Enraged ? Data.enragedSpeedMultiplier : 1f;
        public float DamageMultiplier => Enraged ? Data.enragedDamageMultiplier : 1f;
        public float CooldownMultiplier => Enraged ? Data.enragedCooldownMultiplier : 1f;

        public bool HasTarget => Target != null && (TargetReceiver == null || !TargetReceiver.IsDead);

        public Vector3 ToTarget
        {
            get
            {
                if (Target == null) return Vector3.zero;
                var v = Target.position - Root.position;
                v.y = 0f;
                return v;
            }
        }

        public float DistanceToTarget => ToTarget.magnitude;

        /// <summary>目標相對怪物正面的夾角（0 ~ 180）。</summary>
        public float AngleToTarget
        {
            get
            {
                var v = ToTarget;
                return v.sqrMagnitude < 0.0001f ? 0f : Vector3.Angle(Root.forward, v);
            }
        }

        public bool IsOnCooldown(MonsterAttackSO attack) => Cooldowns.TryGetValue(attack, out var t) && t > 0f;
    }
}
