using MH.Combat;
using MH.Core;
using MH.Data;
using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 所有 PlayerState 共用的依賴容器。由 PlayerController 建立並注入。
    /// </summary>
    public class PlayerContext
    {
        public PlayerController Controller;
        public Transform Root;
        /// <summary>程式化表現的對象（膠囊替身翻滾 / 喘氣 / 受擊時旋轉它）。有角色動畫時為 null。</summary>
        public Transform Visual;
        public Vector3 VisualRestPosition;

        /// <summary>角色動畫（可為 null = 膠囊替身模式）。狀態一律以 Anim?.Xxx 呼叫。</summary>
        public PlayerAnimator Anim;

        public PlayerMotor Motor;
        public PlayerInputReader Input;
        public InputBuffer Buffer;
        public LocalClock Clock;
        public StaminaSystem Stamina;
        public DamageReceiver Receiver;    // 可為 null
        public PlayerInventory Inventory;  // 可為 null（沒有道具欄）

        /// <summary>拔刀中按使用道具 → 先收刀，收完立刻使用。記錄按下時間（過久就作廢）。</summary>
        public float PendingItemUseTime = -99f;

        public PlayerLocomotionConfigSO Locomotion;
        public DodgeConfigSO Dodge;
        public StaminaConfigSO StaminaConfig;
        public HitReactionConfigSO HitReactions;

        public WeaponDataSO Weapon;
        public WeaponPoseDriver WeaponPose;   // 可為 null
        public WeaponTracer Tracer;           // 可為 null

        public Transform CameraTransform;

        /// <summary>拔刀中？</summary>
        public bool IsWeaponDrawn;

        /// <summary>無敵幀旗標；由 DodgeRoll / 倒地設定，DamageReceiver 的 HitFilter 讀取。</summary>
        public bool IsInvulnerable;

        /// <summary>true：攻擊判定由 Animation Event 驅動；false：由 AttackActionSO.hitWindows 時間軸驅動。</summary>
        public bool UseAnimationEvents;

        /// <summary>蓄力連段：鐵山靠之後要接的蓄力招式（由 ChargeSlash 在派生鐵山靠時寫入）。</summary>
        public AttackActionSO PendingChargeChain;

        public bool LogLocomotionModes;

        public bool HasWeapon => Weapon != null && Weapon.drawAttack != null;

        /// <summary>把搖桿輸入轉成「相對鏡頭」的水平世界方向（保留輸入大小）。</summary>
        public Vector3 CameraRelative(Vector2 input)
        {
            Vector3 forward, right;
            if (CameraTransform != null)
            {
                forward = CameraTransform.forward;
                right = CameraTransform.right;
            }
            else
            {
                forward = Vector3.forward;
                right = Vector3.right;
            }

            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            return forward * input.y + right * input.x;
        }
    }
}
