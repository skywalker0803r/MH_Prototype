using MH.Core;
using MH.Data;
using UnityEngine;

namespace MH.Monster
{
    /// <summary>
    /// 怪物的外觀表現層。AI 狀態只透過這個介面通知「現在在做什麼」，不關心是程式化方塊還是真的動畫。
    /// - MonsterPoseDriver：方塊替身（程式化姿勢）
    /// - MonsterAnimator：角色模型（Animator）
    /// </summary>
    public interface IMonsterVisual
    {
        void Bind(LocalClock clock, MonsterDataSO data);

        /// <summary>非攻擊類姿勢：移動、硬直、倒地、死亡。</summary>
        void SetPose(MonsterPose pose);

        /// <summary>目前姿勢 / 階段的進度 0~1。</summary>
        void SetPoseT(float t);

        void SetMoveSpeed(float metersPerSecond);

        void SetEyes(Color color);

        /// <summary>攻擊進入某階段（0 = Windup、1 = Active、2 = Recover），duration = 該階段秒數。</summary>
        void OnAttackPhase(MonsterAttackSO attack, int phase, float duration);

        /// <summary>以怪物本地時間更新（頓幀時 dt = 0）。</summary>
        void Tick(float dt);
    }

    /// <summary>沒有任何外觀元件時使用，避免狀態到處判 null。</summary>
    public sealed class NullMonsterVisual : IMonsterVisual
    {
        public static readonly NullMonsterVisual Instance = new();
        public void Bind(LocalClock clock, MonsterDataSO data) { }
        public void SetPose(MonsterPose pose) { }
        public void SetPoseT(float t) { }
        public void SetMoveSpeed(float metersPerSecond) { }
        public void SetEyes(Color color) { }
        public void OnAttackPhase(MonsterAttackSO attack, int phase, float duration) { }
        public void Tick(float dt) { }
    }
}
