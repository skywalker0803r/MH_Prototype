using System;
using MH.Combat;
using MH.Core;
using MH.Data;
using MH.Player;
using UnityEngine;

namespace MH.Monster
{
    /// <summary>
    /// 怪物組裝根：建立 MonsterContext、註冊狀態、處理受傷（部位硬直 / 倒地 / 破壞、憤怒、討伐）。
    /// 每幀順序：Clock.Tick → 冷卻 / 憤怒計時 → StateMachine.Tick → Motor.Step → Pose.Tick
    /// </summary>
    [DefaultExecutionOrder(-10)]
    [RequireComponent(typeof(MonsterMotor), typeof(DamageReceiver))]
    public class MonsterController : MonoBehaviour, IClockOwner
    {
        [Serializable]
        public struct NamedTracer
        {
            public string name;
            public WeaponTracer tracer;
        }

        [SerializeField] MonsterDataSO data;
        [Tooltip("方塊替身的程式化動作（沒有角色模型時使用）")]
        [SerializeField] MonsterPoseDriver pose;
        [Tooltip("角色模型的動畫（有指定且可用時優先）")]
        [SerializeField] MonsterAnimator monsterAnimator;
        [Tooltip("部位攻擊判定：名稱需對應 MonsterAttackSO.tracerName（Head / Tail / Body）")]
        [SerializeField] NamedTracer[] tracers = Array.Empty<NamedTracer>();
        [Tooltip("攻擊判定查詢的 Layer（PlayerHurtbox）")]
        [SerializeField] LayerMask targetMask = ~0;
        [SerializeField] bool logEvents = true;

        Vector3 _spawnPosition;
        Quaternion _spawnRotation;
        float _fightStartTime;

        public MonsterContext Context { get; private set; }
        public MonsterStateMachine StateMachine { get; private set; }
        public LocalClock Clock => Context?.Clock;
        public MonsterDataSO Data => data;

        /// <summary>false：AI 暫停（除錯用，F5）。</summary>
        public bool AiEnabled { get; set; } = true;

        /// <summary>true：討伐後 respawnDelay 秒重生（原型）。狩獵模式由 HuntManager 設為 false。</summary>
        public bool AutoRespawn { get; set; } = true;

        public bool IsDead => StateMachine != null && StateMachine.CurrentId == MonsterStateId.Dead;

        public event Action<string> OnPartBroken;
        public event Action OnSlain;
        /// <summary>開始逃跑（換區域）。</summary>
        public event Action OnRetreat;

        void Awake()
        {
            if (data == null)
            {
                Debug.LogError("[Monster] 未指定 MonsterDataSO。", this);
                enabled = false;
                return;
            }

            var receiver = GetComponent<DamageReceiver>();
            var motor = GetComponent<MonsterMotor>();
            motor.Init(data.gravity);

            Context = new MonsterContext
            {
                Controller = this,
                Root = transform,
                Data = data,
                Motor = motor,
                Clock = new LocalClock(),
                Receiver = receiver,
                Parts = new MonsterPartTracker(data),
                TargetMask = targetMask,
            };
            IMonsterVisual visual = NullMonsterVisual.Instance;
            if (monsterAnimator != null && monsterAnimator.IsReady) visual = monsterAnimator;
            else if (pose != null) visual = pose;
            Context.Visual = visual;
            Context.Visual.Bind(Context.Clock, data);

            foreach (var t in tracers)
                if (t.tracer != null && !string.IsNullOrEmpty(t.name)) Context.Tracers[t.name] = t.tracer;

            StateMachine = new MonsterStateMachine();
            StateMachine.Register(new MonsterIdleState(Context, StateMachine));
            StateMachine.Register(new MonsterChaseState(Context, StateMachine));
            StateMachine.Register(new MonsterAttackState(Context, StateMachine));
            StateMachine.Register(new MonsterFlinchState(Context, StateMachine));
            StateMachine.Register(new MonsterDownState(Context, StateMachine));
            StateMachine.Register(new MonsterDeadState(Context, StateMachine));
            StateMachine.Register(new MonsterRetreatState(Context, StateMachine));

            receiver.OnDamaged += HandleDamaged;
            receiver.OnDeath += HandleDeath;

            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
        }

        void Start()
        {
            if (Context == null) return;

            var player = FindAnyObjectByType<PlayerController>();
            if (player != null)
            {
                Context.Target = player.transform;
                Context.TargetReceiver = player.GetComponent<DamageReceiver>();
            }

            StateMachine.Start(MonsterStateId.Idle);
            StateMachine.OnStateChanged += (from, to) =>
            {
                if (logEvents && to != MonsterStateId.Attack && to != MonsterStateId.Chase)
                    Debug.Log($"<color=#ff7043>[MonsterSM]</color> {from} → {to}");
            };
        }

        void OnDestroy()
        {
            var receiver = GetComponent<DamageReceiver>();
            if (receiver != null)
            {
                receiver.OnDamaged -= HandleDamaged;
                receiver.OnDeath -= HandleDeath;
            }
        }

        void Update()
        {
            if (Context == null) return;

            Context.Clock.Tick();
            float dt = AiEnabled ? Context.Clock.DeltaTime : 0f;

            TickTimers(dt);
            StateMachine.Tick(dt);
            Context.Motor.Step(dt);
            Context.Visual.Tick(dt);
        }

        void TickTimers(float dt)
        {
            if (dt <= 0f) return;

            // 冷卻
            if (Context.Cooldowns.Count > 0)
            {
                var keys = ListPool;
                keys.Clear();
                keys.AddRange(Context.Cooldowns.Keys);
                foreach (var k in keys) Context.Cooldowns[k] = Mathf.Max(0f, Context.Cooldowns[k] - dt);
            }

            // 憤怒倒數
            if (Context.Enraged)
            {
                Context.EnrageTimer -= dt;
                if (Context.EnrageTimer <= 0f)
                {
                    Context.Enraged = false;
                    Context.Visual.SetEyes(new Color(1f, 0.85f, 0.2f));
                    if (logEvents) Debug.Log($"<color=#ff7043>[Monster]</color> {data.displayName} 怒氣平息");
                }
            }
        }

        static readonly System.Collections.Generic.List<MonsterAttackSO> ListPool = new();

        // ───── 受傷 ─────

        void HandleDamaged(HitInfo hit)
        {
            var state = StateMachine.Current;
            if (state == null || StateMachine.CurrentId == MonsterStateId.Dead) return;

            if (_fightStartTime <= 0f) _fightStartTime = Time.time;

            // 被打 = 發現獵人
            if (!Context.Discovered)
            {
                Context.Discovered = true;
                if (StateMachine.CurrentId == MonsterStateId.Idle) Context.PendingRoar = true;
            }

            // 憤怒
            if (!Context.Enraged)
            {
                Context.DamageSinceEnrage += hit.Damage;
                if (Context.DamageSinceEnrage >= data.enrageDamage)
                {
                    Context.DamageSinceEnrage = 0f;
                    Context.Enraged = true;
                    Context.EnrageTimer = data.enrageDuration;
                    Context.PendingRoar = true;
                    Context.Visual.SetEyes(new Color(1f, 0.1f, 0.05f));
                    if (logEvents) Debug.Log($"<color=#ff1744>[Monster]</color> {data.displayName} 憤怒了！（{data.enrageDuration:F0} 秒）");
                }
            }

            // 部位
            var ev = Context.Parts.AddDamage(hit.PartId, hit.Damage);

            if ((ev & PartEvent.Break) != 0) BreakPart(hit.PartId);

            if ((ev & PartEvent.Topple) != 0 && state.CanBeInterrupted)
            {
                StateMachine.ChangeState(MonsterStateId.Down);
            }
            else if ((ev & PartEvent.Flinch) != 0 && state.CanBeInterrupted
                     && StateMachine.CurrentId != MonsterStateId.Down)
            {
                if (logEvents) Debug.Log($"<color=#ff7043>[Monster]</color> {hit.PartId} 硬直！");
                StateMachine.ChangeState(MonsterStateId.Flinch);
            }
        }

        void BreakPart(string partId)
        {
            if (!Context.Parts.TryGet(partId, out var part)) return;

            string name = string.IsNullOrEmpty(part.Data.breakName) ? partId : part.Data.breakName;
            Debug.Log($"<color=#ffd700>[Monster]</color> 部位破壞：{name}！");

            if (!string.IsNullOrEmpty(part.Data.breakHideObject))
            {
                var t = FindDeep(transform, part.Data.breakHideObject);
                if (t != null) t.gameObject.SetActive(false);
            }
            OnPartBroken?.Invoke(partId);
        }

        void HandleDeath()
        {
            float fight = _fightStartTime > 0f ? Time.time - _fightStartTime : 0f;
            Debug.Log($"<color=#ffd700>[Monster]</color> ★ {data.displayName} 討伐完成！ 用時 {(int)(fight / 60f):00}:{fight % 60f:00.0}" +
                      (data.respawnDelay > 0f ? $"（{data.respawnDelay:F0} 秒後重生）" : string.Empty));
            StateMachine.ChangeState(MonsterStateId.Dead);
            OnSlain?.Invoke();
        }

        /// <summary>
        /// 要求逃跑到 destination（換區域）。攻擊 / 硬直 / 倒地中會等它結束後才跑（Chase 會接手轉入 Retreat）。
        /// </summary>
        public void RequestRetreat(Vector3 destination)
        {
            if (Context == null || IsDead) return;
            Context.RetreatDestination = destination;
            Context.PendingRoar = false;
            var id = StateMachine.CurrentId;
            if (id == MonsterStateId.Chase || id == MonsterStateId.Idle) StateMachine.ChangeState(MonsterStateId.Retreat);
            if (logEvents) Debug.Log($"<color=#ff7043>[Monster]</color> {data.displayName} 準備逃跑 → {destination}");
            OnRetreat?.Invoke();
        }

        /// <summary>重生：回滿血、修復部位、回到出生點待機。</summary>
        public void Respawn()
        {
            Context.Receiver.ResetHealth();
            Context.Parts.Reset();
            Context.Cooldowns.Clear();
            Context.Enraged = false;
            Context.DamageSinceEnrage = 0f;
            Context.PendingRoar = false;
            Context.Discovered = false;
            Context.RetreatDestination = null;
            _fightStartTime = 0f;

            if (data.parts != null)
                foreach (var p in data.parts)
                {
                    if (string.IsNullOrEmpty(p.breakHideObject)) continue;
                    var t = FindDeep(transform, p.breakHideObject, includeInactive: true);
                    if (t != null) t.gameObject.SetActive(true);
                }

            Context.Motor.Teleport(_spawnPosition, _spawnRotation);
            Context.Visual.SetEyes(new Color(1f, 0.85f, 0.2f));
            StateMachine.ChangeState(MonsterStateId.Idle);
            Debug.Log($"<color=#ff7043>[Monster]</color> {data.displayName} 重生");
        }

        static Transform FindDeep(Transform root, string name, bool includeInactive = false)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(includeInactive))
                if (t.name == name) return t;
            return null;
        }
    }
}
