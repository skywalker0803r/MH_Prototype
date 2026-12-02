using System;
using UnityEngine;

namespace MH.Combat
{
    /// <summary>
    /// 實體的血量與受擊入口（IDamageable 實作），掛在角色根。
    /// - HitFilter：由擁有者注入（例如玩家的無敵幀、霸體減傷），可修改 HitInfo 或拒絕。
    /// - 成立 / 被拒絕時分別廣播 CombatEvents.HitLanded / HitEvaded。
    /// </summary>
    public class DamageReceiver : MonoBehaviour, IDamageable
    {
        public delegate bool HitFilterDelegate(ref HitInfo hit);

        [SerializeField] float maxHealth = 150f;
        [Tooltip("訓練木樁用：血量歸零時自動回滿（不觸發死亡）")]
        [SerializeField] bool autoRefill;

        public float MaxHealth => maxHealth;
        public float Health { get; private set; }
        public float Normalized => maxHealth > 0f ? Health / maxHealth : 0f;
        public bool IsDead { get; private set; }
        public GameObject Root => gameObject;

        /// <summary>回傳 false 拒絕此次命中；可直接修改 hit（例如減傷）。</summary>
        public HitFilterDelegate HitFilter;

        public event Action<HitInfo> OnDamaged;
        public event Action<HitInfo> OnEvaded;
        public event Action OnDeath;

        void Awake()
        {
            Health = maxHealth;
        }

        public bool ReceiveHit(in HitInfo hit)
        {
            var h = hit;

            if (IsDead || (HitFilter != null && !HitFilter(ref h)))
            {
                OnEvaded?.Invoke(h);
                CombatEvents.RaiseEvaded(h);
                return false;
            }

            Health = Mathf.Max(0f, Health - h.Damage);
            OnDamaged?.Invoke(h);
            CombatEvents.RaiseHit(h);

            if (Health <= 0f)
            {
                if (autoRefill)
                {
                    Health = maxHealth;
                }
                else if (!IsDead)
                {
                    IsDead = true;
                    OnDeath?.Invoke();
                }
            }

            return true;
        }

        /// <summary>回復體力（不超過上限；已死亡無效）。</summary>
        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;
            Health = Mathf.Min(maxHealth, Health + amount);
        }

        public void ResetHealth()
        {
            Health = maxHealth;
            IsDead = false;
        }
    }
}
