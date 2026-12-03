// Copyright (C) PMR. Licensed under MIT.
using System;

namespace PMR.UnityMCP.Editor.Tools
{
    /// <summary>
    /// Marks a tool that may run on the HTTP worker thread.
    /// The method must not call Unity editor or runtime APIs.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class HttpThreadSafeToolAttribute : Attribute { }
}
