using UnityEngine;

namespace MH.Player
{
    public enum AnimEventType
    {
        None = 0,
        HitboxOn = 1,
        HitboxOff = 2,
        ResetHitList = 3,
        WeaponToHand = 4,
        WeaponToBack = 5,
        Footstep = 6,
    }

    /// <summary>
    /// Animation Event 只能呼叫「Animator 所在 GameObject」上的方法，所以掛在角色模型上轉送給 PlayerController。
    /// 在動畫 clip 中新增事件時，函式名填 Fire、Int 參數填 AnimEventType 數值；或直接用下方具名方法。
    /// PlayerController.useAnimationEvents = true 時，攻擊判定改由這裡驅動（不再用 SO 的時間軸）。
    /// </summary>
    public class AnimationEventRelay : MonoBehaviour
    {
        [SerializeField] PlayerController target;

        void Awake()
        {
            if (target == null) target = GetComponentInParent<PlayerController>();
        }

        public void Fire(int eventType) => Send((AnimEventType)eventType);

        public void HitboxOn() => Send(AnimEventType.HitboxOn);
        public void HitboxOff() => Send(AnimEventType.HitboxOff);
        public void ResetHitList() => Send(AnimEventType.ResetHitList);
        public void WeaponToHand() => Send(AnimEventType.WeaponToHand);
        public void WeaponToBack() => Send(AnimEventType.WeaponToBack);
        public void Footstep() => Send(AnimEventType.Footstep);

        void Send(AnimEventType e)
        {
            if (target != null) target.OnAnimEvent(e);
        }
    }
}
