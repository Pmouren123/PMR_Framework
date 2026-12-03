// Copyright (C) PMR. Licensed under MIT.

using System;

namespace PMR.UnityMCP.Editor.State
{
    internal interface IStateController
    {
        PMRState CurrentState { get; }
        event Action<PMRState> OnStateChanged;
        event Action OnCancelRequested;

        void SetState(PMRState state);
        void ReturnToPreviousState();
        void ClearState();
        void RequestCancel();
        bool IsInitialized { get; }
    }
}
