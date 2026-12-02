using UnityEngine;

namespace MH.Combat
{
    /// <summary>
    /// 傷害公式（純函式）：
    ///   傷害 = 攻擊力 × (動作值 / 100) × 蓄力倍率 × (肉質 / 100) × 會心修正
    /// 會心：正會心 ×1.25、負會心 ×0.75（機率 = |會心率| %）。
    /// </summary>
    public static class DamageCalculator
    {
        public const float PositiveCritMultiplier = 1.25f;
        public const float NegativeCritMultiplier = 0.75f;

        public static HitInfo Build(in AttackContext ctx, Hurtbox hurtbox, Vector3 point, Vector3 direction)
        {
            float hitzone = hurtbox != null ? hurtbox.Hitzone : 100f;

            bool crit = false;
            float critMult = 1f;
            if (Mathf.Abs(ctx.Affinity) > 0.01f && Random.value < Mathf.Abs(ctx.Affinity) / 100f)
            {
                crit = true;
                critMult = ctx.Affinity > 0f ? PositiveCritMultiplier : NegativeCritMultiplier;
            }

            float damage = ctx.RawAttack * (ctx.MotionValue / 100f) * ctx.Multiplier * (hitzone / 100f) * critMult;

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f && ctx.Attacker != null) direction = ctx.Attacker.transform.forward;
            direction.y = 0f;

            return new HitInfo
            {
                Attacker = ctx.Attacker,
                Hurtbox = hurtbox,
                PartId = hurtbox != null ? hurtbox.PartId : "—",
                Damage = Mathf.Max(1f, Mathf.Floor(damage)),
                IsCritical = crit,
                IsWeakPoint = hurtbox != null && hurtbox.IsWeakPoint,
                Hitzone = hitzone,
                Point = point,
                Direction = direction.normalized,
                Reaction = ctx.Reaction,
                DamageType = ctx.DamageType,
                Hitstop = ctx.Hitstop,
                CameraShake = ctx.CameraShake,
                ActionId = ctx.ActionId,
                ChargeLevel = ctx.ChargeLevel,
            };
        }
    }
}
