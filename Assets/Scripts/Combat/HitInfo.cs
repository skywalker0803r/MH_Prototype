using UnityEngine;

namespace MH.Combat
{
    /// <summary>一次揮擊的參數（由攻擊狀態在 HitboxOn 時建立，交給 WeaponTracer）。</summary>
    public struct AttackContext
    {
        public GameObject Attacker;
        public IClockOwner AttackerClock;

        public string ActionId;
        public int ChargeLevel;
        public bool Overcharged;

        public float RawAttack;
        public float Affinity;          // 會心率 %（可為負）
        public float MotionValue;       // 已乘上該段命中的 MV 比例
        public float Multiplier;        // 蓄力倍率

        public float Hitstop;
        public bool HitstopTargetToo;
        public HitReactionType Reaction;
        public DamageType DamageType;
        public float CameraShake;
    }

    /// <summary>一次命中的結果。</summary>
    public struct HitInfo
    {
        public GameObject Attacker;
        public Hurtbox Hurtbox;         // 可為 null（例如範圍攻擊直接對 IDamageable 結算）
        public string PartId;

        public float Damage;
        public bool IsCritical;
        public bool IsWeakPoint;
        public float Hitzone;

        public Vector3 Point;
        /// <summary>攻擊方向（水平、已正規化）：從攻擊者指向受擊者。擊退用。</summary>
        public Vector3 Direction;

        public HitReactionType Reaction;
        public DamageType DamageType;
        public float Hitstop;
        public float CameraShake;

        public string ActionId;
        public int ChargeLevel;
    }
}
