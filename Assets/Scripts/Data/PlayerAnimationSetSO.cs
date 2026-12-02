using System;
using UnityEngine;

namespace MH.Data
{
    /// <summary>
    /// 玩家動畫槽位表（Mixamo 等任何 Humanoid 動畫）。
    /// 由 MH ▸ Animation ▸ 2. Auto-Fill Animation Set 依檔名自動填入，可手動修正。
    /// AnimatorController 由 3. Build Animator Controller 依此表自動產生（不需手動拉 Animator 狀態）。
    ///
    /// 時間原則：遊戲邏輯的時間（AttackActionSO.duration 等）為主，動畫被「拉伸」去配合。
    /// 想讓動畫以原速播放，可在 Attack Timeline 視窗按「Sync Duration To Clip」。
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerAnimationSet", menuName = "MH/Animation/Player Animation Set")]
    public class PlayerAnimationSetSO : ScriptableObject
    {
        [Header("角色模型（Mixamo：FBX for Unity、T-Pose、With Skin）")]
        public GameObject characterModel;

        [Header("納刀移動（Loop）")]
        public AnimationClip idle;
        public AnimationClip walk;
        public AnimationClip jog;
        public AnimationClip sprint;

        [Header("拔刀移動（Loop）")]
        public AnimationClip drawnIdle;
        public AnimationClip drawnWalk;

        [Header("拔刀 / 收刀 / 翻滾 / 喘氣")]
        public AnimationClip draw;
        public AnimationClip sheathe;
        public AnimationClip roll;
        [Tooltip("Loop")]
        public AnimationClip exhausted;

        [Header("受擊")]
        public AnimationClip hitFlinch;
        public AnimationClip hitKnockback;
        public AnimationClip hitKnockdown;
        [Tooltip("可選：倒地後起身（有的話 Knockdown 後段改播這個）")]
        public AnimationClip getUp;

        [Header("道具")]
        [Tooltip("可選：喝藥（Mixamo「Drinking」）。沒有的話喝藥時維持移動動畫。")]
        public AnimationClip drink;

        [Header("攻擊")]
        public AttackAnimEntry[] attacks = Array.Empty<AttackAnimEntry>();

        public bool TryGetAttack(AttackActionSO action, out AttackAnimEntry entry)
        {
            if (action != null && attacks != null)
            {
                for (int i = 0; i < attacks.Length; i++)
                {
                    if (attacks[i].action == action && attacks[i].clip != null)
                    {
                        entry = attacks[i];
                        return true;
                    }
                }
            }
            entry = default;
            return false;
        }
    }

    /// <summary>
    /// 一招攻擊對應的動畫片段。
    /// 一支 clip 可用 clipStart/clipEnd 截取一段（例如從 Mixamo 的連段動畫切出其中一刀）。
    /// 蓄力招式：clip 播到 chargeHold（舉劍最高點）時停住等蓄力，放開後播完剩下部分。
    ///
    ///   clipStart ── 舉劍（windup）── chargeHold ── 出招（release）── clipEnd
    ///   不可蓄力：release = clipStart ~ clipEnd 全段
    /// </summary>
    [Serializable]
    public struct AttackAnimEntry
    {
        public AttackActionSO action;
        public AnimationClip clip;

        [Range(0f, 1f)] public float clipStart;
        [Range(0f, 1f)] public float clipEnd;
        [Tooltip("蓄力招式：舉劍到最高點的位置（clip 正規化時間）。蓄力中停在這一格。")]
        [Range(0f, 1f)] public float chargeHold;

        public float SafeEnd => clipEnd > clipStart ? clipEnd : 1f;
        public float SafeHold => Mathf.Clamp(chargeHold, clipStart, SafeEnd);

        /// <summary>Release 段的起點（clip 正規化時間）。</summary>
        public float ReleaseStart(bool chargeable) => chargeable ? SafeHold : clipStart;

        /// <summary>Release 段正規化時間 n（0~1）→ clip 正規化時間。Attack Timeline 預覽與執行期共用。</summary>
        public float ReleaseToClip(float n, bool chargeable)
            => Mathf.Lerp(ReleaseStart(chargeable), SafeEnd, Mathf.Clamp01(n));

        public static AttackAnimEntry Create(AttackActionSO action, AnimationClip clip, float chargeHold = 0.3f)
            => new AttackAnimEntry { action = action, clip = clip, clipStart = 0f, clipEnd = 1f, chargeHold = chargeHold };
    }
}
