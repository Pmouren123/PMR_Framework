// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Threading.Tasks;
using UnityEditor;

namespace PMR.UnityMCP.Editor.Tools.Helpers
{
    /// <summary>
    /// Wait for the editor to finish compiling and importing before running a tool.
    /// Tools that depend on the latest assemblies / asset state — most notably
    /// <c>execute_code</c> after an external file edit — should call
    /// <see cref="RefreshAndWaitForReady"/> first so agents don't have to chain
    /// <c>request_recompile</c> manually every time.
    /// </summary>
    internal static class EditorReadyHelper
    {
        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

        public static async Task RefreshAndWaitForReady()
        {
            await YieldToEditor();

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                await WaitForEditorReadyAsync(DefaultTimeout);
                return;
            }

            AssetDatabase.Refresh();

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                await WaitForEditorReadyAsync(DefaultTimeout);
        }

        public static Task WaitOneEditorFrame()
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            EditorApplication.delayCall += () => tcs.TrySetResult(true);
            EditorApplication.QueuePlayerLoopUpdate();
            return tcs.Task;
        }

        // Import callers only need to unwind reflection before Refresh. delayCall can be
        // starved while an unfocused editor still services UnitySynchronizationContext.
        // Keep WaitOneEditorFrame for callers that really require another editor frame.
        public static async Task YieldToEditor() => await Task.Yield();

        public static Task WaitForEditorReadyAsync(TimeSpan timeout)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var start = DateTime.UtcNow;

            void Tick()
            {
                if (tcs.Task.IsCompleted)
                {
                    EditorApplication.update -= Tick;
                    return;
                }

                if ((DateTime.UtcNow - start) > timeout)
                {
                    EditorApplication.update -= Tick;
                    tcs.TrySetException(new TimeoutException("Editor still busy after timeout"));
                    return;
                }

                if (!EditorApplication.isCompiling && !EditorApplication.isUpdating)
                {
                    EditorApplication.update -= Tick;
                    tcs.TrySetResult(true);
                }
            }

            EditorApplication.update += Tick;
            EditorApplication.QueuePlayerLoopUpdate();
            return tcs.Task;
        }
    }
}
