using System.Collections;
using MH.Combat;
using MH.Core;
using MH.Data;
using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 玩家組裝根（Composition Root）。
    /// 建立 PlayerContext、註冊所有狀態，並決定每幀的執行順序：
    ///   Clock.Tick → StateMachine.Tick → Motor.Step → Stamina.Tick
    /// 受擊流程：DamageReceiver.HitFilter（無敵幀 / 霸體減傷）→ OnDamaged → 狀態允許時 ForceHit。
    /// 自身不含任何遊戲規則。
    /// </summary>
    [DefaultExecutionOrder(0)]
    [RequireComponent(typeof(PlayerMotor), typeof(PlayerInputReader))]
    public class PlayerController : MonoBehaviour, IClockOwner
    {
        [Header("Config（留空則以預設值建立執行期實例）")]
        [SerializeField] PlayerLocomotionConfigSO locomotionConfig;
        [SerializeField] DodgeConfigSO dodgeConfig;
        [SerializeField] InputBufferConfigSO inputBufferConfig;
        [SerializeField] StaminaConfigSO staminaConfig;
        [SerializeField] HitReactionConfigSO hitReactionConfig;

        [Header("Weapon")]
        [Tooltip("武器資料（招式表）。由 MH ▸ Day 2 ▸ Setup Greatsword 建立。")]
        [SerializeField] WeaponDataSO weapon;
        [Tooltip("膠囊替身的武器姿勢控制（可留空）")]
        [SerializeField] WeaponPoseDriver weaponPose;
        [Tooltip("武器軌跡判定（可留空 = 攻擊不會命中）")]
        [SerializeField] WeaponTracer weaponTracer;

        [Header("Animation")]
        [Tooltip("角色動畫（由 MH ▸ Animation ▸ 4. Setup Character Model 指定）。留空 = 膠囊替身 + 程式化揮劍。")]
        [SerializeField] PlayerAnimator playerAnimator;
        [Tooltip("true：攻擊判定 / 拔收刀換手由 Animation Event 驅動。false（建議）：由 SO 時間軸驅動，動畫被拉伸配合。")]
        [SerializeField] bool useAnimationEvents;

        [Header("References")]
        [Tooltip("留空則使用 Camera.main")]
        [SerializeField] Transform cameraTransform;
        [Tooltip("視覺模型根（膠囊替身）。翻滾 / 喘氣 / 受擊時會旋轉它，而不是旋轉 CharacterController。")]
        [SerializeField] Transform visualRoot;
        [Tooltip("鏡頭跟隨點（約在角色胸口高度）")]
        [SerializeField] Transform cameraTarget;

        [Header("Prototype")]
        [Tooltip("力盡後幾秒回滿血（原型用）")]
        [SerializeField] float reviveDelay = 2.5f;

        [Header("Debug Log")]
        [SerializeField] bool logStateChanges = true;
        [SerializeField] bool logLocomotionModes = true;
        [SerializeField] bool logInputBuffer = true;
        [SerializeField] bool logHits = true;

        public PlayerContext Context { get; private set; }
        public PlayerStateMachine StateMachine { get; private set; }
        public Transform CameraTarget => cameraTarget != null ? cameraTarget : transform;
        public LocalClock Clock => Context?.Clock;
        public WeaponDataSO Weapon => weapon;
        public bool IsAnimated => playerAnimator != null && playerAnimator.isActiveAndEnabled && playerAnimator.IsReady;

        /// <summary>true：力盡後 reviveDelay 秒原地回滿血（原型）。狩獵模式由 HuntManager 設為 false，改為運送回營地。</summary>
        public bool AutoRevive { get; set; } = true;

        void Awake()
        {
            if (locomotionConfig == null) locomotionConfig = ScriptableObject.CreateInstance<PlayerLocomotionConfigSO>();
            if (dodgeConfig == null) dodgeConfig = ScriptableObject.CreateInstance<DodgeConfigSO>();
            if (inputBufferConfig == null) inputBufferConfig = ScriptableObject.CreateInstance<InputBufferConfigSO>();
            if (staminaConfig == null) staminaConfig = ScriptableObject.CreateInstance<StaminaConfigSO>();
            if (hitReactionConfig == null) hitReactionConfig = ScriptableObject.CreateInstance<HitReactionConfigSO>();

            var motor = GetComponent<PlayerMotor>();
            var input = GetComponent<PlayerInputReader>();
            var receiver = GetComponent<DamageReceiver>();
            var buffer = new InputBuffer(inputBufferConfig) { VerboseLog = logInputBuffer };

            motor.Init(locomotionConfig);
            input.Buffer = buffer;

            bool animated = IsAnimated;
            if (weaponPose != null) weaponPose.PlaceholderEnabled = !animated;

            Context = new PlayerContext
            {
                Controller = this,
                Root = transform,
                Anim = animated ? playerAnimator : null,
                Visual = animated ? null : visualRoot,
                VisualRestPosition = visualRoot != null ? visualRoot.localPosition : Vector3.zero,
                Motor = motor,
                Input = input,
                Buffer = buffer,
                Clock = new LocalClock(),
                Stamina = new StaminaSystem(staminaConfig),
                Receiver = receiver,
                Inventory = GetComponent<PlayerInventory>(),
                Locomotion = locomotionConfig,
                Dodge = dodgeConfig,
                StaminaConfig = staminaConfig,
                HitReactions = hitReactionConfig,
                Weapon = weapon,
                WeaponPose = weaponPose,
                Tracer = weaponTracer,
                CameraTransform = cameraTransform,
                UseAnimationEvents = useAnimationEvents,
                LogLocomotionModes = logLocomotionModes,
            };

            StateMachine = new PlayerStateMachine();
            StateMachine.Register(new SheathedLocomotionState(Context, StateMachine));
            StateMachine.Register(new DrawnLocomotionState(Context, StateMachine));
            StateMachine.Register(new UnsheatheState(Context, StateMachine));
            StateMachine.Register(new SheatheState(Context, StateMachine));
            StateMachine.Register(new DodgeRollState(Context, StateMachine));
            StateMachine.Register(new ChargeSlashState(Context, StateMachine));
            StateMachine.Register(new WideSlashState(Context, StateMachine));
            StateMachine.Register(new HitStaggerState(Context, StateMachine));
            StateMachine.Register(new ExhaustedState(Context, StateMachine));
            StateMachine.Register(new UseItemState(Context, StateMachine));

            if (receiver != null)
            {
                receiver.HitFilter = FilterIncomingHit;
                receiver.OnDamaged += HandleDamaged;
                receiver.OnDeath += HandleDeath;
            }

            if (weaponTracer != null) weaponTracer.OnHit += HandleHitLanded;
            if (animated) playerAnimator.Bind(Context.Clock);
        }

        void Start()
        {
            ResolveCamera();

            if (weapon == null)
                Debug.LogWarning("[Player] 未指定 WeaponDataSO，攻擊與拔刀將無作用。請執行選單 MH ▸ Rebuild Full Test Scene。", this);
            else if (weaponTracer == null)
                Debug.LogWarning("[Player] 未指定 WeaponTracer，攻擊不會命中。請執行選單 MH ▸ Day 3 ▸ Setup Combat。", this);

            Debug.Log(IsAnimated
                ? "<color=#b0e0ff>[Player]</color> 角色動畫模式（Animator）"
                : "<color=#b0e0ff>[Player]</color> 膠囊替身模式（程式化揮劍）", this);

            StateMachine.Start(PlayerStateId.SheathedLocomotion);
            StateMachine.OnStateChanged += HandleStateChanged;

            if (logStateChanges)
                Debug.Log($"<color=#7fd3ff>[PlayerSM]</color> Start → {StateMachine.CurrentId}", this);
        }

        void Update()
        {
            ResolveCamera();

            Context.Clock.Tick();
            float dt = Context.Clock.DeltaTime;

            StateMachine.Tick(dt);
            Context.Motor.Step(dt);

            var state = StateMachine.Current;
            Context.Stamina.Tick(dt, state.BlocksStaminaRegen, state.StaminaRegenMultiplier);
        }

        /// <summary>由 AnimationEventRelay 呼叫。</summary>
        public void OnAnimEvent(AnimEventType e)
        {
            if (StateMachine == null || !StateMachine.IsRunning) return;
            StateMachine.Current.OnAnimEvent(e);
        }

        // ───── 受擊 ─────

        bool FilterIncomingHit(ref HitInfo hit)
        {
            if (Context.IsInvulnerable)
            {
                Debug.Log($"<color=#ffd27f>[Evade]</color> 無敵幀迴避！（{hit.ActionId}，{StateMachine.CurrentId}）");
                return false;
            }

            // 0 傷害（咆哮）保持 0，只造成反應
            if (hit.Damage > 0f)
                hit.Damage = Mathf.Max(1f, Mathf.Round(hit.Damage * StateMachine.Current.DamageTakenMultiplier));
            return true;
        }

        void HandleDamaged(HitInfo hit)
        {
            var state = StateMachine.Current;
            if (logHits)
                Debug.Log($"<color=#ff6b6b>[Player]</color> 受到 {hit.Damage:F0} 傷害（{hit.ActionId}）  HP {Context.Receiver.Health:F0}/{Context.Receiver.MaxHealth:F0}");

            if (hit.Reaction == HitReactionType.None) return;

            if (!state.CanBeInterrupted(hit))
            {
                Debug.Log($"<color=#ffd700>[HyperArmor]</color> 霸體承受 {hit.Reaction}，不硬直（傷害 ×{state.DamageTakenMultiplier:F2}）");
                return;
            }

            StateMachine.ForceHit(hit);
        }

        void HandleDeath()
        {
            if (!AutoRevive)
            {
                Debug.Log("<color=#ff6b6b>[Player]</color> 力盡！");
                return;
            }
            Debug.Log($"<color=#ff6b6b>[Player]</color> 力盡！（原型：{reviveDelay:F1} 秒後回滿血）");
            StartCoroutine(ReviveAfterDelay());
        }

        IEnumerator ReviveAfterDelay()
        {
            yield return new WaitForSeconds(reviveDelay);
            Context.Receiver.ResetHealth();
            Debug.Log("<color=#8fd18f>[Player]</color> 復活，HP 回滿");
        }

        void HandleHitLanded(HitInfo hit)
        {
            if (!logHits) return;
            string target = hit.Hurtbox != null ? hit.Hurtbox.Owner.Root.name : "?";
            string crit = hit.IsCritical ? " <color=#ffeb3b>會心!</color>" : string.Empty;
            string weak = hit.IsWeakPoint ? " <color=#ff9800>弱點</color>" : string.Empty;
            Debug.Log($"<color=#ff9f80>[Hit]</color> {hit.ActionId} Lv{hit.ChargeLevel} → {target}/{hit.PartId}  " +
                      $"肉質 {hit.Hitzone:F0}  傷害 <b>{hit.Damage:F0}</b>{crit}{weak}  頓幀 {hit.Hitstop:F2}s");
        }

        // ───── 狩獵流程 ─────

        /// <summary>在指定位置重生（運送回營地）：回滿血與耐力、收刀、回到納刀移動狀態。</summary>
        public void Respawn(Vector3 position, Quaternion rotation)
        {
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            if (cc != null) cc.enabled = true;

            Context.Motor.Halt();
            Context.Receiver?.ResetHealth();
            Context.Stamina.Refill();
            Context.IsInvulnerable = false;
            Context.IsWeaponDrawn = false;
            Context.PendingChargeChain = null;
            Context.PendingItemUseTime = -99f;
            Context.Tracer?.EndTrace();
            if (Context.WeaponPose != null)
            {
                Context.WeaponPose.ClearTint();
                Context.WeaponPose.SetImmediateEuler(Context.WeaponPose.SheathedEuler);
            }
            if (Context.Visual != null)
            {
                Context.Visual.localPosition = Context.VisualRestPosition;
                Context.Visual.localRotation = Quaternion.identity;
            }

            if (StateMachine != null && StateMachine.IsRunning)
                StateMachine.ChangeState(PlayerStateId.SheathedLocomotion);
            Debug.Log("<color=#8fd18f>[Player]</color> 已運送回營地，HP / 耐力回滿");
        }

        // ───── 其他 ─────

        void ResolveCamera()
        {
            if (Context.CameraTransform != null) return;
            var main = Camera.main;
            if (main != null) Context.CameraTransform = main.transform;
        }

        void HandleStateChanged(PlayerStateId from, PlayerStateId to)
        {
            if (!logStateChanges) return;
            Debug.Log($"<color=#7fd3ff>[PlayerSM]</color> {from} → {to}   (t={Time.time:F2}s, frame {Time.frameCount})", this);
        }

        void OnDestroy()
        {
            if (StateMachine != null) StateMachine.OnStateChanged -= HandleStateChanged;
            if (weaponTracer != null) weaponTracer.OnHit -= HandleHitLanded;
            if (Context?.Receiver != null)
            {
                Context.Receiver.OnDamaged -= HandleDamaged;
                Context.Receiver.OnDeath -= HandleDeath;
            }
        }

        void OnValidate()
        {
            if (Context == null) return;
            Context.LogLocomotionModes = logLocomotionModes;
            Context.UseAnimationEvents = useAnimationEvents;
            if (Context.Buffer != null) Context.Buffer.VerboseLog = logInputBuffer;
        }
    }
}
