// Copyright (C) PMR. Licensed under MIT.
using System;

namespace PMR.UnityMCP.Editor.Tools
{
    /// <summary>
    /// Marks a tool function as modifying the scene.
    /// These functions should use Undo-safe operations.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class SceneEditingToolAttribute : Attribute { }
}
