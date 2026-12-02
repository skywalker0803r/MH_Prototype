using MH.Combat;
using MH.Core;
using UnityEngine;

namespace MH.Enemy
{
    /// <summary>
    /// 訓練木樁：擁有本地時鐘（會被頓幀凍結），受擊時閃白 + 依攻擊方向晃動。
    /// 統計連段傷害（2 秒內沒再被打就重置）。
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(DamageReceiver))]
    public class DummyController : MonoBehaviour, IClockOwner
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] Transform visualRoot;
        [SerializeField] Renderer[] flashRenderers = System.Array.Empty<Renderer>();
        [SerializeField] Color flashColor = Color.white;
        [SerializeField] float flashDuration = 0.12f;

        [Header("晃動（彈簧）")]
        [SerializeField] float wobblePerDamage = 0.12f;
        [SerializeField] float maxWobble = 25f;
        [SerializeField] float springStiffness = 140f;
        [SerializeField] float springDamping = 9f;

        [Header("連段統計")]
        [SerializeField] float comboResetTime = 2f;

        readonly LocalClock _clock = new();
        DamageReceiver _receiver;
        MaterialPropertyBlock _mpb;

        Vector3 _wobbleAxis = Vector3.right;
        float _wobbleAngle;
        float _wobbleVelocity;
        float _flashRemaining;
        float _sinceLastHit = 999f;

        public LocalClock Clock => _clock;
        public float ComboDamage { get; private set; }
        public int ComboHits { get; private set; }
        public HitInfo LastHit { get; private set; }

        void Awake()
        {
            _receiver = GetComponent<DamageReceiver>();
            _receiver.OnDamaged += HandleDamaged;
            _mpb = new MaterialPropertyBlock();
        }

        void OnDestroy()
        {
            if (_receiver != null) _receiver.OnDamaged -= HandleDamaged;
        }

        void Update()
        {
            _clock.Tick();
            float dt = _clock.DeltaTime;

            // 閃白用真實時間（頓幀期間保持白色更有打擊感）
            if (_flashRemaining > 0f)
            {
                _flashRemaining -= Time.deltaTime;
                if (_flashRemaining <= 0f) SetFlash(false);
            }

            _sinceLastHit += Time.deltaTime;
            if (_sinceLastHit > comboResetTime && ComboHits > 0)
            {
                ComboHits = 0;
                ComboDamage = 0f;
            }

            if (dt <= 0f || visualRoot == null) return;

            // 阻尼彈簧回正
            float accel = -springStiffness * _wobbleAngle - springDamping * _wobbleVelocity;
            _wobbleVelocity += accel * dt;
            _wobbleAngle += _wobbleVelocity * dt;
            visualRoot.localRotation = Quaternion.AngleAxis(_wobbleAngle, _wobbleAxis);
        }

        void HandleDamaged(HitInfo hit)
        {
            LastHit = hit;
            ComboHits++;
            ComboDamage += hit.Damage;
            _sinceLastHit = 0f;

            // 往攻擊方向晃（繞「水平且垂直於攻擊方向」的軸）
            Vector3 dir = hit.Direction.sqrMagnitude > 0.0001f ? hit.Direction : -transform.forward;
            Vector3 worldAxis = Vector3.Cross(Vector3.up, dir).normalized;
            _wobbleAxis = transform.InverseTransformDirection(worldAxis);
            _wobbleVelocity += Mathf.Min(hit.Damage * wobblePerDamage, maxWobble) * 12f;

            _flashRemaining = flashDuration + hit.Hitstop;
            SetFlash(true);
        }

        void SetFlash(bool on)
        {
            for (int i = 0; i < flashRenderers.Length; i++)
            {
                var r = flashRenderers[i];
                if (r == null) continue;
                if (on)
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, flashColor);
                    r.SetPropertyBlock(_mpb);
                }
                else
                {
                    r.SetPropertyBlock(null);
                }
            }
        }
    }
}
