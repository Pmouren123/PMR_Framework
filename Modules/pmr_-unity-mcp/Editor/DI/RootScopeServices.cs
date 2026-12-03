// Copyright (C) PMR. Licensed under MIT.

using System;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.Services.UnityLogs;
using UnityEditor;
using UnityEngine;

namespace PMR.UnityMCP.Editor.DI
{
    [InitializeOnLoad]
    internal static class RootScopeServices
    {
        private static ServiceProvider _serviceProvider;

        public static IServiceProvider Services => _serviceProvider;

        static RootScopeServices()
        {
            if (Application.isBatchMode)
            {
                PluginDebugLogger.Log("[PMR] Root services skipped in Unity batch mode process.");
                return;
            }

            Initialize();
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        private static void Initialize()
        {
            try
            {
                var services = new ServiceCollection();
                services.RegisterServices();
                _serviceProvider = services.BuildServiceProvider();
                PluginDebugLogger.Log("[PMR] Root services initialized.");

                var unityLogsRepository =
                    _serviceProvider.GetService(typeof(UnityLogsRepository)) as UnityLogsRepository;
                unityLogsRepository?.StartListening();

                var settings = _serviceProvider.GetService(typeof(ISettingsController)) as ISettingsController;
                if (settings?.MCPServerEnabled == true &&
                    !MCPServerDomainReloadHandler.IsPendingPostReloadRestart())
                {
                    // Cold-start path only. During a domain reload, OnAfterReload owns the restart
                    // so the previous AppDomain's listener has time to release the port.
                    var mcpServer = _serviceProvider.GetService(typeof(MCPServerService)) as MCPServerService;
                    if (mcpServer != null)
                    {
                        _ = mcpServer.StartAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[PMR] Failed to initialize root services: {ex}");
            }
        }

        private static void OnBeforeAssemblyReload()
        {
            try
            {
                MCPServerDomainReloadHandler.PrepareForReload(_serviceProvider);
                _serviceProvider?.Dispose();
                _serviceProvider = null;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[PMR] Error disposing root services: {ex}");
            }
        }
    }
}
