// Copyright (C) PMR. Licensed under MIT.
using System;

namespace PMR.UnityMCP.Editor.Tools
{
    [AttributeUsage(AttributeTargets.Parameter)]
    public class ToolParamAttribute : Attribute
    {
        public string Description { get; }
        public bool Required { get; set; } = true;
        public string DefaultValue { get; set; }

        public ToolParamAttribute(string description)
        {
            Description = description;
        }
    }
}
