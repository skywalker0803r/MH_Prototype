using System.Collections.Generic;
using MH.Combat;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 浮動傷害數字（OnGUI，不依賴 TextMeshPro）。掛在 Main Camera 上。
    /// 白：一般　橘：弱點（肉質 ≥ 弱點門檻）　黃：會心　紅：玩家受傷　「迴避!」：無敵幀閃過。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class DamageNumberDisplay : MonoBehaviour
    {
        struct Entry
        {
            public Vector3 WorldPos;
            public string Text;
            public Color Color;
            public float Time;
            public int FontSize;
        }

        [SerializeField] float lifetime = 0.9f;
        [SerializeField] float riseHeight = 1.2f;
        [SerializeField] int baseFontSize = 22;
        [SerializeField] float weakHitzoneThreshold = 60f;

        readonly List<Entry> _entries = new();
        Camera _camera;
        GUIStyle _style;
        GameObject _player;

        void Awake()
        {
            _camera = GetComponent<Camera>();
        }

        void OnEnable()
        {
            CombatEvents.HitLanded += HandleHit;
            CombatEvents.HitEvaded += HandleEvaded;
        }

        void OnDisable()
        {
            CombatEvents.HitLanded -= HandleHit;
            CombatEvents.HitEvaded -= HandleEvaded;
        }

        void Start()
        {
            var pc = FindAnyObjectByType<PlayerController>();
            if (pc != null) _player = pc.gameObject;
        }

        bool IsPlayer(in HitInfo hit)
            => _player != null && hit.Hurtbox != null && hit.Hurtbox.Owner != null && hit.Hurtbox.Owner.Root == _player;

        void HandleHit(HitInfo hit)
        {
            if (hit.Damage <= 0f) return;   // 咆哮等無傷害效果
            Color color;
            int size = baseFontSize + Mathf.Clamp(Mathf.RoundToInt(hit.Damage / 40f), 0, 14);

            if (IsPlayer(hit)) color = new Color(1f, 0.3f, 0.3f);
            else if (hit.IsCritical) color = new Color(1f, 0.92f, 0.25f);
            else if (hit.IsWeakPoint || hit.Hitzone >= weakHitzoneThreshold) color = new Color(1f, 0.6f, 0.15f);
            else color = Color.white;

            Add(hit.Point, hit.Damage.ToString("F0") + (hit.IsCritical ? "!" : string.Empty), color, size);
        }

        void HandleEvaded(HitInfo hit)
        {
            if (!IsPlayer(hit)) return;
            if (hit.Hurtbox.Owner is DamageReceiver receiver && receiver.IsDead) return;
            Add(hit.Point + Vector3.up * 0.5f, "迴避!", new Color(1f, 0.85f, 0.5f), baseFontSize);
        }

        void Add(Vector3 position, string text, Color color, int size)
        {
            // 小幅隨機偏移，避免多段數字重疊
            position += new Vector3(Random.Range(-0.15f, 0.15f), Random.Range(0f, 0.2f), Random.Range(-0.15f, 0.15f));
            _entries.Add(new Entry { WorldPos = position, Text = text, Color = color, Time = Time.time, FontSize = size });
        }

        void OnGUI()
        {
            if (_entries.Count == 0) return;

            _style ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
            };

            float now = Time.time;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                float age = now - e.Time;
                if (age > lifetime)
                {
                    _entries.RemoveAt(i);
                    continue;
                }

                float t = age / lifetime;
                Vector3 world = e.WorldPos + Vector3.up * (riseHeight * (1f - (1f - t) * (1f - t)));
                Vector3 screen = _camera.WorldToScreenPoint(world);
                if (screen.z <= 0f) continue;

                // 出現時放大彈一下
                float pop = age < 0.08f ? Mathf.Lerp(1.6f, 1f, age / 0.08f) : 1f;
                _style.fontSize = Mathf.RoundToInt(e.FontSize * pop);

                var rect = new Rect(screen.x - 100f, Screen.height - screen.y - 20f, 200f, 40f);
                float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;

                _style.normal.textColor = new Color(0f, 0f, 0f, alpha * 0.8f);
                GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), e.Text, _style);

                var c = e.Color;
                c.a = alpha;
                _style.normal.textColor = c;
                GUI.Label(rect, e.Text, _style);
            }
        }
    }
}
