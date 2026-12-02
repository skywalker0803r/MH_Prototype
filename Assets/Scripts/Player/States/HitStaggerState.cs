using MH.Combat;
using MH.Data;
using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 受擊硬直：Flinch（小硬直）/ Knockback（擊退）/ Knockdown（倒地）。
    /// - 進入時清空輸入緩衝、關閉判定，面向攻擊者並沿攻擊方向被推開（速度線性衰減）。
    /// - 不可取消；擊退與倒地在 rollOutAfter 之後可吃緩衝翻滾（受身）—— 所以玩家可以提早按。
    /// - 倒地有無敵區間（invulnerableFrom ~ invulnerableTo）。
    /// - 硬直中再被打：重新進入（自我轉換，計時重置）。
    /// - 武器保持原本的拔刀/納刀狀態。
    /// </summary>
    public class HitStaggerState : PlayerState
    {
        HitInfo _pendingHit;
        HitInfo _hit;
        HitReactionConfigSO.ReactionParams _params;
        Vector3 _pushDir;
        bool _invulnerable;
        bool _getUpPlayed;

        public HitStaggerState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.HitStagger;

        public override string DebugInfo
        {
            get
            {
                string rollOut = _params.rollOutAfter >= 0f
                    ? (StateTime >= _params.rollOutAfter ? "  受身OK" : $"  受身 {_params.rollOutAfter - StateTime:F2}s")
                    : string.Empty;
                return $"{_hit.Reaction}  {StateTime:F2}/{_params.duration:F2}s{rollOut}";
            }
        }

        public void Prepare(in HitInfo hit) => _pendingHit = hit;

        protected override void OnEnter()
        {
            _hit = _pendingHit;
            var reaction = _hit.Reaction == HitReactionType.None ? HitReactionType.Flinch : _hit.Reaction;
            _hit.Reaction = reaction;
            _params = Ctx.HitReactions.Get(reaction);

            Ctx.Buffer.Clear();
            Ctx.Tracer?.EndTrace();
            Ctx.WeaponPose?.ClearTint();
            if (Ctx.IsWeaponDrawn) Ctx.WeaponPose?.BlendToDrawn();
            else Ctx.WeaponPose?.BlendToSheathed();
            Ctx.IsInvulnerable = false;
            _invulnerable = false;

            _pushDir = _hit.Direction;
            _pushDir.y = 0f;
            if (_pushDir.sqrMagnitude < 0.0001f) _pushDir = -Ctx.Root.forward;
            _pushDir.Normalize();

            // 面向攻擊者，往後被推
            Ctx.Motor.SnapRotation(-_pushDir);
            Ctx.Motor.SetPlanarVelocity(_pushDir * _params.pushSpeed);

            PlayReactionAnimation(reaction);

            Debug.Log($"<color=#ff6b6b>[HitStagger]</color> {reaction}  傷害 {_hit.Damage:F0}  （{_hit.ActionId}）");
        }

        protected override void OnTick(float dt)
        {
            float t = Mathf.Clamp01(StateTime / _params.duration);

            // 推力線性衰減（前 60% 時間）
            float push = _params.pushSpeed * Mathf.Clamp01(1f - StateTime / (_params.duration * 0.6f));
            Ctx.Motor.SetPlanarVelocity(_pushDir * push);

            UpdateVisual(t);

            // 倒地 → 起身（有 GetUp 動畫時）
            if (!_getUpPlayed && _hit.Reaction == HitReactionType.Knockdown && t >= KnockdownGetUpStart
                && Ctx.Anim != null && Ctx.Anim.Has(AnimStates.GetUp))
            {
                _getUpPlayed = true;
                Ctx.Anim.PlayFitted(AnimStates.GetUp, _params.duration * (1f - KnockdownGetUpStart), 0f, 1f, 0.15f);
            }

            // 倒地無敵
            bool inv = _params.invulnerableTo > _params.invulnerableFrom
                       && StateTime >= _params.invulnerableFrom && StateTime <= _params.invulnerableTo;
            if (inv != _invulnerable)
            {
                _invulnerable = inv;
                Ctx.IsInvulnerable = inv;
            }

            // 受身翻滾
            if (_params.rollOutAfter >= 0f && StateTime >= _params.rollOutAfter
                && Ctx.Buffer.TryConsume(CommandMask.Dodge, out var command))
            {
                Debug.Log("<color=#ff6b6b>[HitStagger]</color> 受身翻滾");
                if (TryDodge(command)) return;
            }

            if (StateTime >= _params.duration)
                ReturnToLocomotion();
        }

        const float KnockdownGetUpStart = 0.6f;

        void PlayReactionAnimation(HitReactionType reaction)
        {
            _getUpPlayed = false;
            var anim = Ctx.Anim;
            if (anim == null) return;

            string key = reaction switch
            {
                HitReactionType.Knockdown => AnimStates.HitKnockdown,
                HitReactionType.Knockback => AnimStates.HitKnockback,
                _ => AnimStates.HitFlinch,
            };

            // 有起身動畫時，倒地動畫只佔前 60%
            float duration = reaction == HitReactionType.Knockdown && anim.Has(AnimStates.GetUp)
                ? _params.duration * KnockdownGetUpStart
                : _params.duration;

            if (!anim.PlayFitted(key, duration, 0f, 1f, 0.05f))
                anim.PlayFitted(AnimStates.HitFlinch, _params.duration, 0f, 1f, 0.05f);   // 缺動畫時退回小硬直
        }

        void UpdateVisual(float t)
        {
            var visual = Ctx.Visual;
            if (visual == null) return;

            // 前 20% 倒下、最後 25% 起身
            float amount;
            if (t < 0.2f) amount = Smooth(t / 0.2f);
            else if (t > 0.75f) amount = 1f - Smooth((t - 0.75f) / 0.25f);
            else amount = 1f;

            visual.localRotation = Quaternion.Euler(_params.visualTilt * amount, 0f, 0f);
            visual.localPosition = Ctx.VisualRestPosition + Vector3.down * (_params.visualDrop * amount);
        }

        protected override void OnExit()
        {
            Ctx.IsInvulnerable = false;
            _invulnerable = false;

            if (Ctx.Visual != null)
            {
                Ctx.Visual.localRotation = Quaternion.identity;
                Ctx.Visual.localPosition = Ctx.VisualRestPosition;
            }
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
