using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using PMR_Command;

namespace PMR.Editor
{
    /// <summary>Editor adapter for the framework-owned runtime CLI; never constructs a runtime core.</summary>
    public sealed class CLIEditorCore : IDisposable
    {
        public static CLIEditorCore Shared { get; } = new CLIEditorCore();
        static CLIEditorCore() => AssemblyReloadEvents.beforeAssemblyReload += Shared.Dispose;
        private CLIRunTimeCore attached;
        private string activeScene;
        public PMR_CliSession Session { get; private set; }

        public CliExecutionResult Execute(PMR_BaseSystem host, ICommand command, Action invoke)
        {
            Refresh();
            if (Session == null) return new CliExecutionResult { Code = "RUNTIME_UNAVAILABLE", Message = "请进入 Play Mode。", Completed = true };
            // Clicking Execute in the developer System panel explicitly authorizes that editor operation.
            Session.SetAuthorityEnabled(true);
            return Session.DispatchHosted(host, command, invoke);
        }

        public bool Refresh()
        {
            var core = Application.isPlaying ? PMR_Framework.Instance?.CLI : null;
            string scene = SceneManager.GetActiveScene().name;
            bool changed = !ReferenceEquals(core, attached) || activeScene != scene;
            if (!ReferenceEquals(core, attached))
            {
                Session?.Dispose();
                attached = core;
                Session = core?.CreateSession(isAuthority: () => Application.isPlaying);
            }
            else if (activeScene != scene) Session?.Reset();
            activeScene = scene;
            return changed;
        }

        public IReadOnlyList<CliCommandInfo> GetCatalog()
        {
            return Session?.GetAvailableCommands().OrderBy(info => info.Name, StringComparer.OrdinalIgnoreCase).ToArray()
                ?? Array.Empty<CliCommandInfo>();
        }

        public void Dispose()
        {
            Session?.Dispose();
            Session = null;
            attached = null;
        }
    }
}
