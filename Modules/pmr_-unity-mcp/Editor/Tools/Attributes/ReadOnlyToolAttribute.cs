// Copyright (C) PMR. Licensed under MIT.
using System;

namespace PMR.UnityMCP.Editor.Tools
{
    /// <summary>
    /// Marks a tool function as read-only.
    /// Functions with this attribute do not modify the scene or project.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class ReadOnlyToolAttribute : Attribute { }
}
