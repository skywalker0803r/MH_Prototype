using System;
using UnityEngine;

namespace MH.Data
{
    [CreateAssetMenu(fileName = "NewMonster", menuName = "MH/Monster/Monster Data")]
    public class MonsterDataSO : ScriptableObject
    {
        public string displayName = "岩顎龍";
        [Min(1f)] public float maxHealth = 2500f;

        [Header("移動")]
        [Min(0f)] public float walkSpeed = 3f;
        [Min(0f)] public float runSpeed = 6.5f;
        [Tooltip("與目標距離超過此值時改用跑的")]
        [Min(0f)] public float runDistance = 10f;
        [Tooltip("與目標距離小於此值時停下（只轉向）")]
        [Min(0f)] public float stopDistance = 3.5f;
        [Min(0f)] public float turnSpeed = 110f;
        [Min(0f)] public float acceleration = 14f;
        public float gravity = -25f;

        [Header("感知")]
        [Min(0f)] public float detectRange = 18f;
        [Tooltip("目標超過此距離就放棄、回到待機")]
        [Min(0f)] public float loseRange = 45f;

        [Header("思考")]
        [Tooltip("追擊時多久評估一次出招")]
        [Min(0.05f)] public float decisionInterval = 0.35f;
        [Tooltip("每招結束後的發呆時間（秒，隨機）")]
        public Vector2 pauseAfterAttack = new Vector2(0.3f, 1.1f);

        [Header("攻擊")]
        public MonsterAttackSO[] attacks = Array.Empty<MonsterAttackSO>();
        [Tooltip("發現獵人時、進入憤怒時使用")]
        public MonsterAttackSO roar;

        [Header("憤怒")]
        [Tooltip("累積多少傷害進入憤怒")]
        [Min(1f)] public float enrageDamage = 650f;
        [Min(0f)] public float enrageDuration = 40f;
        [Min(1f)] public float enragedSpeedMultiplier = 1.25f;
        [Range(0.1f, 1f)] public float enragedCooldownMultiplier = 0.6f;
        [Min(1f)] public float enragedDamageMultiplier = 1.2f;

        [Header("部位")]
        public MonsterPartData[] parts = Array.Empty<MonsterPartData>();
        [Tooltip("每次硬直後門檻提高的倍率")]
        [Min(1f)] public float thresholdGrowth = 1.3f;
        [Min(0.1f)] public float flinchDuration = 1.1f;
        [Min(0.1f)] public float downDuration = 4f;

        [Header("原型")]
        [Tooltip("討伐後幾秒重生")]
        [Min(0f)] public float respawnDelay = 8f;

        public bool TryGetPart(string partId, out MonsterPartData part)
        {
            if (parts != null)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].partId == partId)
                    {
                        part = parts[i];
                        return true;
                    }
                }
            }
            part = default;
            return false;
        }
    }

    [Serializable]
    public struct MonsterPartData
    {
        [Tooltip("對應 Hurtbox 的 partId")]
        public string partId;
        [Tooltip("累積多少傷害造成硬直")]
        [Min(0f)] public float flinchThreshold;
        [Tooltip("累積多少傷害部位破壞（0 = 不可破壞）")]
        [Min(0f)] public float breakThreshold;
        [Tooltip("true：此部位硬直時改為倒地（腳）")]
        public bool topple;
        [Tooltip("破壞時隱藏的子物件名稱（例如 Horns、Tail2Pivot）")]
        public string breakHideObject;
        [Tooltip("破壞時的顯示名稱")]
        public string breakName;
    }
}
