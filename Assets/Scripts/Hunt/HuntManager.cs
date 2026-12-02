using System;
using System.Collections;
using MH.Combat;
using MH.Data;
using MH.Monster;
using MH.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MH.Hunt
{
    public enum HuntPhase
    {
        Intro,      // 開場標題
        Hunting,    // 狩獵中
        Fainted,    // 力盡 → 運送回營地
        Cleared,    // 任務完成
        Failed,     // 任務失敗
    }

    /// <summary>
    /// 一場狩獵的流程：開場 → 狩獵（計時）→ 討伐成功 / 時間到 / 力盡達上限 → 結算 → 按鍵重新開始。
    /// - 獵人力盡：鎖輸入 → 轉暗 → 運送回營地（回滿血與耐力）→ 轉亮。
    /// - 怪物血量低於門檻：逃跑到另一個區域（MonsterController.RequestRetreat）。
    /// 只負責規則與流程；畫面由 HuntHUD 讀取這裡的狀態顯示。
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class HuntManager : MonoBehaviour
    {
        [SerializeField] HuntQuestSO quest;
        [SerializeField] PlayerController player;
        [Tooltip("討伐目標（留空 = 場景中第一隻怪物）")]
        [SerializeField] MonsterController target;
        [Tooltip("營地：力盡後在這裡重生（留空 = 獵人開場位置）")]
        [SerializeField] Transform camp;
        [Tooltip("怪物逃跑時可以去的區域")]
        [SerializeField] Transform[] retreatPoints = Array.Empty<Transform>();

        [Header("表現")]
        [SerializeField] float introDuration = 4.5f;
        [Tooltip("狩獵模式預設隱藏除錯面板（F2 仍可開啟）")]
        [SerializeField] bool hideDebugHuds = true;

        Vector3 _campPosition;
        Quaternion _campRotation;
        int _nextRetreat;
        int _lastRetreatIndex = -1;
        DamageReceiver _playerReceiver;
        DamageReceiver _targetReceiver;

        public HuntQuestSO Quest => quest;
        public PlayerController Player => player;
        public MonsterController Target => target;
        public HuntPhase Phase { get; private set; } = HuntPhase.Intro;
        public float PhaseTime { get; private set; }
        public float IntroDuration => introDuration;

        public float Elapsed { get; private set; }
        public float TimeLimit => quest != null ? quest.timeLimitMinutes * 60f : 3000f;
        public float TimeRemaining => Mathf.Max(0f, TimeLimit - Elapsed);
        public int Faints { get; private set; }
        public int MaxFaints => quest != null ? quest.maxFaints : 3;
        public float ClearTime { get; private set; }
        public string FailReason { get; private set; } = string.Empty;
        public bool CanRestart => (Phase == HuntPhase.Cleared || Phase == HuntPhase.Failed)
                                  && PhaseTime >= (quest != null ? quest.resultInputDelay : 2f);
        public string TargetName => target != null && target.Data != null ? target.Data.displayName : "魔物";

        /// <summary>0 = 正常，1 = 全黑（運送回營地）。</summary>
        public float Fade { get; private set; }

        public event Action<HuntPhase> OnPhaseChanged;
        /// <summary>畫面上方的提示訊息（部位破壞、逃跑…）。</summary>
        public event Action<string> OnNotice;

        void Awake()
        {
            if (quest == null) quest = ScriptableObject.CreateInstance<HuntQuestSO>();
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (target == null) target = FindAnyObjectByType<MonsterController>();
        }

        void Start()
        {
            if (player == null)
            {
                Debug.LogError("[Hunt] 場景中找不到獵人（PlayerController），狩獵流程停用。", this);
                enabled = false;
                return;
            }

            player.AutoRevive = false;
            _playerReceiver = player.GetComponent<DamageReceiver>();
            if (_playerReceiver != null) _playerReceiver.OnDeath += HandlePlayerDeath;

            if (camp != null)
            {
                _campPosition = camp.position;
                _campRotation = camp.rotation;
            }
            else
            {
                _campPosition = player.transform.position;
                _campRotation = player.transform.rotation;
            }

            if (target != null)
            {
                target.AutoRespawn = false;
                target.OnSlain += HandleSlain;
                target.OnPartBroken += HandlePartBroken;
                _targetReceiver = target.GetComponent<DamageReceiver>();
                if (_targetReceiver != null) _targetReceiver.OnDamaged += HandleTargetDamaged;
            }
            else
            {
                Debug.LogWarning("[Hunt] 場景中沒有怪物，任務無法完成。", this);
            }

            if (hideDebugHuds)
            {
                foreach (var hud in FindObjectsByType<PlayerDebugHUD>(FindObjectsSortMode.None)) hud.Visible = false;
                foreach (var hud in FindObjectsByType<MonsterDebugHUD>(FindObjectsSortMode.None)) hud.Visible = false;
            }

            SetPhase(HuntPhase.Intro);
            Debug.Log($"<color=#ffd54f>[Hunt]</color> 任務開始：{quest.questName}（{quest.objective}，限時 {quest.timeLimitMinutes:F0} 分、力盡 {MaxFaints} 次失敗）");
        }

        void OnDestroy()
        {
            if (_playerReceiver != null) _playerReceiver.OnDeath -= HandlePlayerDeath;
            if (target != null)
            {
                target.OnSlain -= HandleSlain;
                target.OnPartBroken -= HandlePartBroken;
            }
            if (_targetReceiver != null) _targetReceiver.OnDamaged -= HandleTargetDamaged;
        }

        void Update()
        {
            PhaseTime += Time.deltaTime;

            switch (Phase)
            {
                case HuntPhase.Intro:
                    Elapsed += Time.deltaTime;
                    if (PhaseTime >= introDuration) SetPhase(HuntPhase.Hunting);
                    break;

                case HuntPhase.Hunting:
                case HuntPhase.Fainted:
                    Elapsed += Time.deltaTime;
                    if (TimeRemaining <= 0f) Fail("時間到");
                    break;

                case HuntPhase.Cleared:
                case HuntPhase.Failed:
                    if (CanRestart && RestartPressed()) Restart();
                    break;
            }
        }

        void SetPhase(HuntPhase phase)
        {
            Phase = phase;
            PhaseTime = 0f;
            OnPhaseChanged?.Invoke(phase);
        }

        // ───────── 獵人力盡 ─────────

        void HandlePlayerDeath()
        {
            if (Phase == HuntPhase.Cleared || Phase == HuntPhase.Failed || Phase == HuntPhase.Fainted) return;
            Faints++;
            Debug.Log($"<color=#ffd54f>[Hunt]</color> 獵人力盡（{Faints}/{MaxFaints}）");
            SetPhase(HuntPhase.Fainted);
            StartCoroutine(FaintRoutine());
        }

        IEnumerator FaintRoutine()
        {
            SetInputLocked(true);
            yield return new WaitForSeconds(quest.faintDelay);

            if (Faints >= MaxFaints)
            {
                Fail($"力盡 {MaxFaints} 次");
                yield break;
            }

            yield return FadeTo(1f, 0.6f);
            yield return new WaitForSeconds(quest.carryDuration);

            player.Respawn(_campPosition, _campRotation);
            yield return null;
            yield return FadeTo(0f, 0.6f);

            if (Phase == HuntPhase.Fainted)
            {
                SetInputLocked(false);
                SetPhase(HuntPhase.Hunting);
            }
        }

        IEnumerator FadeTo(float to, float duration)
        {
            float start = Fade;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                Fade = Mathf.Lerp(start, to, t / duration);
                yield return null;
            }
            Fade = to;
        }

        // ───────── 怪物 ─────────

        void HandleSlain()
        {
            if (Phase == HuntPhase.Cleared || Phase == HuntPhase.Failed) return;
            StopAllCoroutines();
            Fade = 0f;
            SetInputLocked(false);
            ClearTime = Elapsed;
            SetPhase(HuntPhase.Cleared);
            Debug.Log($"<color=#ffd54f>[Hunt]</color> ★ 任務完成！討伐時間 {FormatTime(ClearTime)}");
        }

        void HandlePartBroken(string partId)
        {
            if (target == null || target.Data == null || !target.Data.TryGetPart(partId, out var part)) return;
            string name = string.IsNullOrEmpty(part.breakName) ? partId : part.breakName;
            OnNotice?.Invoke($"部位破壞：{name}");
        }

        void HandleTargetDamaged(HitInfo hit)
        {
            if (Phase != HuntPhase.Hunting && Phase != HuntPhase.Fainted) return;
            if (target == null || target.IsDead || _targetReceiver == null || _targetReceiver.IsDead) return;

            var thresholds = quest.retreatAtHealth;
            if (thresholds == null || _nextRetreat >= thresholds.Length) return;

            bool trigger = false;
            while (_nextRetreat < thresholds.Length && _targetReceiver.Normalized <= thresholds[_nextRetreat])
            {
                _nextRetreat++;
                trigger = true;
            }
            if (!trigger) return;

            if (TryPickRetreatPoint(out var destination))
            {
                target.RequestRetreat(destination);
                OnNotice?.Invoke($"{TargetName} 逃跑了！");
            }
        }

        bool TryPickRetreatPoint(out Vector3 destination)
        {
            destination = default;
            int best = -1;
            float bestDist = -1f;
            Vector3 from = target.transform.position;

            for (int i = 0; i < retreatPoints.Length; i++)
            {
                if (retreatPoints[i] == null || i == _lastRetreatIndex) continue;
                float d = (retreatPoints[i].position - from).sqrMagnitude;
                if (d > bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }

            if (best < 0) return false;
            _lastRetreatIndex = best;
            destination = retreatPoints[best].position;
            return true;
        }

        // ───────── 結束 ─────────

        void Fail(string reason)
        {
            if (Phase == HuntPhase.Cleared || Phase == HuntPhase.Failed) return;
            StopAllCoroutines();
            FailReason = reason;
            SetInputLocked(true);
            Fade = 0f;
            SetPhase(HuntPhase.Failed);
            Debug.Log($"<color=#ffd54f>[Hunt]</color> 任務失敗（{reason}）");
        }

        void SetInputLocked(bool locked)
        {
            if (player != null && player.Context != null && player.Context.Input != null)
                player.Context.Input.InputLocked = locked;
        }

        static bool RestartPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                return true;
            var pad = Gamepad.current;
            return pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame);
        }

        public void Restart()
        {
            Time.timeScale = 1f;
            var scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
            else SceneManager.LoadScene(scene.name);
        }

        void OnDrawGizmos()
        {
            if (camp != null)
            {
                Gizmos.color = new Color(0.3f, 0.9f, 0.4f, 0.8f);
                Gizmos.DrawWireSphere(camp.position, 1.5f);
            }
            if (retreatPoints == null) return;
            Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.8f);
            foreach (var p in retreatPoints)
                if (p != null) Gizmos.DrawWireSphere(p.position, 4f);
        }

        public static string FormatTime(float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            int m = (int)(seconds / 60f);
            int s = (int)(seconds % 60f);
            return $"{m:00}:{s:00}";
        }
    }
}
