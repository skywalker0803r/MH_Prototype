using MH.Data;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 使用道具（喝回復藥）：只能慢走，不能攻擊、翻滾（同原作）；可被攻擊打斷。
    /// 進入時就消耗道具，effectDelay 秒後才生效 —— 在那之前被打中就白喝了。
    /// 有「Drink」動畫時播放並拉伸到 useDuration；沒有則維持移動動畫。
    /// </summary>
    public class UseItemState : PlayerState
    {
        ItemSO _item;
        bool _applied;

        public UseItemState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.UseItem;
        public override string DebugInfo => _item != null
            ? $"{_item.displayName}  {StateTime:F2}/{_item.useDuration:F2}s{(_applied ? "  ✓" : string.Empty)}"
            : "—";

        /// <summary>使用中的道具（HUD 用）。</summary>
        public ItemSO Item => _item;
        public float Progress => _item != null ? Mathf.Clamp01(StateTime / _item.useDuration) : 0f;

        public void Prepare(ItemSO item) => _item = item;

        protected override void OnEnter()
        {
            _applied = false;
            var inv = Ctx.Inventory;
            var consumed = inv != null ? inv.ConsumeSelected() : null;
            if (consumed == null)
            {
                ReturnToLocomotion();
                return;
            }
            _item = consumed;

            bool animated = Ctx.Anim != null && Ctx.Anim.PlayFitted(AnimStates.Drink, _item.useDuration, 0f, 1f, 0.12f);
            if (!animated) Ctx.Anim?.PlayLoop(AnimStates.LocoSheathed, 0.15f);
        }

        protected override void OnTick(float dt)
        {
            if (_item == null) return;

            MoveWithInput(_item.moveSpeed, 240f, dt);
            Ctx.Anim?.SetMoveSpeed(Ctx.Motor.PlanarSpeed, dt);

            // 膠囊替身：仰頭喝
            if (Ctx.Visual != null)
            {
                float tilt = Mathf.Sin(Mathf.Clamp01(StateTime / _item.useDuration) * Mathf.PI) * -18f;
                Ctx.Visual.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            }

            if (!_applied && StateTime >= _item.effectDelay)
            {
                _applied = true;
                Ctx.Inventory?.ApplyEffect(_item);
            }

            if (StateTime >= _item.useDuration) ReturnToLocomotion();
        }

        protected override void OnExit()
        {
            if (Ctx.Visual != null) Ctx.Visual.localRotation = Quaternion.identity;
            if (!_applied && _item != null)
                Debug.Log($"<color=#ffb070>[Item]</color> {_item.displayName} 使用被打斷，沒有效果");
        }
    }
}
