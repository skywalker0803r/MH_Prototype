namespace MH.Core
{
    /// <summary>
    /// 狀態最小介面。玩家與（未來的）魔物 AI 共用。
    /// dt 由擁有者傳入（通常是 LocalClock.DeltaTime，頓幀時為 0）。
    /// </summary>
    public interface IState
    {
        void Enter();
        void Exit();
        void Tick(float dt);
        void FixedTick(float dt);
    }
}
