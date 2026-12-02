using UnityEngine;

namespace MH.Monster
{
    /// <summary>
    /// 逃跑（換區域）：血量低於門檻時由 HuntManager 觸發。無視獵人，跑到目的地後回到待機（重新進入「未發現」狀態），
    /// 獵人追上來進入感知範圍才會再咆哮開打。可被部位硬直 / 倒地打斷，結束後由 Chase 接回繼續逃。
    /// </summary>
    public class MonsterRetreatState : MonsterState
    {
        const float ArriveDistance = 4f;
        const float MaxDuration = 45f;      // 保險：卡住太久就當作到了
        const float StuckCheckInterval = 1f;
        const float StuckGiveUpTime = 4f;

        Vector3 _lastCheckPos;
        float _checkTimer;
        float _stuckTime;

        public MonsterRetreatState(MonsterContext ctx, MonsterStateMachine machine) : base(ctx, machine) { }
        public override MonsterStateId Id => MonsterStateId.Retreat;
        public override bool CanBeInterrupted => true;

        public override string DebugInfo => Ctx.RetreatDestination.HasValue
            ? $"逃跑中  剩 {Flat(Ctx.RetreatDestination.Value - Ctx.Root.position).magnitude:F1}m"
            : "逃跑中";

        protected override void OnEnter()
        {
            Ctx.CurrentAttack = null;
            Ctx.Visual.SetPose(MonsterPose.Locomotion);
            _lastCheckPos = Ctx.Root.position;
            _checkTimer = 0f;
            _stuckTime = 0f;
            Debug.Log($"<color=#ff7043>[Monster]</color> {Ctx.Data.displayName} 逃跑了！");
        }

        protected override void OnTick(float dt)
        {
            if (!Ctx.RetreatDestination.HasValue)
            {
                Machine.ChangeState(MonsterStateId.Chase);
                return;
            }

            var data = Ctx.Data;
            Vector3 to = Flat(Ctx.RetreatDestination.Value - Ctx.Root.position);
            if (to.magnitude <= ArriveDistance || StateTime > MaxDuration)
            {
                Arrive();
                return;
            }

            Ctx.Motor.RotateTowards(to, data.turnSpeed * 1.2f, dt);
            float angle = Vector3.Angle(Ctx.Root.forward, to);
            float speed = data.runSpeed * 1.05f * Mathf.Clamp01(1f - (angle - 40f) / 80f);
            Ctx.Motor.MoveTowardsVelocity(Ctx.Root.forward * speed, data.acceleration, dt);
            Ctx.Visual.SetMoveSpeed(Ctx.Motor.PlanarSpeed);

            // 卡住偵測（被樹 / 岩石擋住）：持續幾秒幾乎沒移動就放棄，在原地重新待機
            _checkTimer += dt;
            if (_checkTimer >= StuckCheckInterval)
            {
                float moved = Flat(Ctx.Root.position - _lastCheckPos).magnitude;
                _stuckTime = moved < 0.6f && angle < 60f ? _stuckTime + _checkTimer : 0f;
                _lastCheckPos = Ctx.Root.position;
                _checkTimer = 0f;
                if (_stuckTime >= StuckGiveUpTime) Arrive();
            }
        }

        void Arrive()
        {
            Ctx.RetreatDestination = null;
            Ctx.Discovered = false;
            Ctx.PendingRoar = false;
            Ctx.Motor.Stop();
            Debug.Log($"<color=#ff7043>[Monster]</color> {Ctx.Data.displayName} 移動到新區域");
            Machine.ChangeState(MonsterStateId.Idle);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
