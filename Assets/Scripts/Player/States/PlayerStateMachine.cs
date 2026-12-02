using MH.Combat;
using MH.Core;

namespace MH.Player
{
    /// <summary>
    /// 玩家專用狀態機。
    /// ForceHit：受擊專用入口，由 PlayerController 在傷害成立、且當前狀態允許硬直時呼叫。
    /// </summary>
    public class PlayerStateMachine : StateMachine<PlayerStateId, PlayerState>
    {
        public void Register(PlayerState state) => Register(state.Id, state);

        public void ForceHit(in HitInfo hit)
        {
            GetState<HitStaggerState>(PlayerStateId.HitStagger).Prepare(hit);
            ChangeState(PlayerStateId.HitStagger);
        }
    }
}
