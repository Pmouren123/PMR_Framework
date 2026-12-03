// Copyright (C) PMR. Licensed under MIT.

using UnityEditor;

namespace PMR.UnityMCP.Editor.Services
{
    internal class EditorStateService : IEditorStateService
    {
        public bool IsPlayingOrWillChangePlaymode =>
            EditorApplication.isPlayingOrWillChangePlaymode;

        public bool IsCompiling => EditorApplication.isCompiling;
    }
}
