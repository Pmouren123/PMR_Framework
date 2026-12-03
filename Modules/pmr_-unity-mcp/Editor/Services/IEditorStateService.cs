// Copyright (C) PMR. Licensed under MIT.

namespace PMR.UnityMCP.Editor.Services
{
    internal interface IEditorStateService
    {
        bool IsPlayingOrWillChangePlaymode { get; }
        bool IsCompiling { get; }
    }
}
