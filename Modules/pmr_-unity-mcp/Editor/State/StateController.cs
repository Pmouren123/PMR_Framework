// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;

namespace PMR.UnityMCP.Editor.State
{
    internal class StateController : IStateController
    {
        private readonly Stack<PMRState> _stateHistory = new Stack<PMRState>();
        private PMRState _currentState = PMRState.Initialized;

        public PMRState CurrentState => _currentState;
        public bool IsInitialized => _currentState == PMRState.Initialized;

        public event Action<PMRState> OnStateChanged;
        public event Action OnCancelRequested;

        public void SetState(PMRState state)
        {
            if (_currentState == state) return;

            _stateHistory.Push(_currentState);
            _currentState = state;
            OnStateChanged?.Invoke(state);
        }

        public void ReturnToPreviousState()
        {
            _currentState = _stateHistory.Count > 0
                ? _stateHistory.Pop()
                : PMRState.Initialized;

            OnStateChanged?.Invoke(_currentState);
        }

        public void ClearState()
        {
            _stateHistory.Clear();
            _currentState = PMRState.Initialized;
            OnStateChanged?.Invoke(_currentState);
        }

        public void RequestCancel()
        {
            OnCancelRequested?.Invoke();
            ReturnToPreviousState();
        }
    }
}
