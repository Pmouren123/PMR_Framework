using System;
using System.Collections.Generic;
using System.IO;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_ModulePackageAIRequest
    {
        public string protocol;
        public string action;
        public string scope;
        public string query;
        public string id;
        public string source;
        public string path;
        public string gitUrl;
        public string workspacePath;
        public bool confirm;
        public bool overwrite;
        public bool pretty;
    }

    [Serializable]
    public sealed class PMR_ModulePackageAIResponse
    {
        public string protocol = PMR_ModulePackageAI.Protocol;
        public string protocolVersion = PMR_ModulePackageAI.ProtocolVersion;
        public string action;
        public bool ok;
        public string code;
        public string message;
        public bool requiresConfirmation;
        public bool requiresOverwrite;
        public bool refreshQueued;
        public string catalogPath;
        public int officialCount;
        public int localCount;
        public int customCount;
        public List<string> supportedActions = new List<string>();
        public List<PMR_ModulePackageAIItem> packages = new List<PMR_ModulePackageAIItem>();
        public List<string> importedWorkspacePaths = new List<string>();
        public List<string> conflictingWorkspacePaths = new List<string>();
    }

    [Serializable]
    public sealed class PMR_ModulePackageAIItem
    {
        public string id;
        public string moduleId;
        public string registryId;
        public string packageName;
        public string displayName;
        public string version;
        public string frameworkVersion;
        public string minUnityVersion;
        public string unityCompatibility;
        public string unityCompatibilityMessage;
        public string summary;
        public string description;
        public string category;
        public string ownership;
        public string acquisition;
        public string configPath;
        public string workspacePath;
        public string assetPath;
        public string gitUrl;
        public string remoteVersion;
        public string remoteMinUnityVersion;
        public string remoteUnityCompatibility;
        public bool updateAvailable;
        public string updateStatus;
        public string sourceId;
        public bool enabled;
        public bool installed;
        public bool removable;
        public bool hasCode;
        public bool hasAsset;
    }

    /// <summary>Structured, confirmation-gated bridge for AI package manager operations.</summary>
    public static class PMR_ModulePackageAI
    {
        public const string Protocol = "com.pmr.framework.package-ai";
        public const string ProtocolVersion = "1.5.0";

        private const string ScopeAll = "all";
        private const string ScopeOfficial = "official";
        private const string ScopeLocal = "local";
        private const string ScopeCustom = "custom";

        private static readonly string[] Actions =
        {
            "status", "list", "get", "sync", "download", "install", "import", "check_updates", "update",
            "update_framework", "uninstall"
        };

        public static string Execute(string requestJson)
        {
            PMR_ModulePackageAIRequest request;
            try
            {
                if (string.IsNullOrWhiteSpace(requestJson))
                    return Serialize(Error(string.Empty, "invalid_request", "Request JSON is empty."), false);

                request = JsonUtility.FromJson<PMR_ModulePackageAIRequest>(requestJson);
                if (request == null)
                    return Serialize(Error(string.Empty, "invalid_request", "Request JSON is invalid."), false);
            }
            catch (Exception exception)
            {
                return Serialize(Error(string.Empty, "invalid_json", exception.Message), false);
            }

            string action = Normalize(request.action);
            try
            {
                if (!string.IsNullOrWhiteSpace(request.protocol) &&
                    !string.Equals(request.protocol, Protocol, StringComparison.OrdinalIgnoreCase))
                {
                    return Serialize(Error(action, "unsupported_protocol",
                        "Expected protocol '" + Protocol + "'."), request.pretty);
                }

                PMR_ModulePackageAIResponse response;
                switch (action)
                {
                    case "status":
                        response = Status();
                        break;
                    case "list":
                        response = ListPackages(request);
                        break;
                    case "get":
                        response = GetPackage(request);
                        break;
                    case "sync":
                        response = Sync(request);
                        break;
                    case "download":
                    case "install":
                        response = Install(request, action);
                        break;
                    case "import":
                        response = Import(request);
                        break;
                    case "check_updates":
                        response = CheckUpdates(request);
                        break;
                    case "update":
                        response = Update(request);
                        break;
                    case "update_framework":
                        response = UpdateFramework(request);
                        break;
                    case "uninstall":
                        response = Uninstall(request);
                        break;
                    default:
                        response = Error(action, "unsupported_action",
                            "Supported actions: " + string.Join(", ", Actions) + ".");
                        break;
                }

                return Serialize(response, request.pretty);
            }
            catch (Exception exception)
            {
                return Serialize(Error(action, "operation_failed", exception.Message), request.pretty);
            }
        }

        private static PMR_ModulePackageAIResponse Status()
        {
            List<PMR_ModulePackageInfo> all = PMR_ModulePackageReader.ReadAll();
            var response = Success("status", "Package manager is available.");
            response.catalogPath = PMR_ModuleCatalogStore.CatalogPath;
            response.officialCount = PMR_ModulePackageRegistry.LoadOfficialRegistrations().Count;
            response.localCount = PMR_ModulePackageReader.ReadLocalPackages().Count;
            response.customCount = CountCustom(all);
            response.supportedActions.AddRange(Actions);
            return response;
        }

        private static PMR_ModulePackageAIResponse ListPackages(PMR_ModulePackageAIRequest request)
        {
            string scope = NormalizeScope(request.scope);
            if (scope == null)
                return Error("list", "invalid_scope", "Scope must be all, official, local, or custom.");

            List<PackageRecord> records = Collect(scope);
            var response = Success("list", "Found " + records.Count + " package records.");
            for (int i = 0; i < records.Count; i++)
            {
                if (MatchesQuery(records[i].Package, request.query))
                    response.packages.Add(ToItem(records[i]));
            }

            response.message = "Found " + response.packages.Count + " package records.";
            return response;
        }

        private static PMR_ModulePackageAIResponse GetPackage(PMR_ModulePackageAIRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.id))
                return Error("get", "id_required", "An exact package id is required.");

            string scope = NormalizeScope(request.scope);
            if (scope == null)
                return Error("get", "invalid_scope", "Scope must be all, official, local, or custom.");

            List<PackageRecord> records = Collect(scope);
            var response = Success("get", string.Empty);
            for (int i = 0; i < records.Count; i++)
            {
                if (MatchesId(records[i].Package, request.id))
                    response.packages.Add(ToItem(records[i]));
            }

            if (response.packages.Count == 0)
                return Error("get", "package_not_found", "No package matches the exact id.");

            response.message = "Found " + response.packages.Count + " exact matches.";
            return response;
        }

        private static PMR_ModulePackageAIResponse Sync(PMR_ModulePackageAIRequest request)
        {
            if (!request.confirm)
                return Confirmation("sync", "Rebuild ProjectSettings/PMRModuleCatalog.json from local packages.");

            PMR_ModuleCatalogDocument catalog = PMR_ModuleCatalogStore.SyncFromCurrentProject();
            var response = Success("sync", "Catalog synchronized with " + catalog.modules.Count + " modules.");
            response.catalogPath = PMR_ModuleCatalogStore.CatalogPath;
            response.localCount = catalog.modules.Count;
            return response;
        }

        private static PMR_ModulePackageAIResponse Install(PMR_ModulePackageAIRequest request, string action)
        {
            if (string.IsNullOrWhiteSpace(request.id))
                return Error(action, "id_required", "An exact official package id is required. Use list with scope:official first.");

            List<PMR_ModulePackageInfo> matches = FindExact(
                PMR_ModulePackageRegistry.LoadOfficialRegistrations(), request.id);
            if (matches.Count == 0)
                return Error(action, "package_not_found", "No official package matches the exact id. Use list with scope:official first.");
            if (matches.Count > 1)
                return Ambiguous(action, matches, ScopeOfficial);

            PMR_ModulePackageInfo package = matches[0];
            var universe = new List<PMR_ModulePackageInfo>(PMR_ModulePackageReader.ReadLocalPackages());
            universe.AddRange(PMR_ModulePackageRegistry.LoadOfficialRegistrations());
            PMR_ModuleInstallPlan unityPlan = PMR_ModuleInstallPlanner.BuildPlan(package, universe);
            if (unityPlan.HasBlockingUnityIssue)
                return Error(action, "unity_version_incompatible", string.Join(Environment.NewLine, unityPlan.UnityCompatibilityErrors));
            string gitUrl = GetGitUrl(package);
            if (string.IsNullOrWhiteSpace(gitUrl))
                return Error(action, "git_url_missing", "The official registration has no Git source.");

            List<PMR_ModulePackageInfo> local = PMR_ModulePackageReader.ReadLocalPackages();
            if (FindByIdentity(local, package) != null)
            {
                var existing = Success(action, "Package is already installed. Use update to check and replace an existing package.");
                existing.code = "already_installed";
                existing.packages.Add(ToItem(new PackageRecord(package, ScopeOfficial, true)));
                return existing;
            }

            if (!request.confirm)
            {
                PMR_ModulePackageAIResponse preview = Confirmation(action,
                    "Download the official package from its registered Git source and install it into Modules.");
                preview.packages.Add(ToItem(new PackageRecord(package, ScopeOfficial, false)));
                return preview;
            }

            return FinishImport(action, PMR_ModulePackageImporter.ImportFromGit(gitUrl, request.overwrite));
        }

        private static PMR_ModulePackageAIResponse Import(PMR_ModulePackageAIRequest request)
        {
            string source = Normalize(request.source);
            if (source != "disk" && source != "git" && source != "bundle")
                return Error("import", "invalid_source", "Source must be disk, git, or bundle.");

            if (source == "bundle")
            {
                if (string.IsNullOrWhiteSpace(request.path))
                    return Error("import", "path_required", "A module bundle JSON path is required.");
                if (!PMR_ModuleBundleStore.TryLoad(request.path, out PMR_ModuleBundleDocument document, out string error))
                    return Error("import", "invalid_bundle", error);

                List<PMR_ModuleBundleModule> modules = PMR_ModuleBundleStore.GetImportableModules(document);
                if (modules.Count == 0)
                    return Error("import", "no_packages_found", PMR_Text.PackageManagerImportBundleEmpty);

                if (!request.confirm)
                {
                    var preview = Confirmation("import",
                        "Import every Git module listed in the module bundle JSON.");
                    for (int i = 0; i < modules.Count; i++)
                    {
                        preview.packages.Add(new PMR_ModulePackageAIItem
                        {
                            id = string.IsNullOrWhiteSpace(modules[i].displayName)
                                ? modules[i].gitUrl
                                : modules[i].displayName,
                            displayName = modules[i].displayName ?? string.Empty,
                            gitUrl = modules[i].gitUrl ?? string.Empty,
                            category = "bundle",
                            configPath = request.path
                        });
                    }

                    return preview;
                }

                return FinishImport("import",
                    PMR_ModulePackageImporter.ImportFromBundle(request.path, request.overwrite));
            }

            if (source == "disk")
            {
                if (string.IsNullOrWhiteSpace(request.path))
                    return Error("import", "path_required", "A source directory path is required.");
                if (!Directory.Exists(PMR_ModulePackagePathUtility.ToAbsolutePath(request.path)))
                    return Error("import", "source_not_found", "The source directory does not exist.");

                if (!request.confirm)
                {
                    var preview = Confirmation("import", "Import module workspaces from disk.");
                    var candidateSource = new PMR_ModulePackageSource
                    {
                        Id = "import-preview",
                        RootPath = request.path
                    };
                    List<PMR_ModulePackageInfo> packages = PMR_ModulePackageReader.ReadSource(candidateSource);
                    if (packages.Count == 0)
                        return Error("import", "no_packages_found", "The source contains no PMR module configs.");
                    for (int i = 0; i < packages.Count; i++)
                        preview.packages.Add(ToItem(new PackageRecord(packages[i], ScopeCustom, false)));
                    return preview;
                }

                return FinishImport("import",
                    PMR_ModulePackageImporter.ImportFromDisk(request.path, request.overwrite));
            }

            if (string.IsNullOrWhiteSpace(request.gitUrl))
                return Error("import", "git_url_required", "A Git URL is required.");
            if (!request.confirm)
                return Confirmation("import", "Clone the Git source and import its module workspaces.");

            return FinishImport("import",
                PMR_ModulePackageImporter.ImportFromGit(request.gitUrl, request.overwrite));
        }

        private static PMR_ModulePackageAIResponse Uninstall(PMR_ModulePackageAIRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.id))
                return Error("uninstall", "id_required", "An exact installed package id is required.");

            List<PMR_ModulePackageInfo> matches = FindExact(
                PMR_ModulePackageReader.ReadLocalPackages(), request.id);
            if (matches.Count == 0)
                return Error("uninstall", "package_not_found", "No installed package matches the exact id.");
            if (matches.Count > 1)
                return Ambiguous("uninstall", matches, ScopeLocal);

            PMR_ModulePackageInfo package = matches[0];
            if (package.LocalAcquisition != PMR_ModulePackageAcquisition.ExternalImport)
            {
                return Error("uninstall", "package_not_removable",
                    "Only workspaces installed through the package importer can be uninstalled.");
            }
            if (!IsSafeImportedWorkspace(package.WorkspacePath))
                return Error("uninstall", "unsafe_workspace", "The package workspace is outside the Modules root.");

            if (!request.confirm)
            {
                PMR_ModulePackageAIResponse preview = Confirmation("uninstall",
                    "Uninstall the imported package workspace. Re-submit its exact workspacePath.");
                preview.packages.Add(ToItem(new PackageRecord(package, ScopeLocal, true)));
                return preview;
            }

            if (string.IsNullOrWhiteSpace(request.workspacePath) ||
                !SamePath(request.workspacePath, package.WorkspacePath))
            {
                return Error("uninstall", "workspace_mismatch",
                    "workspacePath must exactly match the preflight response.");
            }

            string workspacePath = PMR_ModulePackagePathUtility.ToAssetOrAbsolutePath(package.WorkspacePath);
            if (!AssetDatabase.DeleteAsset(workspacePath))
                return Error("uninstall", "delete_failed", "Unity could not delete the package workspace.");

            PMR_ModulePackageImportOriginStore.Remove(package.WorkspacePath);
            AssetDatabase.SaveAssets();
            PMR_ModuleCatalogStore.SyncFromCurrentProject();
            QueueAssetRefresh();

            var response = Success("uninstall", "Package workspace was uninstalled.");
            response.refreshQueued = true;
            response.packages.Add(ToItem(new PackageRecord(package, ScopeLocal, false)));
            return response;
        }

        private static PMR_ModulePackageAIResponse CheckUpdates(PMR_ModulePackageAIRequest request)
        {
            List<PMR_ModulePackageInfo> local = PMR_ModulePackageReader.ReadLocalPackages();
            if (!string.IsNullOrWhiteSpace(request.id))
                local = FindExact(local, request.id);

            if (!string.IsNullOrWhiteSpace(request.id) && local.Count == 0)
                return Error("check_updates", "package_not_found", "No installed package matches the exact id.");
            if (local.Count == 0)
                return Success("check_updates", "No local packages were found.");

            var response = Success("check_updates", string.Empty);
            int checkedCount = 0;
            int updateCount = 0;
            int currentCount = 0;
            for (int i = 0; i < local.Count; i++)
            {
                PMR_ModulePackageInfo package = local[i];
                if (package == null || string.IsNullOrWhiteSpace(GetGitUrl(package)))
                    continue;

                PMR_ModulePackageUpdateResult result = PMR_ModulePackageUpdater.Check(package);
                PMR_ModulePackageAIItem item = ToItem(new PackageRecord(package, ScopeLocal, true));
                ApplyUpdateResult(item, result);
                response.packages.Add(item);
                checkedCount++;
                if (result.UpdateAvailable)
                    updateCount++;
                else
                    currentCount++;
            }

            response.message = "Checked " + checkedCount + " Git-backed package(s): " +
                              updateCount + " update(s) available, " + currentCount + " up to date.";
            return response;
        }

        private static PMR_ModulePackageAIResponse Update(PMR_ModulePackageAIRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.id))
                return Error("update", "id_required", "An exact installed package id is required.");

            List<PMR_ModulePackageInfo> matches = FindExact(
                PMR_ModulePackageReader.ReadLocalPackages(), request.id);
            if (matches.Count == 0)
                return Error("update", "package_not_found", "No installed package matches the exact id.");
            if (matches.Count > 1)
                return Ambiguous("update", matches, ScopeLocal);

            PMR_ModulePackageInfo package = matches[0];
            PMR_ModulePackageUpdateResult update = PMR_ModulePackageUpdater.Check(package);
            if (!update.Succeeded)
                return Error("update", "remote_check_failed", update.Error);

            PMR_ModulePackageAIItem item = ToItem(new PackageRecord(package, ScopeLocal, true));
            ApplyUpdateResult(item, update);
            if (update.UpdateAvailable && !PMR_ModuleUnityCompatibility.CanInstall(update.RemotePackage?.MinUnityVersion))
                return Error("update", "unity_version_incompatible", PMR_ModuleUnityCompatibility.Describe(update.RemotePackage?.MinUnityVersion));
            if (!update.UpdateAvailable)
            {
                var current = Success("update", "Package is already up to date.");
                current.code = "up_to_date";
                current.packages.Add(item);
                return current;
            }

            if (!request.confirm)
            {
                PMR_ModulePackageAIResponse preview = Confirmation("update",
                    "A newer remote package is available. Confirm to replace the local workspace.");
                preview.packages.Add(item);
                return preview;
            }

            if (!request.overwrite)
            {
                PMR_ModulePackageAIResponse overwrite = Error("update", "overwrite_required",
                    "Updating replaces the local workspace. Re-submit with overwrite:true if intended.");
                overwrite.requiresOverwrite = true;
                overwrite.packages.Add(item);
                return overwrite;
            }

            return FinishImport("update",
                PMR_ModulePackageImporter.ImportFromGit(update.GitUrl, true));
        }

        private static PMR_ModulePackageAIResponse UpdateFramework(PMR_ModulePackageAIRequest request)
        {
            string gitUrl = PMR_Framework.GitUrl;
            if (string.IsNullOrWhiteSpace(gitUrl))
                return Error("update_framework", "git_url_missing", "PMR_Framework.GitUrl is empty.");

            if (!request.confirm)
            {
                return Confirmation("update_framework",
                    "Clone the framework Git URL and overwrite local framework files. Modules is preserved.");
            }

            if (!request.overwrite)
            {
                PMR_ModulePackageAIResponse overwrite = Error("update_framework", "overwrite_required",
                    "Updating the framework replaces local framework files. Re-submit with overwrite:true if intended.");
                overwrite.requiresOverwrite = true;
                return overwrite;
            }

            return FinishImport("update_framework",
                PMR_ModulePackageImporter.ImportFrameworkFromGit(gitUrl, true));
        }

        private static PMR_ModulePackageAIResponse FinishImport(
            string action, PMR_ModulePackageImportResult result)
        {
            if (result == null)
                return Error(action, "import_failed", "The package importer returned no result.");

            if (result.RequiresOverwrite)
            {
                var conflict = Error(action, "overwrite_required",
                    "Existing workspaces conflict with the import. Re-submit with confirm and overwrite enabled.");
                conflict.requiresOverwrite = true;
                conflict.conflictingWorkspacePaths.AddRange(result.ConflictingWorkspacePaths);
                return conflict;
            }

            if (!result.Succeeded)
            {
                string importError = string.IsNullOrWhiteSpace(result.GitOutput)
                    ? result.Error
                    : result.Error + Environment.NewLine + result.GitOutput;
                return Error(action, result.UnityCompatibilityBlocked ? "unity_version_incompatible" : "import_failed", importError);
            }

            PMR_ModuleCatalogStore.SyncFromCurrentProject();
            QueueAssetRefresh();
            string successMessage = action == "update_framework"
                ? "Framework files were overwritten from Git. Modules was preserved."
                : "Imported " + result.ImportedWorkspacePaths.Count + " package workspaces.";
            var response = Success(action, successMessage);
            response.importedWorkspacePaths.AddRange(result.ImportedWorkspacePaths);
            response.refreshQueued = true;
            return response;
        }

        private static List<PackageRecord> Collect(string scope)
        {
            var records = new List<PackageRecord>();
            List<PMR_ModulePackageInfo> local = PMR_ModulePackageReader.ReadLocalPackages();

            if (scope == ScopeAll || scope == ScopeOfficial)
            {
                List<PMR_ModulePackageInfo> official = PMR_ModulePackageRegistry.LoadOfficialRegistrations();
                for (int i = 0; i < official.Count; i++)
                {
                    records.Add(new PackageRecord(
                        official[i], ScopeOfficial, FindByIdentity(local, official[i]) != null));
                }
            }

            if (scope == ScopeAll || scope == ScopeLocal)
            {
                for (int i = 0; i < local.Count; i++)
                    records.Add(new PackageRecord(local[i], ScopeLocal, true));
            }

            if (scope == ScopeAll || scope == ScopeCustom)
            {
                List<PMR_ModulePackageInfo> all = PMR_ModulePackageReader.ReadAll();
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i]?.Source != null && !all[i].Source.BuiltIn)
                        records.Add(new PackageRecord(all[i], ScopeCustom, false));
                }
            }

            return records;
        }

        private static PMR_ModulePackageAIItem ToItem(PackageRecord record)
        {
            PMR_ModulePackageInfo package = record.Package;
            var item = new PMR_ModulePackageAIItem
            {
                id = GetId(package),
                moduleId = package?.ModuleId ?? string.Empty,
                registryId = package?.RegistryId ?? string.Empty,
                packageName = package?.PackageName ?? string.Empty,
                displayName = package?.DisplayName ?? string.Empty,
                version = package?.Version ?? string.Empty,
                frameworkVersion = package?.FrameworkVersion ?? string.Empty,
                minUnityVersion = package?.MinUnityVersion ?? string.Empty,
                unityCompatibility = PMR_ModuleUnityCompatibility.Evaluate(package?.MinUnityVersion).ToString().ToLowerInvariant(),
                unityCompatibilityMessage = PMR_ModuleUnityCompatibility.Describe(package?.MinUnityVersion),
                summary = package?.PackageSummary ?? string.Empty,
                description = package?.PackageDescription ?? string.Empty,
                category = record.Category,
                ownership = package != null ? GetOwnership(package.LocalOwnership) : string.Empty,
                acquisition = package != null ? GetAcquisition(package.LocalAcquisition) : string.Empty,
                configPath = package?.ConfigPath ?? string.Empty,
                workspacePath = package?.WorkspacePath ?? string.Empty,
                assetPath = package?.AssetPath ?? string.Empty,
                gitUrl = GetGitUrl(package),
                remoteVersion = string.Empty,
                updateAvailable = false,
                updateStatus = string.Empty,
                sourceId = package?.Source?.Id ?? string.Empty,
                enabled = package != null && package.Enabled,
                installed = record.Installed,
                removable = package != null &&
                            package.LocalAcquisition == PMR_ModulePackageAcquisition.ExternalImport &&
                            IsSafeImportedWorkspace(package.WorkspacePath),
                hasCode = package != null && package.HasCode,
                hasAsset = package != null && package.HasAsset
            };

            return item;
        }

        private static void ApplyUpdateResult(PMR_ModulePackageAIItem item,
            PMR_ModulePackageUpdateResult result)
        {
            if (item == null || result == null)
                return;

            item.remoteVersion = result.RemoteVersion ?? string.Empty;
            item.remoteMinUnityVersion = result.RemotePackage?.MinUnityVersion ?? string.Empty;
            item.remoteUnityCompatibility = PMR_ModuleUnityCompatibility.Evaluate(item.remoteMinUnityVersion).ToString().ToLowerInvariant();
            item.updateAvailable = result.UpdateAvailable;
            item.updateStatus = result.Succeeded
                ? (result.UpdateAvailable ? "update_available" : "up_to_date")
                : "check_failed: " + (result.Error ?? string.Empty);
        }

        private static PMR_ModulePackageAIResponse Ambiguous(
            string action, List<PMR_ModulePackageInfo> matches, string category)
        {
            PMR_ModulePackageAIResponse response = Error(action, "ambiguous_package",
                "More than one package matches the exact id.");
            for (int i = 0; i < matches.Count; i++)
                response.packages.Add(ToItem(new PackageRecord(matches[i], category, category == ScopeLocal)));
            return response;
        }

        private static List<PMR_ModulePackageInfo> FindExact(
            List<PMR_ModulePackageInfo> packages, string id)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (packages == null)
                return result;

            for (int i = 0; i < packages.Count; i++)
            {
                if (MatchesId(packages[i], id))
                    result.Add(packages[i]);
            }

            return result;
        }

        private static PMR_ModulePackageInfo FindByIdentity(
            List<PMR_ModulePackageInfo> packages, PMR_ModulePackageInfo target)
        {
            if (packages == null || target == null)
                return null;

            for (int i = 0; i < packages.Count; i++)
            {
                PMR_ModulePackageInfo candidate = packages[i];
                if (SameIdentity(candidate?.ModuleId, target.ModuleId) ||
                    SameIdentity(candidate?.RegistryId, target.RegistryId) ||
                    SameIdentity(candidate?.PackageName, target.PackageName))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static bool MatchesId(PMR_ModulePackageInfo package, string id)
        {
            if (package == null || string.IsNullOrWhiteSpace(id))
                return false;

            return SameIdentity(package.ModuleId, id) ||
                   SameIdentity(package.RegistryId, id) ||
                   SameIdentity(package.PackageName, id) ||
                   SamePath(package.ConfigPath, id) ||
                   SamePath(package.WorkspacePath, id);
        }

        private static bool MatchesQuery(PMR_ModulePackageInfo package, string query)
        {
            if (package == null)
                return false;
            if (string.IsNullOrWhiteSpace(query))
                return true;

            return Contains(package.ModuleId, query) || Contains(package.RegistryId, query) ||
                   Contains(package.PackageName, query) || Contains(package.DisplayName, query) ||
                   Contains(package.PackageSummary, query) || Contains(package.PackageDescription, query) ||
                   Contains(package.ConfigPath, query) || Contains(package.WorkspacePath, query);
        }

        private static bool IsSafeImportedWorkspace(string workspacePath)
        {
            try
            {
                string workspace = NormalizeFullPath(workspacePath);
                string modulesRoot = NormalizeFullPath(PMR_ModulePath.ModulesRootPath);
                if (string.IsNullOrWhiteSpace(workspace) || string.IsNullOrWhiteSpace(modulesRoot))
                    return false;

                string parent = NormalizeFullPath(Path.GetDirectoryName(workspace));
                return string.Equals(parent, modulesRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string NormalizeFullPath(string path)
        {
            path = PMR_ModulePackagePathUtility.ToAbsolutePath(path);
            return string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : PMR_ModulePackagePathUtility.NormalizePath(Path.GetFullPath(path)).TrimEnd('/');
        }

        private static bool SamePath(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
                return false;

            try
            {
                return string.Equals(NormalizeFullPath(left), NormalizeFullPath(right),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool SameIdentity(string left, string right)
        {
            return !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) &&
                   string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static bool Contains(string value, string query)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                   value.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetId(PMR_ModulePackageInfo package)
        {
            if (package == null) return string.Empty;
            if (!string.IsNullOrWhiteSpace(package.ModuleId)) return package.ModuleId;
            if (!string.IsNullOrWhiteSpace(package.RegistryId)) return package.RegistryId;
            if (!string.IsNullOrWhiteSpace(package.PackageName)) return package.PackageName;
            return package.ConfigPath ?? string.Empty;
        }

        private static string GetGitUrl(PMR_ModulePackageInfo package)
        {
            return package?.GitPath ?? string.Empty;
        }

        private static int CountCustom(List<PMR_ModulePackageInfo> packages)
        {
            int count = 0;
            if (packages == null) return count;
            for (int i = 0; i < packages.Count; i++)
            {
                if (packages[i]?.Source != null && !packages[i].Source.BuiltIn)
                    count++;
            }
            return count;
        }

        private static string NormalizeScope(string scope)
        {
            scope = Normalize(scope);
            if (string.IsNullOrWhiteSpace(scope)) return ScopeAll;
            return scope == ScopeAll || scope == ScopeOfficial || scope == ScopeLocal || scope == ScopeCustom
                ? scope
                : null;
        }

        private static string GetOwnership(PMR_ModulePackageOwnership value)
        {
            if (value == PMR_ModulePackageOwnership.Official) return "official";
            if (value == PMR_ModulePackageOwnership.User) return "user";
            return "unknown";
        }

        private static string GetAcquisition(PMR_ModulePackageAcquisition value)
        {
            if (value == PMR_ModulePackageAcquisition.BuiltIn) return "built-in";
            if (value == PMR_ModulePackageAcquisition.Creator) return "creator";
            if (value == PMR_ModulePackageAcquisition.ExternalImport) return "external-import";
            return "unknown";
        }

        private static string Normalize(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();
        }

        private static void QueueAssetRefresh()
        {
            EditorApplication.delayCall += AssetDatabase.Refresh;
        }

        private static PMR_ModulePackageAIResponse Success(string action, string message)
        {
            return new PMR_ModulePackageAIResponse
            {
                action = action ?? string.Empty,
                ok = true,
                code = "ok",
                message = message ?? string.Empty
            };
        }

        private static PMR_ModulePackageAIResponse Error(string action, string code, string message)
        {
            return new PMR_ModulePackageAIResponse
            {
                action = action ?? string.Empty,
                ok = false,
                code = code ?? "error",
                message = message ?? string.Empty
            };
        }

        private static PMR_ModulePackageAIResponse Confirmation(string action, string message)
        {
            PMR_ModulePackageAIResponse response = Error(action, "confirmation_required", message);
            response.requiresConfirmation = true;
            return response;
        }

        private static string Serialize(PMR_ModulePackageAIResponse response, bool pretty)
        {
            return JsonUtility.ToJson(response ?? Error(string.Empty, "error", "Unknown error."), pretty);
        }

        private sealed class PackageRecord
        {
            public PackageRecord(PMR_ModulePackageInfo package, string category, bool installed)
            {
                Package = package;
                Category = category;
                Installed = installed;
            }

            public PMR_ModulePackageInfo Package { get; }
            public string Category { get; }
            public bool Installed { get; }
        }
    }
}
