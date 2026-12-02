using UnityEngine;

namespace MH.Data
{
    [CreateAssetMenu(fileName = "NewWeapon", menuName = "MH/Combat/Weapon Data")]
    public class WeaponDataSO : ScriptableObject
    {
        [Header("基本")]
        public string weaponName = "Greatsword";
        [Tooltip("攻擊力（真實值，非顯示值）")]
        [Min(0f)] public float attack = 220f;
        [Tooltip("會心率 %（預留）")]
        [Range(-100f, 100f)] public float affinity;

        [Header("招式表")]
        [Tooltip("納刀狀態按 Attack：拔刀攻擊")]
        public AttackActionSO drawAttack;
        [Tooltip("拔刀狀態按 Attack 的起手招")]
        public AttackActionSO primaryAttack;
        [Tooltip("拔刀狀態按 Special 的起手招")]
        public AttackActionSO specialAttack;

        [Header("拔刀（Unsheathe）")]
        [Min(0.05f)] public float drawDuration = 0.55f;
        [Tooltip("武器從背上移到手上的時間點（秒）")]
        [Min(0f)] public float drawSwapTime = 0.25f;
        [Tooltip("此時間後可翻滾取消（秒）")]
        [Min(0f)] public float drawCancelStart = 0.3f;
        [Min(0f)] public float drawMoveSpeed = 1.2f;

        [Header("收刀（Sheathe）— 大劍收刀慢，是風險設計")]
        [Min(0.05f)] public float sheatheDuration = 1.1f;
        [Min(0f)] public float sheatheSwapTime = 0.75f;
        [Min(0f)] public float sheatheMoveSpeed = 1.3f;

        [Header("拔刀移動")]
        [Min(0f)] public float drawnWalkSpeed = 1.7f;
        [Min(0f)] public float drawnTurnSpeed = 540f;

        [Header("角色模型插槽偏移（WeaponSocketSwitcher 使用；Play 中調整後右鍵 Capture）")]
        [Tooltip("武器根（握把）相對右手骨的位置")]
        public Vector3 handPositionOffset = new Vector3(0f, 0.08f, 0.02f);
        public Vector3 handEulerOffset = new Vector3(0f, 0f, 0f);
        [Tooltip("武器根相對背部骨（UpperChest / Chest）的位置")]
        public Vector3 backPositionOffset = new Vector3(0.15f, 0.3f, -0.2f);
        public Vector3 backEulerOffset = new Vector3(110f, 0f, 30f);
    }
}
