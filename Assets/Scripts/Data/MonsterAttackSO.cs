using MH.Combat;
using UnityEngine;

namespace MH.Data
{
    public enum MonsterAttackType
    {
        Bite,       // 咬擊：頭往前咬 + 小幅前衝
        TailSpin,   // 甩尾迴旋：原地轉一圈
        Charge,     // 衝撞：長距離直線衝刺
        Roar,       // 咆哮：範圍定身（無傷害）
    }

    public enum MonsterHitShape
    {
        Tracer,     // 用部位上的 WeaponTracer 軌跡採樣（頭、尾、身體）
        Sphere,     // 以怪物為中心的球形範圍（咆哮）
    }

    /// <summary>
    /// 怪物的一招。時間軸以秒為單位：Windup（預備 / 追蹤）→ Active（判定 + 位移）→ Recover（破綻）。
    /// </summary>
    [CreateAssetMenu(fileName = "NewMonsterAttack", menuName = "MH/Monster/Attack")]
    public class MonsterAttackSO : ScriptableObject
    {
        public string attackId = "Bite";
        public MonsterAttackType type = MonsterAttackType.Bite;

        [Header("使用條件")]
        [Min(0f)] public float minRange;
        [Min(0f)] public float maxRange = 5f;
        [Tooltip("目標相對怪物正面的角度範圍（0 = 正前方，180 = 正後方）")]
        [Range(0f, 180f)] public float minAngle;
        [Range(0f, 180f)] public float maxAngle = 40f;
        [Min(0f)] public float weight = 1f;
        [Min(0f)] public float cooldown = 3f;
        public bool onlyWhenEnraged;

        [Header("時間軸（秒）")]
        [Min(0f)] public float windup = 0.6f;
        [Min(0.01f)] public float active = 0.3f;
        [Min(0f)] public float recover = 1f;
        [Tooltip("預備期間持續轉向目標")]
        public bool trackTargetDuringWindup = true;
        [Min(0f)] public float trackTurnSpeed = 150f;

        [Header("Active 期間位移")]
        [Tooltip("往前移動速度（m/s）：咬擊前衝、衝撞")]
        [Min(0f)] public float moveSpeed;
        [Tooltip("原地旋轉角度：甩尾迴旋 = 360")]
        public float spinDegrees;

        [Header("判定")]
        public MonsterHitShape hitShape = MonsterHitShape.Tracer;
        [Tooltip("Tracer：使用哪個部位的判定（Head / Tail / Body）")]
        public string tracerName = "Head";
        [Tooltip("Sphere：中心（怪物區域座標）")]
        public Vector3 sphereOffset = new Vector3(0f, 1.5f, 0f);
        [Min(0f)] public float sphereRadius = 8f;

        [Header("傷害")]
        [Min(0f)] public float damage = 30f;
        public HitReactionType reaction = HitReactionType.Knockback;
        [Min(0f)] public float hitstop = 0.08f;
        [Min(0f)] public float cameraShake = 0.3f;

        [Header("其他")]
        [Tooltip("false：這招進行中不會因部位累積傷害而硬直（咆哮）")]
        public bool canBeFlinched = true;

        public float TotalDuration => windup + active + recover;
    }
}
