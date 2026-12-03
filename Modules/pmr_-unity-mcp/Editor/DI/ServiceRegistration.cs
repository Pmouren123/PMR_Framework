// Copyright (C) PMR. Licensed under MIT.

using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Services;
using PMR.UnityMCP.Editor.Services.UnityLogs;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.State;
using PMR.UnityMCP.Editor.Threading;
using PMR.UnityMCP.Editor.Tools;

namespace PMR.UnityMCP.Editor.DI
{
    internal static class ServiceRegistration
    {
        public static ServiceCollection RegisterServices(this ServiceCollection services)
        {
            // Core Infrastructure (Singletons)
            services.AddSingleton<IApplicationPaths, ApplicationPaths>();
            services.AddSingleton<IEditorStateService, EditorStateService>();
            services.AddSingleton<IEditorContextBuilder, EditorContextBuilder>();
            services.AddSingleton<ISettingsController, SettingsController>();
            services.AddSingleton<IEditorThreadHelper, EditorThreadHelper>();

            // Services (Singletons)
            services.AddSingleton<ICompilationService, CompilationService>();
            services.AddSingleton<UnityLogsRepository, UnityLogsRepository>();
            services.AddSingleton<FunctionInvokerController, FunctionInvokerController>();

            // MCP Server (Singleton)
            services.AddSingleton<MCPServerService, MCPServerService>();

            // State (Scoped)
            services.AddScoped<IStateController, StateController>();

            return services;
        }
    }
}
