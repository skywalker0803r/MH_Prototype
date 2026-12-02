using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 耐力歸零的喘氣硬直：期間無法行動（緩衝的指令會自然過期），耐力立即以加快倍率恢復。
    /// 膠囊替身以前傾 + 起伏表現喘氣。
    /// </summary>
    public class ExhaustedState : PlayerState
    {
        public ExhaustedState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.Exhausted;
        public override float StaminaRegenMultiplier => Ctx.StaminaConfig.exhaustedRegenMultiplier;
        public override string DebugInfo => $"{StateTime:F2}/{Ctx.StaminaConfig.exhaustedDuration:F2}s";

        protected override void OnEnter()
        {
            Ctx.Stamina.SkipRegenDelay();
            Ctx.Anim?.PlayLoop(AnimStates.Exhausted, 0.2f);
            Debug.Log("<color=#ffe066>[Stamina]</color> 耐力耗盡 → 喘氣硬直");
        }

        protected override void OnTick(float dt)
        {
            Decelerate(dt);

            if (Ctx.Visual != null)
            {
                float bob = Mathf.Sin(StateTime * 11f) * 5f;
                Ctx.Visual.localRotation = Quaternion.Euler(22f + bob, 0f, 0f);
            }

            if (StateTime >= Ctx.StaminaConfig.exhaustedDuration)
                ReturnToLocomotion();
        }

        protected override void OnExit()
        {
            if (Ctx.Visual != null) Ctx.Visual.localRotation = Quaternion.identity;
        }
    }
}
