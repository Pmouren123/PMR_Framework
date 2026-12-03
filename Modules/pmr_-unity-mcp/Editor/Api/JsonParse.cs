// Copyright (C) PMR. Licensed under MIT.
using System.Collections.Generic;
using PMR.UnityMCP.Editor.MCP.Server;

namespace PMR.UnityMCP.Editor.Api
{
    internal static class JsonParse
    {
        public static string Serialize(object obj)
        {
            return SimpleJsonHelper.Serialize(obj, ignoreNullMembers: true);
        }

        internal static Dictionary<string, object> ParseJsonObject(string json, int start, out int end)
        {
            end = json?.Length ?? 0;
            if (string.IsNullOrEmpty(json)) return null;
            try { return SimpleJsonHelper.Deserialize(json.Substring(start)) as Dictionary<string, object>; }
            catch { return null; }
        }
    }
}
