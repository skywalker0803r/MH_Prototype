using MH.Data;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 有角色模型時：依拔刀狀態把武器掛到「右手」或「背上」骨骼插槽。
    /// 偏移存在 WeaponDataSO（資產），所以 Play 模式中調整後執行右鍵選單 Capture，離開 Play 也不會遺失。
    ///
    /// 調整方式：Play → 拔刀 → 在 Hierarchy 直接移動 / 旋轉 WeaponPivot 到滿意 →
    ///          WeaponSocketSwitcher 右上角 ⋮ → Capture Current Offset。收刀狀態同理調背上位置。
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class WeaponSocketSwitcher : MonoBehaviour
    {
        [SerializeField] PlayerController player;
        [SerializeField] Transform weaponRoot;
        [SerializeField] Transform handSocket;
        [SerializeField] Transform backSocket;

        bool _initialized;
        bool _lastDrawn;

        public Transform WeaponRoot => weaponRoot;

        void Awake()
        {
            if (player == null) player = GetComponentInParent<PlayerController>();
        }

        void LateUpdate()
        {
            if (player == null || player.Context == null || weaponRoot == null) return;

            bool drawn = player.Context.IsWeaponDrawn;
            if (_initialized && drawn == _lastDrawn) return;

            _initialized = true;
            _lastDrawn = drawn;
            Attach(drawn);
        }

        public void Attach(bool toHand)
        {
            var socket = toHand ? handSocket : backSocket;
            var weapon = player != null ? player.Weapon : null;
            if (socket == null || weaponRoot == null) return;

            weaponRoot.SetParent(socket, false);
            if (weapon != null)
            {
                weaponRoot.localPosition = toHand ? weapon.handPositionOffset : weapon.backPositionOffset;
                weaponRoot.localRotation = Quaternion.Euler(toHand ? weapon.handEulerOffset : weapon.backEulerOffset);
            }
        }

        [ContextMenu("Capture Current Offset")]
        void CaptureCurrentOffset()
        {
            var weapon = player != null ? player.Weapon : null;
            if (weapon == null || weaponRoot == null) return;

            bool inHand = weaponRoot.parent == handSocket;
            bool onBack = weaponRoot.parent == backSocket;
            if (!inHand && !onBack)
            {
                Debug.LogWarning("[WeaponSocketSwitcher] 武器目前不在手上或背上插槽。");
                return;
            }

            if (inHand)
            {
                weapon.handPositionOffset = weaponRoot.localPosition;
                weapon.handEulerOffset = weaponRoot.localEulerAngles;
            }
            else
            {
                weapon.backPositionOffset = weaponRoot.localPosition;
                weapon.backEulerOffset = weaponRoot.localEulerAngles;
            }

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(weapon);
            UnityEditor.AssetDatabase.SaveAssets();
#endif
            Debug.Log($"[WeaponSocketSwitcher] 已儲存{(inHand ? "手上" : "背上")}偏移到 {weapon.name}：pos {weaponRoot.localPosition}  rot {weaponRoot.localEulerAngles}");
        }
    }
}
