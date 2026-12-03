// Copyright (C) PMR. Licensed under MIT.

using System;
using System.IO;
using System.Threading.Tasks;
using PMR.Editor;
using PMR.UnityMCP.Editor.Services;
using UnityEditor;
using UnityEngine;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    // PMR owns module sources and version discovery. Installation is available
    // only in the unified PMR package manager, never in this MCP status adapter.
    internal static class PMRUnityMCPUpdateChecker
    {
        private const string ModuleId = "PMR.UnityMCP";
        private const string PrefsPrefix = "PMR.MCP.UpdateChecker.Module";
        private const double AutoCheckIntervalHours = 6d;
        private static bool _stateLoaded;
        private static bool _isChecking;
        private static string _statusMessage;
        private static string _latestVersion;
        private static string _sourceUrl;
        private static string _currentVersion;
        public static event Action StateChanged;

        public static UpdateStateSnapshot CurrentState
        {
            get
            {
                EnsureStateLoaded();
                var hasUpdate = !string.IsNullOrEmpty(_latestVersion);
                return new UpdateStateSnapshot(_currentVersion ?? PackageVersionUtility.CurrentVersion,
                    hasUpdate ? _latestVersion : string.Empty, hasUpdate ? _sourceUrl : string.Empty,
                    string.IsNullOrEmpty(_sourceUrl) ? "PMR 模块来源未配置" : "PMR 模块 Git：" + _sourceUrl,
                    _statusMessage, hasUpdate, _isChecking, false, false, _isChecking ? 0.25f : 0f);
            }
        }

        public static void MaybeCheckForUpdatesInBackground()
        {
            if (Application.isBatchMode) return;
            EnsureStateLoaded();
            var ticksText = EditorPrefs.GetString(BuildPrefsKey("LastCheckUtcTicks"), string.Empty);
            var previousSource = EditorPrefs.GetString(BuildPrefsKey("Source"), string.Empty);
            if (string.Equals(previousSource, _sourceUrl, StringComparison.Ordinal) &&
                long.TryParse(ticksText, out var ticks) && ticks > 0 && ticks <= DateTime.UtcNow.Ticks &&
                DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) < TimeSpan.FromHours(AutoCheckIntervalHours))
                return;
            _ = CheckForUpdatesAsync(false);
        }

        [MenuItem(MCPEditorMenu.CheckUpdates, false, 51)]
        public static async void CheckForUpdates() => await CheckForUpdatesAsync(true);

        public static void UpdateToLatestFromWindow()
        {
            // This action never downloads or imports a module. PMR owns the
            // explicit source selection and overwrite confirmation workflow.
            EditorWindow.GetWindow<PMR_ModulePackageManagerWindow>();
        }

        private static async Task CheckForUpdatesAsync(bool interactive)
        {
            if (Application.isBatchMode || _isChecking) return;
            EnsureStateLoaded();
            _isChecking = true;
            _statusMessage = "正在通过 PMR 包管理器检查模块更新……";
            NotifyStateChanged();
            try
            {
                var localModule = ResolveLocalModule();
                _currentVersion = localModule.Version;
                _sourceUrl = localModule.GitPath;
                if (string.IsNullOrWhiteSpace(_sourceUrl))
                    throw new InvalidOperationException("PMR.UnityMCP 模块没有配置 Git 来源。请检查模块声明。");
                EditorPrefs.SetString(BuildPrefsKey("LastCheckUtcTicks"), DateTime.UtcNow.Ticks.ToString());
                EditorPrefs.SetString(BuildPrefsKey("Source"), _sourceUrl);
                // PMR prepares the cache on main, fetches Git off-thread, then
                // reads remote module metadata back on the editor context.
                var result = await PMR_ModulePackageUpdater.CheckAsync(localModule);
                if (!result.Succeeded)
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Error)
                        ? "PMR 模块更新检查失败。" : result.Error);
                _latestVersion = result.UpdateAvailable ? result.RemoteVersion : string.Empty;
                EditorPrefs.SetString(BuildPrefsKey("LatestVersion"), _latestVersion ?? string.Empty);
                EditorPrefs.SetString(BuildPrefsKey("LocalVersion"), _currentVersion ?? string.Empty);
                _statusMessage = result.UpdateAvailable
                    ? $"PMR 来源发现新版本 {result.RemoteVersion}。"
                    : $"PMR 检查完成：当前 {result.LocalVersion}，远端 {result.RemoteVersion}。";
                if (interactive)
                {
                    var message = $"当前版本：{result.LocalVersion}\n远端版本：{result.RemoteVersion}\n\nPMR 模块来源：{result.GitUrl}";
                    if (result.UpdateAvailable)
                    {
                        if (EditorUtility.DisplayDialog("PMR MCP", message, "打开 PMR 包管理器", "关闭"))
                            UpdateToLatestFromWindow();
                    }
                    else EditorUtility.DisplayDialog("PMR MCP", message, "确定");
                }
            }
            catch (Exception ex)
            {
                _latestVersion = string.Empty;
                EditorPrefs.DeleteKey(BuildPrefsKey("LatestVersion"));
                _statusMessage = $"PMR 更新检查失败：{ex.Message}";
                if (interactive) EditorUtility.DisplayDialog("PMR MCP", _statusMessage, "确定");
            }
            finally
            {
                _isChecking = false;
                NotifyStateChanged();
            }
        }

        internal static PMR_ModulePackageInfo ResolveLocalModule()
        {
            var installedRoot = PackageVersionUtility.GetInstallRoot();
            PMR_ModulePackageInfo match = null;
            foreach (var module in PMR_ModulePackageReader.ReadLocalPackages())
            {
                if (module == null || !string.Equals(module.ModuleId, ModuleId, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(installedRoot) && !SamePath(module.WorkspacePath, installedRoot)) continue;
                if (match != null) throw new InvalidOperationException("找到多个 PMR.UnityMCP 模块，无法确定更新目标。");
                match = module;
            }
            return match ?? throw new InvalidOperationException("PMR 包管理器未找到当前 PMR.UnityMCP 模块声明。");
        }

        private static bool SamePath(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            return string.Equals(Path.GetFullPath(Path.Combine(projectRoot, left)).TrimEnd('/', '\\'),
                Path.GetFullPath(Path.Combine(projectRoot, right)).TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase);
        }

        private static void EnsureStateLoaded()
        {
            if (_stateLoaded) return;
            _stateLoaded = true;
            try
            {
                var module = ResolveLocalModule();
                _currentVersion = module.Version;
                _sourceUrl = module.GitPath;
                if (string.Equals(EditorPrefs.GetString(BuildPrefsKey("Source"), string.Empty), _sourceUrl, StringComparison.Ordinal) &&
                    string.Equals(EditorPrefs.GetString(BuildPrefsKey("LocalVersion"), string.Empty), _currentVersion, StringComparison.Ordinal))
                    _latestVersion = EditorPrefs.GetString(BuildPrefsKey("LatestVersion"), string.Empty);
            }
            catch (Exception ex) { _statusMessage = ex.Message; }
        }

        private static string BuildPrefsKey(string suffix) => PrefsPrefix + "." + Hash128.Compute(Application.dataPath) + "." + suffix;
        private static void NotifyStateChanged() => StateChanged?.Invoke();

        public sealed class UpdateStateSnapshot
        {
            public readonly string CurrentVersion;
            public readonly string LatestVersion;
            public readonly string LatestReleaseUrl;
            public readonly string InstallDescription;
            public readonly string StatusMessage;
            public readonly bool HasUpdateAvailable;
            public readonly bool IsChecking;
            public readonly bool IsUpdating;
            public readonly bool UpdateStarted;
            public readonly float Progress;

            public UpdateStateSnapshot(
                string currentVersion,
                string latestVersion,
                string latestReleaseUrl,
                string installDescription,
                string statusMessage,
                bool hasUpdateAvailable,
                bool isChecking,
                bool isUpdating,
                bool updateStarted,
                float progress)
            {
                CurrentVersion = currentVersion;
                LatestVersion = latestVersion;
                LatestReleaseUrl = latestReleaseUrl;
                InstallDescription = installDescription;
                StatusMessage = statusMessage;
                HasUpdateAvailable = hasUpdateAvailable;
                IsChecking = isChecking;
                IsUpdating = isUpdating;
                UpdateStarted = updateStarted;
                Progress = progress;
            }
        }

    }
}
