using System;
using MH.Combat;
using MH.Input;
using UnityEngine;

namespace MH.Data
{
    /// <summary>
    /// 一招的全部數據。狀態類別只負責「怎麼執行」，數值全部在這裡。
    /// 時間軸（取消窗口、位移、揮劍）皆以 Release 段的正規化時間 0~1 表示；
    /// 接上 Animator 後，duration 即為出招動畫長度。
    /// </summary>
    [CreateAssetMenu(fileName = "NewAttackAction", menuName = "MH/Combat/Attack Action")]
    public class AttackActionSO : ScriptableObject
    {
        [Header("識別")]
        public string actionId = "NewAttack";

        [Header("動畫（之後接 Animator 用）")]
        [Tooltip("Animator 狀態名，以 CrossFade 播放（不使用 Trigger）")]
        public string animStateName;
        [Min(0f)] public float crossFadeDuration = 0.08f;
        [Min(0.01f)] public float animSpeed = 1f;

        [Header("時間軸")]
        [Tooltip("出招（Release）段長度（秒）。取消窗口、位移、揮劍皆以此為 0~1。")]
        [Min(0.05f)] public float duration = 1f;
        [Tooltip("蓄力招式：舉劍到可開始蓄力的時間（秒）")]
        [Min(0f)] public float windupDuration = 0.35f;
        [Tooltip("Release 段在此正規化時間之前可依搖桿轉向")]
        [Range(0f, 1f)] public float rotationLockNormalized = 0.1f;

        [Header("傷害")]
        [Tooltip("動作值（Motion Value）")]
        [Min(0f)] public float motionValue = 48f;
        public HitReactionType hitReaction = HitReactionType.Flinch;
        public DamageType damageType = DamageType.Sever;

        [Header("耐力")]
        [Min(0f)] public float staminaCost;

        [Header("蓄力")]
        public bool isChargeable;
        [Tooltip("Index 0 = 未蓄力。threshold 需遞增。")]
        public ChargeLevelData[] chargeLevels = Array.Empty<ChargeLevelData>();
        [Tooltip("到達最高段後還能維持多久不算過度蓄力（秒）")]
        [Min(0f)] public float overchargeGrace = 0.4f;
        [Tooltip("過度蓄力時退回的等級")]
        [Min(0)] public int overchargeFallbackLevel = 2;
        [Tooltip("過度蓄力時後搖額外增加的秒數（取消窗口一併延後）")]
        [Min(0f)] public float overchargeRecoveryPenalty = 0.3f;
        [Tooltip("安全上限：按住超過此時間強制出招")]
        [Min(0.1f)] public float maxHoldTime = 3f;
        public bool canDodgeWhileCharging = true;
        [Tooltip("蓄力中轉向速度（度/秒）")]
        [Min(0f)] public float chargeTurnSpeed = 90f;

        [Header("判定（無動畫時以時間軸觸發 HitboxOn/Off；接上 Animator 後改用 Animation Event）")]
        [Tooltip("每個窗口是一段獨立命中（開始時清空 HitList）。正規化時間，以 duration 為 1。")]
        public HitWindow[] hitWindows = Array.Empty<HitWindow>();

        [Header("霸體（Hyper Armor）")]
        [Tooltip("此區間內受擊不會硬直（仍會受傷）。start >= end 表示無霸體。")]
        [Range(0f, 1f)] public float hyperArmorStart;
        [Range(0f, 1f)] public float hyperArmorEnd;
        [Tooltip("霸體中受到的傷害倍率")]
        [Range(0f, 1f)] public float hyperArmorDamageScale = 0.7f;

        [Header("取消與派生")]
        public CancelWindow[] cancelWindows = Array.Empty<CancelWindow>();
        [Tooltip("取消窗口內按 Attack 派生的招式（null = 不可派生）")]
        public AttackActionSO followUpOnAttack;
        [Tooltip("取消窗口內按 Special 派生的招式（null = 不可派生）")]
        public AttackActionSO followUpOnSpecial;
        [Tooltip("蓄力招式：舉劍 / 蓄力中按 Special 派生（大劍：鐵山靠）")]
        public AttackActionSO followUpOnSpecialWhileCharging;
        [Tooltip("蓄力連段的下一招（蓄力斬 → 強蓄力斬 → 真蓄力斬）。經由鐵山靠接續。")]
        public AttackActionSO chainNextCharge;
        [Tooltip("true：此招（鐵山靠）按 Attack 時，優先接「前一個蓄力招式的 chainNextCharge」，沒有才用 followUpOnAttack")]
        public bool usesChargeChain;

        [Header("頓幀")]
        [Tooltip("非蓄力招式使用；蓄力招式以各段 hitstop 為準")]
        [Min(0f)] public float hitstopDuration = 0.06f;
        public bool hitstopTargetToo = true;

        [Header("位移")]
        public bool useRootMotion;
        [Tooltip("出招時往前踏步的距離（m）")]
        [Min(0f)] public float stepDistance = 0.4f;
        [Range(0f, 1f)] public float stepStart = 0.05f;
        [Range(0f, 1f)] public float stepEnd = 0.25f;

        [Header("鏡頭")]
        [Min(0f)] public float cameraShake;

        [Header("膠囊替身揮劍（無動畫時使用）")]
        public PlaceholderSwing placeholderSwing = PlaceholderSwing.Default;

        int _animHash;
        public int AnimHash => _animHash != 0 ? _animHash : (_animHash = Animator.StringToHash(animStateName ?? string.Empty));

        // ───── 查詢 ─────

        public int ChargeLevelCount => chargeLevels?.Length ?? 0;
        public int MaxChargeLevel => Mathf.Max(0, ChargeLevelCount - 1);
        public float LastThreshold => ChargeLevelCount > 0 ? chargeLevels[ChargeLevelCount - 1].threshold : 0f;

        public int ClampLevel(int level) => Mathf.Clamp(level, 0, MaxChargeLevel);

        /// <summary>按住 holdTime 秒時的蓄力等級。</summary>
        public int EvaluateChargeLevel(float holdTime)
        {
            int level = 0;
            for (int i = 0; i < ChargeLevelCount; i++)
                if (holdTime >= chargeLevels[i].threshold) level = i;
            return level;
        }

        public float GetMotionValue(int level)
        {
            if (ChargeLevelCount == 0) return motionValue;
            var data = chargeLevels[ClampLevel(level)];
            return data.motionValueOverride > 0f ? data.motionValueOverride : motionValue;
        }

        public float GetMultiplier(int level)
            => ChargeLevelCount == 0 ? 1f : chargeLevels[ClampLevel(level)].damageMultiplier;

        public float GetHitstop(int level)
            => ChargeLevelCount == 0 ? hitstopDuration : chargeLevels[ClampLevel(level)].hitstop;

        public bool HasHyperArmor => hyperArmorEnd > hyperArmorStart;
        public bool IsHyperArmorActive(float normalized) => HasHyperArmor && normalized >= hyperArmorStart && normalized <= hyperArmorEnd;

        public HitReactionType GetHitReaction(int level)
        {
            if (ChargeLevelCount == 0) return hitReaction;
            var over = chargeLevels[ClampLevel(level)].hitReactionOverride;
            return over != HitReactionType.None ? over : hitReaction;
        }

        void OnValidate()
        {
            _animHash = 0;
            if (stepEnd < stepStart) stepEnd = stepStart;
            if (hitWindows != null && hitWindows.Length > 32)
                Debug.LogWarning($"[{name}] hitWindows 最多 32 段。", this);
            if (chargeLevels != null)
            {
                for (int i = 1; i < chargeLevels.Length; i++)
                    if (chargeLevels[i].threshold < chargeLevels[i - 1].threshold)
                        Debug.LogWarning($"[{name}] chargeLevels[{i}].threshold 小於前一段，請保持遞增。", this);
            }
        }
    }

    [Serializable]
    public struct ChargeLevelData
    {
        [Tooltip("達到此等級所需按住秒數（Lv0 = 0）")]
        [Min(0f)] public float threshold;
        [Tooltip("乘在動作值上的倍率")]
        [Min(0f)] public float damageMultiplier;
        [Tooltip(">0 時取代基礎動作值")]
        [Min(0f)] public float motionValueOverride;
        [Tooltip("此等級的出招動畫狀態名（之後接 Animator）")]
        public string releaseStateName;
        [Tooltip("頓幀秒數（越高段越重）")]
        [Min(0f)] public float hitstop;
        public HitReactionType hitReactionOverride;

        public ChargeLevelData(float threshold, float damageMultiplier, float hitstop,
                               HitReactionType reaction = HitReactionType.None, string releaseStateName = null)
        {
            this.threshold = threshold;
            this.damageMultiplier = damageMultiplier;
            this.hitstop = hitstop;
            motionValueOverride = 0f;
            hitReactionOverride = reaction;
            this.releaseStateName = releaseStateName;
        }
    }

    [Serializable]
    public struct HitWindow
    {
        [Range(0f, 1f)] public float startNormalized;
        [Range(0f, 1f)] public float endNormalized;
        [Tooltip("此段命中的動作值比例（多段攻擊分配 MV 用）")]
        [Min(0f)] public float motionValueScale;

        public HitWindow(float start, float end, float motionValueScale = 1f)
        {
            startNormalized = start;
            endNormalized = end;
            this.motionValueScale = motionValueScale;
        }
    }

    [Serializable]
    public struct CancelWindow
    {
        [Range(0f, 1f)] public float startNormalized;
        [Range(0f, 1f)] public float endNormalized;
        public CommandMask allowed;

        public CancelWindow(float start, float end, CommandMask allowed)
        {
            startNormalized = start;
            endNormalized = end;
            this.allowed = allowed;
        }
    }

    /// <summary>膠囊替身用的程式化揮劍：武器 Pivot 的區域歐拉角（以數值插值，不走最短路徑）。</summary>
    [Serializable]
    public struct PlaceholderSwing
    {
        public Vector3 windupEuler;
        public Vector3 endEuler;
        [Range(0f, 1f)] public float swingStart;
        [Range(0f, 1f)] public float swingEnd;

        public static PlaceholderSwing Default => new PlaceholderSwing
        {
            windupEuler = new Vector3(-120f, 0f, 0f),
            endEuler = new Vector3(65f, 0f, 0f),
            swingStart = 0f,
            swingEnd = 0.18f,
        };
    }
}
