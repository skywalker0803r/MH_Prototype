using MH.CameraSystem;
using MH.Combat;
using MH.Enemy;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 除錯面板：左上角狀態資訊；畫面下方 HP / 耐力條；右上角木樁連段統計。
    /// F1 慢動作（timeScale 0.25）· F2 顯示/隱藏 · F3 木樁反擊開關。
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerDebugHUD : MonoBehaviour
    {
        [SerializeField] bool visible = true;
        [SerializeField] float slowMotionScale = 0.25f;

        public bool Visible { get => visible; set => visible = value; }

        PlayerController _player;
        ThirdPersonCameraRig _cameraRig;
        DummyController _dummy;
        GUIStyle _style;
        bool _slowMotion;

        HitInfo _lastHit;
        bool _hasLastHit;

        void Awake()
        {
            _player = GetComponent<PlayerController>();
        }

        void OnEnable() => CombatEvents.HitLanded += HandleHit;
        void OnDisable()
        {
            CombatEvents.HitLanded -= HandleHit;
            if (_slowMotion) Time.timeScale = 1f;
        }

        void Start()
        {
            _cameraRig = FindAnyObjectByType<ThirdPersonCameraRig>();
            _dummy = FindAnyObjectByType<DummyController>();
        }

        void HandleHit(HitInfo hit)
        {
            if (hit.Attacker != gameObject) return;
            _lastHit = hit;
            _hasLastHit = true;
        }

        void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.f1Key.wasPressedThisFrame)
            {
                _slowMotion = !_slowMotion;
                Time.timeScale = _slowMotion ? slowMotionScale : 1f;
                Debug.Log($"[Debug] 慢動作 {(_slowMotion ? "ON" : "OFF")}  timeScale={Time.timeScale}");
            }

            if (keyboard.f2Key.wasPressedThisFrame)
            {
                visible = !visible;
                foreach (var m in FindObjectsByType<MonsterDebugHUD>(FindObjectsSortMode.None)) m.Visible = visible;
            }

            if (keyboard.f3Key.wasPressedThisFrame)
                DummyAttacker.SetAllEnabled(!DummyAttacker.AnyEnabled);
        }

        void OnGUI()
        {
            if (!visible || _player == null || _player.StateMachine == null || !_player.StateMachine.IsRunning) return;

            _style ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 14,
                richText = true,
                padding = new RectOffset(10, 10, 8, 8),
            };

            var ctx = _player.Context;
            var sm = _player.StateMachine;
            var state = sm.Current;

            string lockName = _cameraRig != null && _cameraRig.CurrentLockTarget != null
                ? _cameraRig.CurrentLockTarget.name
                : "—";

            var stamina = ctx.Stamina;
            string weaponState = ctx.Weapon == null ? "<color=#ff8080>未設定</color>"
                : ctx.IsWeaponDrawn ? "<color=#ffb070>拔刀</color>" : "納刀";

            string flags = string.Empty;
            if (ctx.IsInvulnerable) flags += "  <color=#ffd27f>無敵</color>";
            if (state.IsHyperArmorActive) flags += "  <color=#ffd700>霸體</color>";
            if (ctx.Clock.IsFrozen) flags += "  <color=#80d0ff>頓幀</color>";
            if (ctx.Tracer != null && ctx.Tracer.IsTracing) flags += "  <color=#ff6060>判定中</color>";

            string text =
                $"<b>State</b>   {sm.CurrentId}   <color=#aaaaaa>{state.StateTime:F2}s</color>{flags}\n" +
                $"<b>Info</b>    {state.DebugInfo}\n" +
                $"<b>Weapon</b>  {weaponState}   <b>Chain</b> {(ctx.PendingChargeChain != null ? ctx.PendingChargeChain.actionId : "—")}\n" +
                $"<b>Stamina</b> {stamina.Current:F0}/{stamina.Max:F0}{(stamina.IsRegenerating ? "  <color=#8fd18f>↑</color>" : "")}" +
                (ctx.Receiver != null ? $"   <b>HP</b> {ctx.Receiver.Health:F0}/{ctx.Receiver.MaxHealth:F0}" : "") + "\n" +
                $"<b>Buffer</b>  {ctx.Buffer.Describe()}\n" +
                $"<b>Lock-On</b> {lockName}   <b>TimeScale</b> {Time.timeScale:F2}\n" +
                "<color=#999999>WASD/左搖桿 移動 · Shift/RT 衝刺 · Space/A 翻滾\n" +
                "左鍵/Y 攻擊(按住蓄力) · 右鍵/B 橫掃（蓄力中=鐵山靠）· E/X 拔/收刀 · R 道具（Z/C 切換）\n" +
                "Q/LB 鎖定・回正 · Esc 游標 · F1 慢動作 · F2 除錯面板" + (_dummy != null ? " · F3 木樁反擊" : string.Empty) + "</color>";

            GUI.Box(new Rect(10, 10, 520, 205), text, _style);

            DrawDummyPanel();

            float hp = ctx.Receiver != null ? ctx.Receiver.Normalized : 1f;
            DrawBar(Screen.height - 66f, hp, new Color(0.35f, 0.85f, 0.35f));
            DrawStaminaBar(stamina.Normalized, state.Id == PlayerStateId.Exhausted);
        }

        void DrawDummyPanel()
        {
            if (_dummy == null && !_hasLastHit) return;

            string text = string.Empty;
            if (_dummy != null)
            {
                var attacker = _dummy.GetComponent<DummyAttacker>();
                text += $"<b>{_dummy.name}</b>\n" +
                        $"連段 {_dummy.ComboHits} hit / {_dummy.ComboDamage:F0} dmg\n" +
                        (attacker != null ? $"反擊 {attacker.PhaseName}（下次 {attacker.NextReaction}）\n" : string.Empty);
            }

            if (_hasLastHit)
            {
                text += $"<b>Last</b> {_lastHit.ActionId} Lv{_lastHit.ChargeLevel}\n" +
                        $"{_lastHit.PartId}（肉質 {_lastHit.Hitzone:F0}） → <b>{_lastHit.Damage:F0}</b>" +
                        (_lastHit.IsCritical ? " 會心" : string.Empty);
            }

            GUI.Box(new Rect(Screen.width - 290f, 10f, 280f, 120f), text, _style);
        }

        static void DrawBar(float y, float normalized, Color fill)
        {
            const float width = 320f, height = 12f;
            float x = (Screen.width - width) * 0.5f;
            DrawRect(new Rect(x - 2f, y - 2f, width + 4f, height + 4f), new Color(0f, 0f, 0f, 0.6f));
            DrawRect(new Rect(x, y, width * Mathf.Clamp01(normalized), height), fill);
        }

        static void DrawStaminaBar(float normalized, bool exhausted)
        {
            Color fill = exhausted ? new Color(0.9f, 0.3f, 0.2f)
                       : normalized < 0.25f ? new Color(1f, 0.6f, 0.2f)
                       : new Color(1f, 0.85f, 0.25f);
            DrawBar(Screen.height - 48f, normalized, fill);
        }

        static void DrawRect(Rect rect, Color color)
        {
            var prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prev;
        }
    }
}
