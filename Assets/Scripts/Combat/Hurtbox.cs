using System.Collections.Generic;
using UnityEngine;

namespace MH.Combat
{
    /// <summary>
    /// 受擊判定區（Trigger Collider）。本身不寫任何 OnTrigger*：
    /// 只被 WeaponTracer 以 OverlapBox 查詢。肉質（hitzone）決定此部位的承傷比例。
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class Hurtbox : MonoBehaviour
    {
        static readonly Dictionary<Collider, Hurtbox> s_registry = new();

        [SerializeField] string partId = "Body";
        [Tooltip("肉質 0~100：此部位承受的傷害比例")]
        [Range(0f, 100f)] [SerializeField] float hitzone = 45f;
        [SerializeField] bool isWeakPoint;
        [Tooltip("留空則自動往父物件尋找 DamageReceiver")]
        [SerializeField] DamageReceiver receiver;

        Collider _collider;

        public string PartId => partId;
        public float Hitzone => hitzone;
        public bool IsWeakPoint => isWeakPoint;
        public IDamageable Owner => receiver;
        public Collider Collider => _collider;

        void Awake()
        {
            _collider = GetComponent<Collider>();
            _collider.isTrigger = true;
            if (receiver == null) receiver = GetComponentInParent<DamageReceiver>();
            if (receiver == null)
                Debug.LogWarning($"[Hurtbox] {name} 找不到 DamageReceiver。", this);
        }

        void OnEnable()
        {
            if (_collider == null) _collider = GetComponent<Collider>();
            s_registry[_collider] = this;
        }

        void OnDisable()
        {
            if (_collider != null) s_registry.Remove(_collider);
        }

        /// <summary>以 Collider 快速查詢 Hurtbox（避免每次 GetComponent）。</summary>
        public static bool TryGet(Collider collider, out Hurtbox hurtbox)
            => s_registry.TryGetValue(collider, out hurtbox) && hurtbox != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_registry.Clear();

        void OnDrawGizmos()
        {
            var col = GetComponent<Collider>();
            if (col == null) return;
            Gizmos.color = isWeakPoint ? new Color(1f, 0.3f, 0.2f, 0.35f) : new Color(0.2f, 0.8f, 1f, 0.25f);
            var b = col.bounds;
            Gizmos.DrawWireCube(b.center, b.size);
        }
    }
}
