using MH.Combat;
using MH.Monster;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 怪物除錯面板（右側）：狀態、目前招式、HP、憤怒、部位累積傷害 / 破壞。
    /// F4 重生怪物 · F5 暫停 / 恢復怪物 AI。
    /// </summary>
    [RequireComponent(typeof(MonsterController))]
    public class MonsterDebugHUD : MonoBehaviour
    {
        [SerializeField] bool visible = true;
        [SerializeField] float top = 140f;

        public bool Visible { get => visible; set => visible = value; }

        MonsterController _monster;
        DamageReceiver _receiver;
        GUIStyle _style;

        void Awake()
        {
            _monster = GetComponent<MonsterController>();
            _receiver = GetComponent<DamageReceiver>();
        }

        void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null || _monster == null || _monster.Context == null) return;

            if (keyboard.f4Key.wasPressedThisFrame) _monster.Respawn();
            if (keyboard.f5Key.wasPressedThisFrame)
            {
                _monster.AiEnabled = !_monster.AiEnabled;
                Debug.Log($"[Debug] 怪物 AI {(_monster.AiEnabled ? "恢復" : "暫停")}");
            }
        }

        void OnGUI()
        {
            if (!visible || _monster == null || _monster.Context == null || _monster.StateMachine == null || !_monster.StateMachine.IsRunning) return;

            _style ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 13,
                richText = true,
                padding = new RectOffset(10, 10, 8, 8),
            };

            var ctx = _monster.Context;
            var sm = _monster.StateMachine;
            string attack = ctx.CurrentAttack != null ? ctx.CurrentAttack.attackId : "—";
            string rage = ctx.Enraged
                ? $"<color=#ff5252>憤怒 {ctx.EnrageTimer:F0}s</color>"
                : $"怒氣 {ctx.DamageSinceEnrage:F0}/{ctx.Data.enrageDamage:F0}";

            string text =
                $"<b>{ctx.Data.displayName}</b>{(_monster.AiEnabled ? string.Empty : "  <color=#aaaaaa>(AI 暫停)</color>")}\n" +
                $"<b>State</b> {sm.CurrentId}  <color=#aaaaaa>{sm.Current.DebugInfo}</color>\n" +
                $"<b>Attack</b> {attack}   {rage}\n" +
                $"<b>HP</b> {_receiver.Health:F0}/{_receiver.MaxHealth:F0}\n";

            foreach (var p in ctx.Parts.Parts)
            {
                string broken = p.Broken ? $" <color=#ffd700>破壞</color>" : string.Empty;
                text += $"  {p.Data.partId,-9} {p.TotalDamage,5:F0}  硬直 {p.FlinchAccumulated:F0}/{p.FlinchThreshold:F0}{broken}\n";
            }
            text += "<color=#999999>F4 重生 · F5 暫停 AI</color>";

            float h = 110f + 18f * Mathf.Max(1, CountParts(ctx));
            var rect = new Rect(Screen.width - 330f, top, 320f, h);
            GUI.Box(rect, text, _style);

            // HP 條
            var bar = new Rect(rect.x + 10f, rect.yMax - 10f, rect.width - 20f, 5f);
            DrawRect(bar, new Color(0f, 0f, 0f, 0.6f));
            DrawRect(new Rect(bar.x, bar.y, bar.width * _receiver.Normalized, bar.height), new Color(0.9f, 0.25f, 0.2f));
        }

        static int CountParts(MonsterContext ctx)
        {
            int n = 0;
            foreach (var _ in ctx.Parts.Parts) n++;
            return n;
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
