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
        public List<PMR_ModuleJsonDependency> dependencies = new List<PMR_ModuleJsonDependency>();
        public List<string> tags = new List<string>();
        public PMR_ModuleJsonUnity unity = new PMR_ModuleJsonUnity();
        public string payloadFormat = PMR_ModuleJsonProtocol.UnityJsonPayloadFormat;
        public string payload;

        public static PMR_ModuleJsonDocument Create(string moduleId, string displayName, bool enabled,
            string version, string gitPath, string codeType, string codeAssembly, string payload,
            string registryId = null, string packageName = null, string scope = null, string ownership = null)
        {
            var document = new PMR_ModuleJsonDocument
            {
                payload = payload ?? string.Empty
            };

            document.module.id = moduleId ?? string.Empty;
            document.module.registryId = string.IsNullOrWhiteSpace(registryId) ? document.module.id : registryId;
            document.module.packageName = packageName ?? string.Empty;
            document.module.displayName = displayName ?? string.Empty;
            document.module.enabled = enabled;
            document.module.version = version ?? string.Empty;
            document.module.gitPath = gitPath ?? string.Empty;
            document.module.scope = scope ?? string.Empty;
            document.module.ownership = ownership ?? string.Empty;
            document.module.codeType = codeType ?? string.Empty;
            document.module.codeAssembly = codeAssembly ?? string.Empty;
            return document;
        }

        public static PMR_ModuleJsonDocument Create(BaseModule module, string payload)
        {
            if (module == null)
                return Create(string.Empty, string.Empty, true, string.Empty, string.Empty, string.Empty, string.Empty, payload);

            Type type = module.GetType();
            return Create(module.ModuleId, module.DisplayName, module.Enabled, module.Version, module.GitPath,
                type.FullName, type.Assembly.GetName().Name, payload);
        }
    }

    [Serializable]
    public sealed class PMR_ModuleJsonModule
    {
        public string id;
        public string registryId;
        public string packageName;
        public string displayName;
        public bool enabled = true;
        public string version;
        public string gitPath;
        public string scope;
        public string ownership;
        public string codeType;
        public string codeAssembly;
    }

    [Serializable]
    public sealed class PMR_ModuleJsonDependency
    {
        public string id;
        public string version;
    }

    [Serializable]
    public sealed class PMR_ModuleJsonPackageManager
    {
        public string summary;
        public string description;
        public string documentationUrl;
        public List<PMR_ModuleJsonImageReference> images = new List<PMR_ModuleJsonImageReference>();
    }

    [Serializable]
    public sealed class PMR_ModuleJsonImageReference
    {
        public string id;
        public string path;
        public string url;
        public string alt;
        public string caption;
    }

    [Serializable]
    public sealed class PMR_ModuleJsonUnity
    {
        public string assetGuid;
        public string assetPath;
    }

    public static class PMR_ModuleJsonProtocol
    {
        public const string Protocol = "com.pmr.framework.module";
        public const string ProtocolVersion = "1.3.0";
        public const string UnityJsonPayloadFormat = "UnityJsonUtility";
        public const string DefaultConfigDirectory = "";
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
