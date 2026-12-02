using System.Collections.Generic;
using MH.Player;
using UnityEngine;

namespace MH.Hunt
{
    /// <summary>
    /// 狩獵 HUD（執行時以程式建立 uGUI，不需要 Prefab）：
    /// - 左上：體力條（受傷時紅色殘影慢慢退）、耐力條（力竭時變橘閃爍）
    /// - 右上：剩餘時間、任務目標、力盡次數
    /// - 下方中央：大劍蓄力段數（只在蓄力時出現，升段時閃光）
    /// - 中央：開場 / 力盡 / 任務完成 / 任務失敗 標題
    /// - 上方中央：提示訊息（部位破壞、怪物逃跑）
    /// - 全螢幕黑幕（運送回營地）
    /// 文字使用 Windows 內建中文字型（微軟正黑體），找不到時退回 Unity 內建字型。
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class HuntHUD : MonoBehaviour
    {
        [SerializeField] HuntManager manager;

        static readonly Color HpColor = new Color(0.36f, 0.86f, 0.38f);
        static readonly Color HpTrailColor = new Color(0.85f, 0.18f, 0.15f);
        static readonly Color StaminaColor = new Color(0.98f, 0.82f, 0.25f);
        static readonly Color StaminaExhaustedColor = new Color(1f, 0.45f, 0.15f);
        static readonly Color BarBackColor = new Color(0f, 0f, 0f, 0.55f);
        static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.05f, 0.55f);
        static readonly Color[] ChargeColors =
        {
            new Color(1.00f, 0.92f, 0.45f),
            new Color(1.00f, 0.58f, 0.18f),
            new Color(1.00f, 0.22f, 0.12f),
        };

        Font _font;
        RectTransform _root;

        RectTransform _hpFill, _hpTrail, _staminaFill;
        UnityEngine.UI.Image _staminaImage;
        float _trail = 1f, _trailHold;

        UnityEngine.UI.Text _clockText, _objectiveText, _faintText;

        CanvasGroup _chargeGroup;
        readonly List<UnityEngine.UI.Image> _chargeSegments = new();
        readonly List<RectTransform> _chargeSegmentRects = new();
        UnityEngine.UI.Text _chargeLabel;
        int _lastChargeLevel;
        float _chargeFlash;

        CanvasGroup _bannerGroup;
        UnityEngine.UI.Text _bannerTitle, _bannerSub, _bannerPrompt;

        UnityEngine.UI.Text _noticeText;
        CanvasGroup _noticeGroup;
        float _noticeTimer;

        UnityEngine.UI.Image _fade;

        PlayerInventory _inventory;
        UnityEngine.UI.Image _itemIcon, _itemUseFill;
        RectTransform _itemUseBar, _hpPending;
        UnityEngine.UI.Text _itemName, _itemCount, _itemPrevName, _itemNextName;
        float _itemPunch;

        void Awake()
        {
            if (manager == null) manager = FindAnyObjectByType<HuntManager>();
            _font = LoadFont();
            Build();
        }

        void OnEnable()
        {
            if (manager != null) manager.OnNotice += ShowNotice;
        }

        void Start()
        {
            if (manager != null && manager.Player != null && manager.Player.TryGetComponent(out _inventory))
            {
                _inventory.OnUseFailed += ShowNotice;
                _inventory.OnChanged += PunchItem;
            }
        }

        void OnDisable()
        {
            if (manager != null) manager.OnNotice -= ShowNotice;
        }

        void OnDestroy()
        {
            if (_inventory != null)
            {
                _inventory.OnUseFailed -= ShowNotice;
                _inventory.OnChanged -= PunchItem;
            }
        }

        void PunchItem() => _itemPunch = 1f;

        static Font LoadFont()
        {
            string[] names = { "Microsoft JhengHei UI", "Microsoft JhengHei", "Microsoft YaHei UI", "Microsoft YaHei", "PingFang TC", "Noto Sans CJK TC", "Arial" };
            Font font = null;
            try { font = Font.CreateDynamicFontFromOSFont(names, 32); }
            catch { /* 部分平台不支援系統字型 */ }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }

        // ───────── 建立畫面 ─────────

        void Build()
        {
            var canvasGo = new GameObject("HuntHUD_Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)canvasGo.transform;

            BuildVitals();
            BuildItemSlot();
            BuildQuestPanel();
            BuildChargeMeter();
            BuildNotice();
            BuildBanner();

            // 黑幕放最後（蓋在所有東西上面）
            var fadeRt = MakeRect("Fade", _root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _fade = Img(fadeRt, Color.black);
            _fade.color = new Color(0f, 0f, 0f, 0f);
        }

        void BuildVitals()
        {
            var panel = MakeRect("Vitals", _root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -36f), new Vector2(540f, 64f));

            // 體力
            var hpBack = MakeRect("HealthBar", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(520f, 24f));
            Img(hpBack, BarBackColor);
            _hpTrail = Fill("Trail", hpBack, HpTrailColor);
            _hpPending = Fill("PendingHeal", hpBack, new Color(0.6f, 1f, 0.6f, 0.45f));
            _hpFill = Fill("Fill", hpBack, HpColor);

            // 耐力
            var stBack = MakeRect("StaminaBar", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -32f), new Vector2(520f, 14f));
            Img(stBack, BarBackColor);
            _staminaFill = Fill("Fill", stBack, StaminaColor);
            _staminaImage = _staminaFill.GetComponent<UnityEngine.UI.Image>();
        }

        void BuildItemSlot()
        {
            var panel = MakeRect("ItemSlot", _root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(360f, 132f));
            Img(panel, PanelColor);

            var icon = MakeRect("Icon", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -16f), new Vector2(64f, 64f));
            _itemIcon = Img(icon, Color.white);

            _itemName = Label("Name", panel, 28, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -14f), 36f);
            _itemName.rectTransform.offsetMin = new Vector2(96f, _itemName.rectTransform.offsetMin.y);
            _itemCount = Label("Count", panel, 30, TextAnchor.MiddleRight, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -14f), 36f);
            _itemPrevName = Label("Prev", panel, 18, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -52f), 26f);
            _itemPrevName.rectTransform.offsetMin = new Vector2(96f, _itemPrevName.rectTransform.offsetMin.y);
            _itemPrevName.color = new Color(0.75f, 0.75f, 0.75f);
            _itemNextName = Label("Next", panel, 18, TextAnchor.MiddleRight, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -52f), 26f);
            _itemNextName.color = new Color(0.75f, 0.75f, 0.75f);

            var hint = Label("Hint", panel, 18, TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 22f), 26f);
            hint.text = "R / 十字↑ 使用　　Z・C / 滾輪 / 十字←→ 切換";
            hint.color = new Color(0.8f, 0.8f, 0.7f);

            _itemUseBar = MakeRect("UseBar", panel, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(-32f, 6f));
            Img(_itemUseBar, BarBackColor);
            _itemUseFill = Fill("Fill", _itemUseBar, new Color(0.5f, 1f, 0.55f)).GetComponent<UnityEngine.UI.Image>();
        }

        void BuildQuestPanel()
        {
            var panel = MakeRect("Quest", _root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -32f), new Vector2(360f, 118f));
            Img(panel, PanelColor);

            _clockText = Label("Clock", panel, 40, TextAnchor.MiddleRight, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -8f), 52f);
            _objectiveText = Label("Objective", panel, 22, TextAnchor.MiddleRight, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -60f), 26f);
            _faintText = Label("Faints", panel, 22, TextAnchor.MiddleRight, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -86f), 26f);
            _objectiveText.color = new Color(0.9f, 0.88f, 0.75f);
        }

        void BuildChargeMeter()
        {
            var panel = MakeRect("ChargeMeter", _root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 190f), new Vector2(320f, 64f));
            _chargeGroup = panel.gameObject.AddComponent<CanvasGroup>();
            _chargeGroup.alpha = 0f;

            _chargeLabel = Label("Label", panel, 24, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, 30f);

            const float segW = 96f, segH = 16f, gap = 10f;
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * (segW + gap);
                var seg = MakeRect($"Segment{i + 1}", panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(x, 6f), new Vector2(segW, segH));
                Img(seg, BarBackColor);
                var fill = MakeRect("Fill", seg, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                _chargeSegments.Add(Img(fill, ChargeColors[i]));
                _chargeSegmentRects.Add(seg);
            }
        }

        void BuildNotice()
        {
            var rt = MakeRect("Notice", _root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(900f, 50f));
            _noticeGroup = rt.gameObject.AddComponent<CanvasGroup>();
            _noticeGroup.alpha = 0f;
            _noticeText = Label("Text", rt, 32, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, 0f);
            _noticeText.color = new Color(1f, 0.86f, 0.4f);
        }

        void BuildBanner()
        {
            var rt = MakeRect("Banner", _root, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(0f, 230f));
            Img(rt, new Color(0f, 0f, 0f, 0.45f));
            _bannerGroup = rt.gameObject.AddComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;

            _bannerTitle = Label("Title", rt, 72, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -20f), 96f);
            _bannerSub = Label("Subtitle", rt, 32, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -120f), 44f);
            _bannerPrompt = Label("Prompt", rt, 24, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -172f), 34f);
            _bannerPrompt.color = new Color(0.85f, 0.85f, 0.85f);
        }

        // ───────── 每幀更新 ─────────

        void Update()
        {
            if (manager == null) return;
            float dt = Time.unscaledDeltaTime;

            UpdateVitals(dt);
            UpdateItems(dt);
            UpdateQuest();
            UpdateCharge(dt);
            UpdateBanner();
            UpdateNotice(dt);
            _fade.color = new Color(0f, 0f, 0f, manager.Fade);
        }

        void UpdateVitals(float dt)
        {
            var player = manager.Player;
            if (player == null || player.Context == null) return;
            var ctx = player.Context;

            float hp = ctx.Receiver != null ? ctx.Receiver.Normalized : 1f;
            SetFill(_hpFill, hp);

            // 紅色殘影：受傷後停 0.6 秒再慢慢退
            if (hp >= _trail) { _trail = hp; _trailHold = 0f; }
            else
            {
                _trailHold += dt;
                if (_trailHold > 0.6f) _trail = Mathf.MoveTowards(_trail, hp, dt * 0.5f);
            }
            SetFill(_hpTrail, _trail);

            // 回復中：淡綠色預覽即將回復的量
            float pending = _inventory != null && ctx.Receiver != null && ctx.Receiver.MaxHealth > 0f
                ? _inventory.PendingHeal / ctx.Receiver.MaxHealth : 0f;
            SetFill(_hpPending, Mathf.Clamp01(hp + pending));

            float st = ctx.Stamina != null ? ctx.Stamina.Normalized : 1f;
            SetFill(_staminaFill, st);
            bool exhausted = player.StateMachine != null && player.StateMachine.IsRunning
                             && player.StateMachine.CurrentId == PlayerStateId.Exhausted;
            _staminaImage.color = exhausted
                ? Color.Lerp(StaminaExhaustedColor, Color.white, Mathf.PingPong(Time.unscaledTime * 4f, 0.5f))
                : StaminaColor;
        }

        void UpdateItems(float dt)
        {
            if (_inventory == null || _inventory.Slots.Count == 0)
            {
                _itemIcon.transform.parent.gameObject.SetActive(false);
                return;
            }

            var slots = _inventory.Slots;
            int idx = _inventory.SelectedIndex;
            var slot = _inventory.Selected;
            var item = slot != null ? slot.item : null;

            _itemIcon.color = item != null ? (slot.count > 0 ? item.iconColor : item.iconColor * 0.35f) : Color.clear;
            _itemName.text = item != null ? item.displayName : "—";
            _itemCount.text = slot != null ? $"×{slot.count}" : string.Empty;
            _itemCount.color = slot != null && slot.count <= 0 ? new Color(1f, 0.4f, 0.35f) : Color.white;

            if (slots.Count > 1)
            {
                var prev = slots[(idx - 1 + slots.Count) % slots.Count];
                var next = slots[(idx + 1) % slots.Count];
                _itemPrevName.text = prev.item != null ? $"◀ {prev.item.displayName}" : string.Empty;
                _itemNextName.text = next.item != null ? $"{next.item.displayName} ▶" : string.Empty;
            }
            else
            {
                _itemPrevName.text = string.Empty;
                _itemNextName.text = string.Empty;
            }

            _itemPunch = Mathf.MoveTowards(_itemPunch, 0f, dt * 5f);
            _itemIcon.rectTransform.localScale = Vector3.one * (1f + _itemPunch * 0.2f);

            // 使用中的進度條
            var player = manager.Player;
            var use = player != null && player.StateMachine != null && player.StateMachine.IsRunning
                ? player.StateMachine.Current as UseItemState : null;
            _itemUseBar.gameObject.SetActive(use != null);
            if (use != null) SetFill(_itemUseFill.rectTransform, use.Progress);
        }

        void UpdateQuest()
        {
            float remain = manager.TimeRemaining;
            _clockText.text = HuntManager.FormatTime(remain);
            _clockText.color = remain < 300f ? new Color(1f, 0.4f, 0.3f) : Color.white;

            _objectiveText.text = manager.Quest != null ? manager.Quest.objective : string.Empty;

            int max = manager.MaxFaints, used = manager.Faints;
            var pips = new System.Text.StringBuilder("力盡  ");
            for (int i = 0; i < max; i++)
                pips.Append(i < used ? "<color=#ff5a4a>●</color> " : "<color=#888888>○</color> ");
            _faintText.text = pips.ToString();
        }

        void UpdateCharge(float dt)
        {
            var player = manager.Player;
            ChargeSlashState charge = null;
            if (player != null && player.StateMachine != null && player.StateMachine.IsRunning)
                charge = player.StateMachine.Current as ChargeSlashState;

            bool show = charge != null && charge.IsCharging && charge.MaxChargeLevel > 0;
            _chargeGroup.alpha = Mathf.MoveTowards(_chargeGroup.alpha, show ? 1f : 0f, dt * (show ? 10f : 4f));
            if (!show)
            {
                _lastChargeLevel = 0;
                return;
            }

            int level = charge.ChargeLevel;
            int max = Mathf.Min(charge.MaxChargeLevel, _chargeSegments.Count);
            if (level > _lastChargeLevel) _chargeFlash = 1f;
            _lastChargeLevel = level;
            _chargeFlash = Mathf.MoveTowards(_chargeFlash, 0f, dt * 4f);

            for (int i = 0; i < _chargeSegments.Count; i++)
            {
                bool used = i < max;
                _chargeSegmentRects[i].gameObject.SetActive(used);
                if (!used) continue;

                bool lit = i < level;
                var c = lit ? ChargeColors[i] : new Color(ChargeColors[i].r, ChargeColors[i].g, ChargeColors[i].b, 0.15f);
                if (lit && i == level - 1) c = Color.Lerp(c, Color.white, _chargeFlash);
                _chargeSegments[i].color = c;
                _chargeSegmentRects[i].localScale = Vector3.one * (lit && i == level - 1 ? 1f + _chargeFlash * 0.25f : 1f);
            }

            _chargeLabel.text = level <= 0 ? "蓄力中…" : level >= max ? $"蓄力 {level} 段 ─ 放開！" : $"蓄力 {level} 段";
            _chargeLabel.color = level > 0 ? ChargeColors[Mathf.Clamp(level - 1, 0, ChargeColors.Length - 1)] : Color.white;
        }

        void UpdateBanner()
        {
            float alpha = 0f;
            string title = string.Empty, sub = string.Empty, prompt = string.Empty;
            float t = manager.PhaseTime;

            switch (manager.Phase)
            {
                case HuntPhase.Intro:
                {
                    float d = manager.IntroDuration;
                    alpha = Mathf.Clamp01(t / 0.5f) * Mathf.Clamp01((d - t) / 0.8f);
                    title = manager.Quest != null ? manager.Quest.questName : "狩獵開始";
                    sub = manager.Quest != null
                        ? $"{manager.Quest.objective}　｜　限時 {manager.Quest.timeLimitMinutes:F0} 分　｜　力盡 {manager.MaxFaints} 次失敗"
                        : string.Empty;
                    break;
                }
                case HuntPhase.Fainted:
                    alpha = Mathf.Clamp01(t / 0.6f) * (1f - manager.Fade);
                    title = "力盡…";
                    sub = manager.Faints >= manager.MaxFaints
                        ? "已無法繼續狩獵"
                        : $"將被運送回營地（剩餘 {manager.MaxFaints - manager.Faints} 次）";
                    break;
                case HuntPhase.Cleared:
                    alpha = Mathf.Clamp01(t / 0.6f);
                    title = "任務完成！";
                    sub = $"{manager.TargetName} 討伐成功　｜　討伐時間 {HuntManager.FormatTime(manager.ClearTime)}　｜　力盡 {manager.Faints} 次";
                    prompt = manager.CanRestart ? "按 Enter / Space / A 鍵 再狩獵一次" : string.Empty;
                    break;
                case HuntPhase.Failed:
                    alpha = Mathf.Clamp01(t / 0.6f);
                    title = "任務失敗";
                    sub = manager.FailReason;
                    prompt = manager.CanRestart ? "按 Enter / Space / A 鍵 重新挑戰" : string.Empty;
                    break;
            }

            _bannerGroup.alpha = alpha;
            if (alpha <= 0f) return;
            _bannerTitle.text = title;
            _bannerTitle.color = manager.Phase == HuntPhase.Failed ? new Color(1f, 0.42f, 0.35f)
                : manager.Phase == HuntPhase.Cleared ? new Color(1f, 0.85f, 0.35f) : Color.white;
            _bannerSub.text = sub;
            _bannerPrompt.text = prompt;
            _bannerPrompt.color = new Color(0.85f, 0.85f, 0.85f, 0.55f + 0.45f * Mathf.PingPong(Time.unscaledTime, 1f));
        }

        void ShowNotice(string message)
        {
            _noticeText.text = message;
            _noticeTimer = 3.2f;
        }

        void UpdateNotice(float dt)
        {
            if (_noticeTimer > 0f) _noticeTimer -= dt;
            float target = _noticeTimer > 0f ? 1f : 0f;
            _noticeGroup.alpha = Mathf.MoveTowards(_noticeGroup.alpha, target, dt * 3f);
        }

        // ───────── 小工具 ─────────

        static void SetFill(RectTransform fill, float value)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }

        static RectTransform MakeRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
                                  Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
            return rt;
        }

        static UnityEngine.UI.Image Img(RectTransform rt, Color color)
        {
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>左側對齊、以 anchorMax.x 表示比例的填充條。</summary>
        static RectTransform Fill(string name, RectTransform parent, Color color)
        {
            var rt = MakeRect(name, parent, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            rt.offsetMin = new Vector2(2f, 2f);
            rt.offsetMax = new Vector2(-2f, -2f);
            Img(rt, color);
            return rt;
        }

        UnityEngine.UI.Text Label(string name, RectTransform parent, int fontSize, TextAnchor align,
                   Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, float height)
        {
            var pivot = new Vector2(0.5f, anchorMin.y >= 1f ? 1f : 0.5f);
            var rt = MakeRect(name, parent, anchorMin, anchorMax, pivot, anchoredPosition, new Vector2(0f, height));
            if (anchorMin == Vector2.zero && anchorMax == Vector2.one)
            {
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            var text = rt.gameObject.AddComponent<UnityEngine.UI.Text>();
            text.font = _font;
            text.fontSize = fontSize;
            text.alignment = align;
            text.color = Color.white;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var shadow = rt.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(2f, -2f);
            return text;
        }
    }
}
