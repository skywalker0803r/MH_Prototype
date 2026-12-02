using System.Collections.Generic;
using UnityEngine;

namespace MH.CameraSystem
{
    /// <summary>掛在可被鏡頭鎖定的物件上（魔物、訓練木樁）。</summary>
    public class LockOnTarget : MonoBehaviour
    {
        static readonly List<LockOnTarget> s_all = new();
        public static IReadOnlyList<LockOnTarget> All => s_all;

        [Tooltip("鎖定點相對於物件原點的偏移（世界座標）")]
        [SerializeField] Vector3 lockPointOffset = Vector3.zero;

        public Vector3 LockPoint => transform.position + lockPointOffset;

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        // 關閉 Domain Reload（Enter Play Mode Options）時仍能正確重置靜態清單
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.9f);
            Gizmos.DrawWireSphere(LockPoint, 0.25f);
        }
    }
}
