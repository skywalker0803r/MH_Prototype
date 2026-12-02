using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MH.Input
{
    /// <summary>
    /// 包裝 New Input System：
    /// - 連續值（Move / Look / SprintHeld / AttackHeld）以屬性提供，每幀更新。
    /// - 離散指令（Attack / Special / Dodge / Sheathe）在按下瞬間推入 InputBuffer。
    ///
    /// Day 1：Action 直接以程式碼建立（免去 .inputactions 資產與 C# 產生步驟，開箱即用）。
    /// 之後若改用 MH_Controls.inputactions，只需替換 BuildActions()，對外 API 不變。
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerInputReader : MonoBehaviour
    {
        [Header("Look 靈敏度")]
        [Tooltip("滑鼠：每像素旋轉幾度")]
        [SerializeField] float mouseSensitivity = 0.12f;
        [Tooltip("右搖桿：滿推時每秒旋轉幾度")]
        [SerializeField] float stickSensitivity = 200f;

        [Header("游標")]
        [Tooltip("開始時鎖定並隱藏滑鼠游標（Esc 解除，左鍵點擊遊戲畫面重新鎖定）")]
        [SerializeField] bool lockCursorOnStart = true;

        InputActionMap _map;
        InputAction _move, _lookPointer, _lookStick, _sprint, _attack, _special, _dodge, _sheathe, _cameraFocus;
        InputAction _useItem, _itemPrev, _itemNext, _itemScroll;

        public Vector2 Move { get; private set; }

        /// <summary>本幀鏡頭旋轉量（度）：x = yaw, y = pitch（往上為正）。</summary>
        public Vector2 LookDelta { get; private set; }

        public bool SprintHeld { get; private set; }
        public bool AttackHeld { get; private set; }

        /// <summary>由 PlayerController 注入。</summary>
        public InputBuffer Buffer { get; set; }

        /// <summary>過場、選單時設為 true：不更新連續值、不推指令。</summary>
        public bool InputLocked { get; set; }

        /// <summary>鏡頭聚焦鍵（Q / LB）：有目標則切換鎖定，無目標則鏡頭回正。</summary>
        public event Action OnCameraFocus;

        /// <summary>切換道具：-1 = 上一個、+1 = 下一個（Z / C、滑鼠滾輪、十字鍵左右）。</summary>
        public event Action<int> OnItemCycle;

        public bool IsCursorLocked => Cursor.lockState == CursorLockMode.Locked;

        void Awake()
        {
            BuildActions();
        }

        void OnEnable()
        {
            _map?.Enable();
        }

        void Start()
        {
            if (lockCursorOnStart) SetCursorLocked(true);
            WarnUnsupportedGamepad();
        }

        /// <summary>
        /// DirectInput 模式的手把（例如羅技 F310 背面開關在 D）會被辨識成一般搖桿，不是 Gamepad，右搖桿與多數按鍵都讀不到。
        /// </summary>
        static void WarnUnsupportedGamepad()
        {
            if (Gamepad.current != null) return;
            foreach (var device in InputSystem.devices)
            {
                if (device is Joystick)
                {
                    Debug.LogWarning($"[Input] 偵測到 DirectInput 搖桿「{device.displayName}」，但沒有 XInput 手把。" +
                                     "請改用 XInput 模式（羅技 F310：把背面開關切到 X），否則右搖桿與部分按鍵無法使用。");
                    return;
                }
            }
        }

        void OnDisable()
        {
            _map?.Disable();
        }

        void OnDestroy()
        {
            _map?.Dispose();
        }

        void BuildActions()
        {
            _map = new InputActionMap("Player");

            _move = _map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            _move.AddBinding("<Gamepad>/leftStick");

            // 滑鼠 delta（每幀像素）與搖桿（每秒）單位不同，分成兩個 Action 各自換算
            _lookPointer = _map.AddAction("LookPointer", InputActionType.PassThrough, "<Pointer>/delta", expectedControlLayout: "Vector2");
            _lookStick = _map.AddAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick", expectedControlLayout: "Vector2");

            _sprint = _map.AddAction("Sprint", InputActionType.Button);
            _sprint.AddBinding("<Keyboard>/leftShift");
            _sprint.AddBinding("<Gamepad>/rightTrigger");

            _attack = _map.AddAction("Attack", InputActionType.Button);
            _attack.AddBinding("<Mouse>/leftButton");
            _attack.AddBinding("<Gamepad>/buttonNorth");      // Y / △

            _special = _map.AddAction("Special", InputActionType.Button);
            _special.AddBinding("<Mouse>/rightButton");
            _special.AddBinding("<Gamepad>/buttonEast");      // B / ○

            _dodge = _map.AddAction("Dodge", InputActionType.Button);
            _dodge.AddBinding("<Keyboard>/space");
            _dodge.AddBinding("<Gamepad>/buttonSouth");       // A / ×

            _sheathe = _map.AddAction("Sheathe", InputActionType.Button);
            _sheathe.AddBinding("<Keyboard>/e");
            _sheathe.AddBinding("<Gamepad>/buttonWest");      // X / □

            _cameraFocus = _map.AddAction("CameraFocus", InputActionType.Button);
            _cameraFocus.AddBinding("<Keyboard>/q");
            _cameraFocus.AddBinding("<Gamepad>/leftShoulder"); // LB / L1

            _useItem = _map.AddAction("UseItem", InputActionType.Button);
            _useItem.AddBinding("<Keyboard>/r");
            _useItem.AddBinding("<Gamepad>/dpad/up");

            _itemPrev = _map.AddAction("ItemPrev", InputActionType.Button);
            _itemPrev.AddBinding("<Keyboard>/z");
            _itemPrev.AddBinding("<Gamepad>/dpad/left");

            _itemNext = _map.AddAction("ItemNext", InputActionType.Button);
            _itemNext.AddBinding("<Keyboard>/c");
            _itemNext.AddBinding("<Gamepad>/dpad/right");

            _itemScroll = _map.AddAction("ItemScroll", InputActionType.PassThrough, "<Mouse>/scroll/y", expectedControlLayout: "Axis");

            _useItem.performed += _ => PushCommand(CommandType.UseItem);
            _itemPrev.performed += _ => CycleItem(-1);
            _itemNext.performed += _ => CycleItem(1);
            _itemScroll.performed += ctx =>
            {
                float v = ctx.ReadValue<float>();
                if (Mathf.Abs(v) > 0.01f) CycleItem(v > 0f ? -1 : 1);
            };

            _attack.performed += OnAttackPerformed;
            _special.performed += _ => PushCommand(CommandType.Special);
            _dodge.performed += _ => PushCommand(CommandType.Dodge);
            _sheathe.performed += _ => PushCommand(CommandType.Sheathe);
            _cameraFocus.performed += _ => { if (!InputLocked) OnCameraFocus?.Invoke(); };
        }

        void OnAttackPerformed(InputAction.CallbackContext ctx)
        {
            // 游標未鎖定時，滑鼠左鍵只用來「點回遊戲」，不當作攻擊
            if (!IsCursorLocked && ctx.control.device is Mouse) return;
            PushCommand(CommandType.Attack);
        }

        void CycleItem(int direction)
        {
            if (InputLocked) return;
            OnItemCycle?.Invoke(direction);
        }

        void PushCommand(CommandType type)
        {
            if (InputLocked || Buffer == null) return;
            Buffer.Push(type, Move);
        }

        void Update()
        {
            HandleCursor();

            if (InputLocked)
            {
                Move = Vector2.zero;
                LookDelta = Vector2.zero;
                SprintHeld = false;
                AttackHeld = false;
                return;
            }

            Move = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            SprintHeld = _sprint.IsPressed();
            AttackHeld = _attack.IsPressed();

            Vector2 look = _lookStick.ReadValue<Vector2>() * (stickSensitivity * Time.unscaledDeltaTime);
            if (IsCursorLocked)
                look += _lookPointer.ReadValue<Vector2>() * mouseSensitivity;
            LookDelta = look;
        }

        void HandleCursor()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            if (IsCursorLocked && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                SetCursorLocked(false);
            else if (!IsCursorLocked && lockCursorOnStart && mouse != null && mouse.leftButton.wasPressedThisFrame)
                SetCursorLocked(true);
        }

        public static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
