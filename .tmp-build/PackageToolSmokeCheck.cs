using System;
using System.Collections.Generic;
using System.Reflection;
using PMR.Editor;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Tools;
using UnityEngine;

namespace PMR.UnityMCP.Editor.Tests
{
    public static class PackageToolSmokeCheck
    {
        public static void Run()
        {
            ToolRegistry.InvalidateCache();
            var method = ToolRegistry.GetMethod("pmr_package");
            Require(method != null, "Reflection registry discovers pmr_package");
            Require(ToolRegistry.IsSceneEditing(method) && !ToolRegistry.IsReadOnly(method), "Package tool is a mutation tool");
            var definition = ToolSchemaBuilder.BuildFromMethod("pmr_package", method);
            var schema = definition.function.parameters;
            Require(schema.properties.ContainsKey("git_url") && schema.properties.ContainsKey("workspace_path"), "Snake-case parameters are exported");
            Require(schema.properties["confirm"].type == "boolean" && schema.properties["overwrite"].type == "boolean", "Confirmation parameters are booleans");
            Require(schema.required.Count == 0, "All parameters have defaults");
            Require(MCPToolExportPolicy.IsToolAllowed("pmr_package", MCPToolExportProfile.Core, false, null, false, null), "Default core exposes package tool");
            Require(MCPToolExportPolicy.IsToolAllowed("pmr_package", MCPToolExportProfile.Full, false, null, false, null), "Default full exposes package tool");
            Require(!MCPToolExportPolicy.IsToolAllowed("pmr_package", MCPToolExportProfile.Core, true, new string[0], false, null), "Custom exposure remains authoritative");
            var parameters = method.GetParameters();
            var args = new object[parameters.Length];
            for (int i = 0; i < args.Length; i++) args[i] = parameters[i].DefaultValue;
            Require((bool)args[4] == false && (bool)args[5] == false, "Mutation flags default to false");
            var status = Call(method, args);
            Require(status.ok && status.action == "status" && status.supportedActions.Contains("update_framework") && status.supportedActions.Contains("update"), "Default call returns package status and update actions");
            args[0] = "list"; args[2] = "local";
            Require(Call(method, args).ok, "Local inventory works through tool");
            args[0] = "update_framework";
            var preview = Call(method, args);
            Require(!preview.ok && preview.code == "confirmation_required" && preview.requiresConfirmation && !preview.refreshQueued, "Framework preflight does not mutate");
            args[4] = true;
            var overwrite = Call(method, args);
            Require(!overwrite.ok && overwrite.code == "overwrite_required" && overwrite.requiresOverwrite && !overwrite.refreshQueued, "Confirmed update still requires overwrite");
            Debug.Log("PMR_PACKAGE_MCP_SMOKE_PASS");
        }
        private static PMR_ModulePackageAIResponse Call(MethodInfo method, object[] args)
            => JsonUtility.FromJson<PMR_ModulePackageAIResponse>((string)method.Invoke(null, args));
        private static void Require(bool value, string message)
        {
            if (!value) throw new Exception("PMR package smoke failed: " + message);
            Debug.Log("PMR package smoke: " + message);
        }
    }
}
