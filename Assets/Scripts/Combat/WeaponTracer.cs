using System;
using System.Collections.Generic;
using UnityEngine;

namespace MH.Combat
{
    /// <summary>
    /// 武器軌跡採樣判定（取代 OnTriggerEnter）。
    ///
    /// BeginTrace(ctx) → 每幀 LateUpdate：
    ///   取上一幀與本幀的各採樣點，在兩個劍姿之間插值補樣（避免高速揮擊穿透），
    ///   對每一小段劍身做 Physics.OverlapBoxNonAlloc，
    ///   以 HitList 過濾同一次揮擊對同一受擊者的重複命中。
    /// → EndTrace()
    ///
    /// 同一幀掃到同一受擊者的多個部位時，取肉質最高的部位結算（弱點優先）。
    /// 放在 LateUpdate：Animator / 姿勢在 Update 後才是本幀的最終位置。
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class WeaponTracer : MonoBehaviour
    {
        const int MaxSubSteps = 16;

        [Tooltip("劍根 → 劍尖的採樣點（建議 4~6 個）")]
        [SerializeField] Transform[] tracePoints = Array.Empty<Transform>();
        [Tooltip("只查詢這些 Layer（建議 EnemyHurtbox）")]
        [SerializeField] LayerMask hurtboxMask = ~0;
        [Tooltip("判定盒寬度（劍身寬，m）")]
        [SerializeField] float bladeWidth = 0.35f;
        [Tooltip("判定盒厚度（m）")]
        [SerializeField] float bladeThickness = 0.25f;
        [Tooltip("插值子步長上限（m）")]
        [SerializeField] float maxStepDistance = 0.15f;

        [Header("Debug")]
        [SerializeField] bool debugDraw = true;
        [SerializeField] float debugDrawDuration = 0.4f;

        struct Candidate
        {
            public Hurtbox Hurtbox;
            public Vector3 Point;
        }

        struct DebugBox
        {
            public Vector3 Center;
            public Vector3 HalfExtents;
            public Quaternion Rotation;
            public float Time;
            public bool Hit;
        }

        readonly Collider[] _results = new Collider[32];
        readonly HitList _hitList = new();
        readonly Dictionary<IDamageable, Candidate> _candidates = new();
        readonly List<IDamageable> _candidateOrder = new();
        readonly List<DebugBox> _debugBoxes = new();

        Vector3[] _prev;
        Vector3[] _cur;
        AttackContext _ctx;
        bool _tracing;
        bool _firstFrame;

        public bool IsTracing => _tracing;
        /// <summary>劍根 → 劍尖的採樣點（刀光、特效用）。</summary>
        public System.Collections.Generic.IReadOnlyList<Transform> TracePoints => tracePoints;
        public int HitCount => _hitList.Count;

        /// <summary>攻擊方：此武器打中了誰（傷害已成立）。</summary>
        public event Action<HitInfo> OnHit;

        void Awake()
        {
            AllocateBuffers();
        }

        void AllocateBuffers()
        {
            int n = tracePoints != null ? tracePoints.Length : 0;
            _prev = new Vector3[n];
            _cur = new Vector3[n];
        }

        public void BeginTrace(in AttackContext context)
        {
            if (tracePoints == null || tracePoints.Length < 2)
            {
                Debug.LogWarning("[WeaponTracer] 至少需要 2 個 tracePoints。", this);
                return;
            }
            if (_prev == null || _prev.Length != tracePoints.Length) AllocateBuffers();

            _ctx = context;
            _hitList.Clear();
            Capture(_prev);
            _tracing = true;
            _firstFrame = true;
        }

        public void EndTrace()
        {
            _tracing = false;
        }

        /// <summary>多段攻擊：允許再次命中同一目標。</summary>
        public void ResetHitList() => _hitList.Clear();

        void LateUpdate()
        {
            PruneDebugBoxes();
            if (!_tracing) return;

            // 頓幀中劍不會動，跳過查詢；解凍後從凍結前的位置繼續插值
            var clock = _ctx.AttackerClock?.Clock;
            if (clock != null && clock.IsFrozen) return;

            Capture(_cur);
            Sweep();

            var tmp = _prev;
            _prev = _cur;
            _cur = tmp;
            _firstFrame = false;
        }

        void Capture(Vector3[] buffer)
        {
            for (int i = 0; i < tracePoints.Length; i++)
                buffer[i] = tracePoints[i].position;
        }

        void Sweep()
        {
            _candidates.Clear();
            _candidateOrder.Clear();

            for (int i = 0; i < tracePoints.Length - 1; i++)
            {
                Vector3 a0 = _prev[i], a1 = _cur[i];
                Vector3 b0 = _prev[i + 1], b1 = _cur[i + 1];

                float travel = Mathf.Max(Vector3.Distance(a0, a1), Vector3.Distance(b0, b1));
                int steps = Mathf.Clamp(Mathf.CeilToInt(travel / Mathf.Max(0.01f, maxStepDistance)), 1, MaxSubSteps);

                // 第一幀也要檢查起始姿勢（s = 0）
                for (int s = _firstFrame ? 0 : 1; s <= steps; s++)
                {
                    float t = (float)s / steps;
                    QuerySegment(Vector3.Lerp(a0, a1, t), Vector3.Lerp(b0, b1, t));
                }
            }

            ResolveCandidates();
        }

        void QuerySegment(Vector3 a, Vector3 b)
        {
            Vector3 axis = b - a;
            float length = axis.magnitude;
            if (length < 0.0001f) return;

            Vector3 center = (a + b) * 0.5f;
            Vector3 up = transform.up;
            if (Mathf.Abs(Vector3.Dot(up, axis / length)) > 0.99f) up = transform.right;
            Quaternion rotation = Quaternion.LookRotation(axis / length, up);
            Vector3 half = new Vector3(bladeWidth * 0.5f, bladeThickness * 0.5f, length * 0.5f + 0.02f);

            int count = Physics.OverlapBoxNonAlloc(center, half, _results, rotation, hurtboxMask, QueryTriggerInteraction.Collide);
            bool anyHit = false;

            for (int i = 0; i < count; i++)
            {
                if (!Hurtbox.TryGet(_results[i], out var hurtbox)) continue;

                var owner = hurtbox.Owner;
                if (owner == null || owner.Root == _ctx.Attacker) continue;
                if (_hitList.Contains(owner)) continue;

                anyHit = true;
                var point = _results[i].ClosestPoint(center);

                if (_candidates.TryGetValue(owner, out var existing))
                {
                    if (hurtbox.Hitzone > existing.Hurtbox.Hitzone)
                        _candidates[owner] = new Candidate { Hurtbox = hurtbox, Point = point };
                }
                else
                {
                    _candidates.Add(owner, new Candidate { Hurtbox = hurtbox, Point = point });
                    _candidateOrder.Add(owner);
                }
            }

            if (debugDraw)
                _debugBoxes.Add(new DebugBox { Center = center, HalfExtents = half, Rotation = rotation, Time = Time.time, Hit = anyHit });
        }

        void ResolveCandidates()
        {
            for (int i = 0; i < _candidateOrder.Count; i++)
            {
                var owner = _candidateOrder[i];
                var candidate = _candidates[owner];
                if (!_hitList.TryAdd(owner)) continue;

                Vector3 dir = owner.Root.transform.position - (_ctx.Attacker != null ? _ctx.Attacker.transform.position : transform.position);
                var hit = DamageCalculator.Build(_ctx, candidate.Hurtbox, candidate.Point, dir);

                if (!owner.ReceiveHit(hit)) continue;

                HitstopService.Apply(_ctx.AttackerClock, owner.Root.GetComponent<IClockOwner>(), hit.Hitstop, _ctx.HitstopTargetToo);
                OnHit?.Invoke(hit);
            }
        }

        void PruneDebugBoxes()
        {
            if (_debugBoxes.Count == 0) return;
            float now = Time.time;
            int remove = 0;
            while (remove < _debugBoxes.Count && now - _debugBoxes[remove].Time > debugDrawDuration) remove++;
            if (remove > 0) _debugBoxes.RemoveRange(0, remove);
        }

        void OnDrawGizmos()
        {
            if (!debugDraw) return;

            float now = Application.isPlaying ? Time.time : 0f;
            for (int i = _debugBoxes.Count - 1; i >= 0; i--)
            {
                var box = _debugBoxes[i];
                float age = now - box.Time;
                if (age > debugDrawDuration)
                {
                    _debugBoxes.RemoveAt(i);
                    continue;
                }

                float alpha = 1f - age / debugDrawDuration;
                Gizmos.color = box.Hit ? new Color(1f, 0.2f, 0.2f, alpha) : new Color(0.3f, 1f, 0.4f, alpha * 0.6f);
                Gizmos.matrix = Matrix4x4.TRS(box.Center, box.Rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, box.HalfExtents * 2f);
            }
            Gizmos.matrix = Matrix4x4.identity;

            if (tracePoints == null) return;
            Gizmos.color = Color.yellow;
            for (int i = 0; i < tracePoints.Length; i++)
                if (tracePoints[i] != null) Gizmos.DrawSphere(tracePoints[i].position, 0.025f);
        }

        void OnDisable()
        {
            _tracing = false;
        }
    }
}
