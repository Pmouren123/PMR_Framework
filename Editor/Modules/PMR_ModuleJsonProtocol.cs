using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_ModuleJsonDocument
    {
        public string protocol = PMR_ModuleJsonProtocol.Protocol;
        public string protocolVersion = PMR_ModuleJsonProtocol.ProtocolVersion;
        public PMR_ModuleJsonModule module = new PMR_ModuleJsonModule();
        public PMR_ModuleJsonPackageManager packageManager = new PMR_ModuleJsonPackageManager();

        public static PMR_ModuleJsonDocument Create(
            string moduleId,
            string displayName,
            string version,
            string frameworkVersion,
            string codeType,
            string codeAssembly,
            string registryId = null,
            string gitUrl = null,
            string minUnityVersion = null)
        {
            var document = new PMR_ModuleJsonDocument();
            document.module.id = moduleId ?? string.Empty;
            document.module.registryId = string.IsNullOrWhiteSpace(registryId) ? document.module.id : registryId;
            document.module.displayName = displayName ?? string.Empty;
            document.module.version = version ?? string.Empty;
            document.module.frameworkVersion = frameworkVersion ?? string.Empty;
            document.module.minUnityVersion = minUnityVersion?.Trim() ?? string.Empty;
            document.module.codeType = codeType ?? string.Empty;
            document.module.codeAssembly = codeAssembly ?? string.Empty;
            document.module.gitUrl = gitUrl ?? string.Empty;
            document.module.dependencies = new List<PMR_ModuleJsonDependency>();
            return document;
        }

        public static PMR_ModuleJsonDocument Create(BaseModule module)
        {
            if (module == null)
                return Create(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

            Type type = module.GetType();
            return Create(
                module.ModuleId,
                module.DisplayName,
                module.Version,
                module.FrameworkVersion,
                type.FullName,
                type.Assembly.GetName().Name,
                null,
                module.GitUrl,
                module.MinUnityVersion);
        }
    }

    [Serializable]
    public sealed class PMR_ModuleJsonModule
    {
        public string id;
        public string registryId;
        public string displayName;
        public string version;
        public string frameworkVersion;
        public string minUnityVersion;
        public string codeType;
        public string codeAssembly;
        public string gitUrl;

        /// <summary>Modules this module requires. Part of module instance JSON and the official registry.</summary>
        public List<PMR_ModuleJsonDependency> dependencies = new List<PMR_ModuleJsonDependency>();
    }

    [Serializable]
    public sealed class PMR_ModuleJsonPackageManager
    {
        public string summary;
        public string description;
    }

    /// <summary>
    /// One directed dependency edge: the owner module requires <see cref="id"/>.
    /// Shared by module instance JSON and official registry rows.
    /// </summary>
    [Serializable]
    public sealed class PMR_ModuleJsonDependency
    {
        public string id;

        /// <summary>
        /// Minimum acceptable version of the dependency. Empty means any installed version satisfies it.
        /// </summary>
        public string version;

        /// <summary>
        /// When true a missing dependency is only a warning; when false it blocks the owning module.
        /// </summary>
        public bool optional;
    }

    /// <summary>Registry-only image row. Not part of module instance JSON.</summary>
    [Serializable]
    public sealed class PMR_ModuleJsonImageReference
    {
        public string id;
        public string path;
        public string url;
        public string alt;
        public string caption;
    }

    public static class PMR_ModuleJsonProtocol
    {
        public const string Protocol = "com.pmr.framework.module";
        public const string ProtocolVersion = "1.7.0";
        public const string OfficialOwnership = "official";
        public const string UserOwnership = "user";

        public static bool TryParse(string json, out PMR_ModuleJsonDocument document)
        {
            document = null;
            if (string.IsNullOrWhiteSpace(json))
                return false;
            if (!HasLeadingProtocolKey(json))
                return false;

            try
            {
                PMR_ModuleJsonDocument parsed = JsonUtility.FromJson<PMR_ModuleJsonDocument>(json);
                if (parsed == null || !IsProtocol(parsed.protocol))
                    return false;

                document = parsed;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModuleJsonProtocol] Failed to parse module JSON config: " + exception.Message);
                return false;
            }
        }

        public static bool IsProtocol(string protocol)
        {
            return string.Equals(protocol, Protocol, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasLeadingProtocolKey(string json)
        {
            int index = 0;
            while (index < json.Length && (char.IsWhiteSpace(json[index]) || json[index] == '\uFEFF'))
                index++;

            if (index >= json.Length || json[index] != '{')
                return false;

            index++;
            while (index < json.Length && char.IsWhiteSpace(json[index]))
                index++;

            if (index >= json.Length || json[index] != '"')
                return false;

            index++;
            int start = index;
            while (index < json.Length)
            {
                char c = json[index];
                if (c == '\\')
                {
                    index += 2;
                    continue;
                }

                if (c == '"')
                    break;

                index++;
            }

            if (index >= json.Length)
                return false;

            string key = json.Substring(start, index - start);
            return string.Equals(key, "protocol", StringComparison.OrdinalIgnoreCase);
        }
    }
}
