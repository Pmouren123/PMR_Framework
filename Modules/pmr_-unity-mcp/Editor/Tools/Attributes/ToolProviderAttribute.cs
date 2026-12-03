// Copyright (C) PMR. Licensed under MIT.
using System;

namespace PMR.UnityMCP.Editor.Tools
{
    [AttributeUsage(AttributeTargets.Class)]
    public class ToolProviderAttribute : Attribute
    {
        public string Category { get; }

        public ToolProviderAttribute(string category = null)
        {
            Category = category;
        }
    }
}
