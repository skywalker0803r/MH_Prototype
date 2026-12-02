namespace MH.Player
{
    /// <summary>
    /// 一般（不可蓄力）攻擊：橫掃等。進入即開始 Release，其餘全部由 AttackStateBase 與 SO 處理。
    /// 任何 isChargeable = false 的 AttackActionSO 都由這個狀態執行。
    /// </summary>
    public class WideSlashState : AttackStateBase
    {
        public WideSlashState(PlayerContext ctx, PlayerStateMachine machine) : base(ctx, machine) { }

        public override PlayerStateId Id => PlayerStateId.WideSlash;
        public override string DebugInfo => ReleaseDebugInfo;

        protected override void OnAttackEnter()
        {
            BeginRelease(0, false);
        }

        protected override void OnTick(float dt)
        {
            if (Action == null) return;
            TickRelease(dt);
        }
    }
}
