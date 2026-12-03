// Copyright (C) PMR. Licensed under MIT.

using System;
using PMR.UnityMCP.Editor.MCP.Server;
using UnityEngine;

namespace PMR.UnityMCP.Editor.Tools.Helpers
{
    internal static class ToolResultFormatter
    {
        public static string Error(string code, object data = null)
        {
            try
            {
                return SimpleJsonHelper.Serialize(Response.Error(code, data));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PMR] Failed to serialize tool error response: {ex.Message}");
                return SimpleJsonHelper.Serialize(Response.Error(code, new { serialization_error = ex.Message }));
            }
        }

        public static string ErrorMessage(string code, string message)
        {
            return Error(code, new { message });
        }

        public static string Exception(Exception ex)
        {
            return Error("TOOL_EXCEPTION", new { message = ex?.Message ?? "Unknown exception" });
        }

        public static bool IsError(string result)
        {
            if (string.IsNullOrEmpty(result))
                return false;

            try
            {
                var obj = SimpleJsonHelper.DeserializeObject(result);
                if (obj.TryGetValue("success", out var successToken) && successToken is bool success)
                    return !success;

                // PMR package tools retain the framework package-ai response contract.
                return obj.TryGetValue("protocol", out var protocol) &&
                    protocol as string == PMR.Editor.PMR_ModulePackageAI.Protocol &&
                    obj.TryGetValue("ok", out var okToken) && okToken is bool ok && !ok;
            }
            catch
            {
                return false;
            }
        }
    }
}
