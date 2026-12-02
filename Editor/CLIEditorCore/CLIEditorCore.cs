using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using PMR_Command;

namespace PMR.Editor
{
    /// <summary>Shared Editor CLI session, optionally attached to the framework-owned runtime core.</summary>
    public sealed class CLIEditorCore : IDisposable
    {
        public static CLIEditorCore Shared { get; } = new CLIEditorCore();
        static CLIEditorCore() => AssemblyReloadEvents.beforeAssemblyReload += Shared.Dispose;
        private readonly IReadOnlyList<CliCommandInfo> editorCommands;
        private CLIRunTimeCore attached;
        private string activeScene;
        private bool wasPlaying;
        public PMR_CliSession Session { get; private set; }
        public bool RuntimeReady => attached != null && !attached.IsDisposed;

        public CLIEditorCore()
        {
            editorCommands = EditorCommandCatalog.Discover();
        }

        public CliExecutionResult Execute(PMR_BaseSystem host, ICommand command, Action invoke)
        {
            Refresh();
            if (!RuntimeReady) return new CliExecutionResult { Code = "RUNTIME_UNAVAILABLE", Message = "请进入 Play Mode 并等待框架就绪。", Completed = true };
            // Clicking Execute in the developer System panel explicitly authorizes that editor operation.
            Session.SetAuthorityEnabled(true);
            return Session.DispatchHosted(host, command, invoke);
        }

        public bool Refresh()
        {
            var core = Application.isPlaying ? PMR_Framework.Instance?.CLI : null;
            if (core?.IsDisposed == true) core = null;
            string scene = SceneManager.GetActiveScene().name;
            bool changed = !ReferenceEquals(core, attached) || activeScene != scene || wasPlaying != Application.isPlaying || Session == null || Session.IsDisposed;
            if (!ReferenceEquals(core, attached) || Session == null || Session.IsDisposed)
            {
                Session?.Dispose();
                attached = core;
                Session = core != null ? core.CreateSession(isAuthority: () => Application.isPlaying) :
                    new PMR_CliSession(() => Array.Empty<PMR_BaseSystem>(), () => false, _ => false, new CliCommandInvoker());
                Session.SetLocalCommands(editorCommands);
                Session.ResolveLocalArguments = EditorCommandPathMappingStore.ResolveArguments;
            }
            else if (activeScene != scene || wasPlaying != Application.isPlaying) Session.Reset();
            activeScene = scene;
            wasPlaying = Application.isPlaying;
            return changed;
        }

        public IReadOnlyList<CliCommandInfo> GetCatalog()
        {
            var commands = Session != null ? Session.GetAvailableCommands() : editorCommands;
            return commands.OrderBy(info => info.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public void Dispose()
        {
            Session?.Dispose();
            Session = null;
            attached = null;
        }
    }
}
