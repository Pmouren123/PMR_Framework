// Copyright (C) PMR. Licensed under MIT.
using System.Collections.Generic;

namespace PMR.UnityMCP.Editor.Api.Models
{
    internal class ToolCallDto
    {
        public string id;
        public string type = "function";
        public ToolCallFunctionDto function;
    }

    internal class ToolCallFunctionDto
    {
        public string name;
        public string arguments; // JSON string
    }
}
