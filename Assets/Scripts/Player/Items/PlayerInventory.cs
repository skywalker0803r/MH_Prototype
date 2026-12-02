using System;
using System.Collections.Generic;
using MH.Combat;
using MH.Data;
using MH.Input;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 獵人的道具欄：持有數量、目前選擇、持續回復（HoT）。
    /// 切換道具由輸入事件直接處理（不進緩衝）；「使用」是緩衝指令，由移動狀態決定能不能用（UseItemState 實際消耗）。
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerInventory : MonoBehaviour
    {
        [Serializable]
        public class Slot
        {
            public ItemSO item;
            [Min(0)] public int count;
        }

        [SerializeField] List<Slot> slots = new();
        [SerializeField] int selectedIndex;

        DamageReceiver _receiver;
        PlayerInputReader _input;
        float _healRemaining;
        float _healRate;

        public IReadOnlyList<Slot> Slots => slots;
        public int SelectedIndex => selectedIndex;
        public Slot Selected => slots.Count > 0 ? slots[Mathf.Clamp(selectedIndex, 0, slots.Count - 1)] : null;
        public bool IsHealing => _healRemaining > 0f;
        /// <summary>尚未加上的回復量（HUD 預覽用）。</summary>
        public float PendingHeal => _healRemaining;

        /// <summary>道具欄內容或選擇改變。</summary>
        public event Action OnChanged;
        /// <summary>無法使用時的原因（HUD 顯示）。</summary>
        public event Action<string> OnUseFailed;
        /// <summary>道具生效（喝下去）：表現層播特效音效。</summary>
        public event Action<ItemSO> OnItemEffect;

        void Awake()
        {
            _receiver = GetComponent<DamageReceiver>();
            _input = GetComponent<PlayerInputReader>();
            if (_input != null) _input.OnItemCycle += Cycle;
            selectedIndex = Mathf.Clamp(selectedIndex, 0, Mathf.Max(0, slots.Count - 1));
        }

        void OnDestroy()
        {
            if (_input != null) _input.OnItemCycle -= Cycle;
        }

        void Update()
        {
            if (_healRemaining <= 0f || _receiver == null) return;
            if (_receiver.IsDead)
            {
                _healRemaining = 0f;
                return;
            }

            float amount = Mathf.Min(_healRemaining, _healRate * Time.deltaTime);
            _healRemaining -= amount;
            _receiver.Heal(amount);
        }

        public void Cycle(int direction)
        {
            if (slots.Count <= 1) return;
            selectedIndex = (selectedIndex + direction + slots.Count) % slots.Count;
            OnChanged?.Invoke();
        }

        /// <summary>目前選擇的道具能不能用（有沒有、需不需要）。</summary>
        public bool CanUseSelected(out string reason)
        {
            var slot = Selected;
            if (slot == null || slot.item == null) { reason = "沒有道具"; return false; }
            if (slot.count <= 0) { reason = $"{slot.item.displayName} 用完了"; return false; }
            if (_receiver != null && slot.item.healAmount > 0f && _receiver.Health + _healRemaining >= _receiver.MaxHealth - 0.5f)
            {
                reason = "體力已經是滿的";
                return false;
            }
            reason = string.Empty;
            return true;
        }

        public void NotifyUseFailed(string reason) => OnUseFailed?.Invoke(reason);

        /// <summary>消耗目前選擇的道具一個（使用動作開始時呼叫）。</summary>
        public ItemSO ConsumeSelected()
        {
            var slot = Selected;
            if (slot == null || slot.item == null || slot.count <= 0) return null;
            slot.count--;
            OnChanged?.Invoke();
            return slot.item;
        }

        /// <summary>道具生效（喝下去的那一刻）。</summary>
        public void ApplyEffect(ItemSO item)
        {
            if (item == null) return;
            if (item.healAmount > 0f && _receiver != null)
            {
                if (item.healDuration <= 0f) _receiver.Heal(item.healAmount);
                else
                {
                    // 多瓶疊加：剩餘量相加，速度取較快者
                    _healRemaining += item.healAmount;
                    _healRate = Mathf.Max(_healRate, item.healAmount / item.healDuration);
                    if (_healRemaining <= item.healAmount) _healRate = item.healAmount / item.healDuration;
                }
            }
            OnItemEffect?.Invoke(item);
            Debug.Log($"<color=#8fd18f>[Item]</color> 使用 {item.displayName}（回復 {item.healAmount:F0}），剩 {Selected?.count ?? 0}");
        }

        /// <summary>編輯器設定用：覆寫道具欄內容。</summary>
        public void SetSlots(IEnumerable<(ItemSO item, int count)> items)
        {
            slots.Clear();
            foreach (var (item, count) in items) slots.Add(new Slot { item = item, count = count });
            selectedIndex = 0;
        }
    }
}
