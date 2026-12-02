using System;
using System.Collections.Generic;

namespace MH.Core
{
    /// <summary>
    /// 泛型狀態機。
    /// - 在 Tick / Enter 期間呼叫 ChangeState 會「延遲到本次 Tick 結束」才切換，避免 Exit/Enter 重入。
    /// - 允許自我轉換（例如連續翻滾 DodgeRoll → DodgeRoll）。
    /// </summary>
    public class StateMachine<TId, TState>
        where TId : struct, Enum
        where TState : class, IState
    {
        const int MaxChainedTransitionsPerFrame = 8;

        readonly Dictionary<TId, TState> _states = new();

        bool _isBusy;
        bool _hasPending;
        TId _pendingId;

        public TState Current { get; private set; }
        public TId CurrentId { get; private set; }
        public TId PreviousId { get; private set; }
        public bool IsRunning => Current != null;

        /// <summary>(from, to)。在新狀態 Enter 之後觸發。</summary>
        public event Action<TId, TId> OnStateChanged;

        public void Register(TId id, TState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (_states.ContainsKey(id))
                throw new InvalidOperationException($"State {id} already registered.");
            _states.Add(id, state);
        }

        public TState GetState(TId id)
        {
            if (!_states.TryGetValue(id, out var state))
                throw new KeyNotFoundException($"State {id} is not registered.");
            return state;
        }

        public T GetState<T>(TId id) where T : class, TState => GetState(id) as T;

        public void Start(TId initial)
        {
            if (IsRunning) throw new InvalidOperationException("StateMachine already started.");
            var state = GetState(initial);

            _isBusy = true;
            CurrentId = initial;
            PreviousId = initial;
            Current = state;
            Current.Enter();
            _isBusy = false;

            OnStateChanged?.Invoke(initial, initial);
            FlushPending();
        }

        public void ChangeState(TId id)
        {
            if (_isBusy)
            {
                // 同一幀內多次請求，以最後一次為準
                _pendingId = id;
                _hasPending = true;
                return;
            }

            DoChange(id);
            FlushPending();
        }

        public void Tick(float dt)
        {
            if (Current == null) return;
            _isBusy = true;
            try { Current.Tick(dt); }
            finally { _isBusy = false; }
            FlushPending();
        }

        public void FixedTick(float dt)
        {
            if (Current == null) return;
            _isBusy = true;
            try { Current.FixedTick(dt); }
            finally { _isBusy = false; }
            FlushPending();
        }

        void FlushPending()
        {
            int guard = 0;
            while (_hasPending)
            {
                if (++guard > MaxChainedTransitionsPerFrame)
                {
                    _hasPending = false;
                    UnityEngine.Debug.LogError($"[StateMachine] 單幀轉換超過 {MaxChainedTransitionsPerFrame} 次，可能有轉換迴圈（最後請求：{_pendingId}）。");
                    return;
                }

                _hasPending = false;
                DoChange(_pendingId);
            }
        }

        void DoChange(TId id)
        {
            var next = GetState(id);
            var from = CurrentId;

            _isBusy = true;
            try
            {
                Current?.Exit();
                PreviousId = from;
                CurrentId = id;
                Current = next;
                Current.Enter();
            }
            finally { _isBusy = false; }

            OnStateChanged?.Invoke(from, id);
        }
    }
}
