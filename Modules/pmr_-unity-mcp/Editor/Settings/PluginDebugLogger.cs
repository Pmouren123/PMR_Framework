// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.Threading;
using PMR.UnityMCP.Editor.DI;
using UnityEditor;
using UnityEngine;

namespace PMR.UnityMCP.Editor.Settings
{
    [InitializeOnLoad]
    internal static class PluginDebugLogger
    {
        private const int Capacity = 512;
        private readonly static object Gate = new object();
        private readonly static Queue<string> Pending = new Queue<string>();
        private readonly static int EditorThreadId;
        private static volatile bool _enabled;
        private static bool _stopping;
        [ThreadStatic] private static bool _emitting;

        static PluginDebugLogger()
        {
            EditorThreadId = Thread.CurrentThread.ManagedThreadId;
            EditorApplication.update += Drain;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
        }

        public static void Log(string message)
        {
            if (_emitting || string.IsNullOrEmpty(message) || !IsEnabled) return;
            lock (Gate)
            {
                if (_stopping) return;
                if (Pending.Count == Capacity) Pending.Dequeue();
                Pending.Enqueue(message);
            }
        }

        public static bool IsEnabled
        {
            get
            {
                // Never initialize/access the DI service provider from an HTTP worker.
                if (Thread.CurrentThread.ManagedThreadId == EditorThreadId) RefreshEnabled();
                return _enabled;
            }
        }

        private static void RefreshEnabled()
        {
            lock (Gate) { if (_stopping) { _enabled = false; return; } }
            try
            {
                var settings = RootScopeServices.Services?.GetService(typeof(ISettingsController)) as ISettingsController;
                _enabled = settings?.PluginDebugLoggingEnabled == true;
            }
            catch { _enabled = false; }
        }

        private static void Drain()
        {
            RefreshEnabled();
            for (var i = 0; i < 64; i++)
            {
                string message;
                lock (Gate)
                {
                    if (_stopping || !_enabled) { Pending.Clear(); return; }
                    if (Pending.Count == 0) return;
                    message = Pending.Dequeue();
                }
                try { _emitting = true; Debug.Log(message); }
                catch { /* Logging failures must not recursively log or break editor updates. */ }
                finally { _emitting = false; }
            }
        }

        private static void Stop()
        {
            lock (Gate) { _stopping = true; _enabled = false; Pending.Clear(); }
            EditorApplication.update -= Drain;
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            EditorApplication.quitting -= Stop;
        }
    }
}
