using System;
using System.IO;
using UnityEngine;

namespace PMR.Editor
{
    /// <summary>Base contract for PMR modules. Modules are plain JSON-backed objects.</summary>
    [Serializable]
    public abstract class BaseModule
    {
        [SerializeField] private string moduleId;
        [SerializeField] private string displayName;
        [SerializeField] private int order;
        [SerializeField] private bool enabled = true;
        [SerializeField] private string version;
        [SerializeField] private string frameworkVersion;
        [SerializeField] private string minUnityVersion;
        [SerializeField] private string gitUrl;
        [SerializeField] private string jsonConfigPath;

        public virtual string ModuleId => string.IsNullOrWhiteSpace(moduleId) ? GetType().FullName : moduleId;
        public virtual string DisplayName => string.IsNullOrWhiteSpace(displayName) ? ModuleId : displayName;
        public virtual int Order => order;
        public bool Enabled => enabled;
        public string Version => version;
        public string FrameworkVersion => frameworkVersion;
        public string MinUnityVersion => minUnityVersion;
        public string GitUrl => gitUrl ?? string.Empty;
        public string JsonConfigPath => jsonConfigPath;

        public virtual string CreateJson(bool prettyPrint = true)
        {
            return JsonUtility.ToJson(CreateJsonDocument(prettyPrint), prettyPrint);
        }

        public virtual PMR_ModuleJsonDocument CreateJsonDocument(bool prettyPrint = true)
        {
            return PMR_ModuleJsonDocument.Create(this);
        }

        public virtual void ReadJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return;

            if (PMR_ModuleJsonProtocol.TryParse(json, out PMR_ModuleJsonDocument document))
            {
                ApplyJsonDocumentMetadata(document);
                return;
            }

            JsonUtility.FromJsonOverwrite(json, this);
        }

        public virtual void WriteJson(string path, bool prettyPrint = true)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (!PMR_ModuleUnityCompatibility.ValidateDeclaration(MinUnityVersion, out string error))
                throw new InvalidOperationException(error);

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(path, CreateJson(prettyPrint));
        }

        public virtual bool LoadJson(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            ReadJson(File.ReadAllText(path));
            return true;
        }

        public virtual string GetJsonConfigFileName()
        {
            string id = ModuleId;
            if (string.IsNullOrWhiteSpace(id))
                id = GetType().FullName;

            return MakeSafeFileName(id) + ".json";
        }

        public virtual string ResolveJsonConfigPath(string rootDirectory = null)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
                rootDirectory = PMR_ModulePath.ModulesRootPath;

            if (!string.IsNullOrWhiteSpace(jsonConfigPath))
            {
                if (Path.IsPathRooted(jsonConfigPath) || string.IsNullOrWhiteSpace(rootDirectory))
                    return jsonConfigPath;

                return Path.Combine(rootDirectory, jsonConfigPath);
            }

            string fileName = GetJsonConfigFileName();
            string directPath = Path.Combine(rootDirectory, fileName);
            if (File.Exists(directPath))
                return directPath;

            if (Directory.Exists(rootDirectory))
            {
                string[] matches = Directory.GetFiles(rootDirectory, fileName, SearchOption.AllDirectories);
                if (matches.Length > 0)
                    return matches[0];
            }

            return directPath;
        }

        public virtual bool WriteJsonConfig(string rootDirectory = null, bool prettyPrint = true)
        {
            string path = ResolveJsonConfigPath(rootDirectory);
            if (string.IsNullOrWhiteSpace(path)) return false;

            WriteJson(path, prettyPrint);
            return true;
        }

        public virtual string CreateJsonConfig(bool prettyPrint = true)
        {
            return CreateJson(prettyPrint);
        }

        public virtual void ReadJsonConfig(string json)
        {
            ReadJson(json);
        }

        public virtual bool LoadJsonConfig(string rootDirectory = null)
        {
            string path = ResolveJsonConfigPath(rootDirectory);
            return !string.IsNullOrWhiteSpace(path) && LoadJson(path);
        }

        private static string MakeSafeFileName(string value)
        {
            char[] invalidChars = Path.GetInvalidFileNameChars();
            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                for (int j = 0; j < invalidChars.Length; j++)
                {
                    if (chars[i] == invalidChars[j])
                    {
                        chars[i] = '_';
                        break;
                    }
                }
            }

            return new string(chars);
        }

        public virtual void SetModuleMetadata(string moduleId = null, string displayName = null,
            int? order = null, bool? enabled = null, string version = null, string frameworkVersion = null,
            string gitUrl = null, string jsonConfigPath = null)
        {
            if (moduleId != null)
                this.moduleId = moduleId;
            if (displayName != null)
                this.displayName = displayName;
            if (order.HasValue)
                this.order = order.Value;
            if (enabled.HasValue)
                this.enabled = enabled.Value;
            if (version != null)
                this.version = version;
            if (frameworkVersion != null)
                this.frameworkVersion = frameworkVersion;
            if (gitUrl != null)
                this.gitUrl = gitUrl;
            if (jsonConfigPath != null)
                this.jsonConfigPath = jsonConfigPath;
        }

        public void SetMinimumUnityVersion(string value)
        {
            if (!PMR_ModuleUnityCompatibility.ValidateDeclaration(value, out string error))
                throw new ArgumentException(error, nameof(value));
            minUnityVersion = value.Trim();
        }

        protected virtual void ApplyJsonDocumentMetadata(PMR_ModuleJsonDocument document)
        {
            if (document == null || document.module == null)
                return;

            PMR_ModuleJsonModule metadata = document.module;
            minUnityVersion = metadata.minUnityVersion ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(metadata.id))
                moduleId = metadata.id;
            if (!string.IsNullOrWhiteSpace(metadata.displayName))
                displayName = metadata.displayName;
            if (!string.IsNullOrWhiteSpace(metadata.version))
                version = metadata.version;
            if (!string.IsNullOrWhiteSpace(metadata.frameworkVersion))
                frameworkVersion = metadata.frameworkVersion;
            if (!string.IsNullOrWhiteSpace(metadata.gitUrl))
                gitUrl = metadata.gitUrl;
        }
    }
}
