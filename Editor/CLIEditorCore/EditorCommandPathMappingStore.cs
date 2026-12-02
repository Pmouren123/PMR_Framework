using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public static class EditorCommandPathMappingStore
    {
        public const string FolderPath = "Assets/PMRProjectSettings/CLI";

        public static bool IsEnabled(Type type) => type != null && typeof(EditorCommand).IsAssignableFrom(type) &&
            type.GetCustomAttribute<EditorCommandPathMappingAttribute>() != null;

        public static string GetAssetPath(Type type)
        {
            if (!IsEnabled(type)) throw new ArgumentException("EditorCommand 未声明路径映射标签。", nameof(type));
            string name = type.GetCustomAttribute<EditorCommandAttribute>()?.Name ?? type.Name;
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..")
                throw new ArgumentException("路径映射资源名称无效：" + name);
            return FolderPath + "/" + name + "PathMappings.asset";
        }

        public static EditorCommandPathMappingConfig Load(Type type)
        {
            var config = AssetDatabase.LoadAssetAtPath<EditorCommandPathMappingConfig>(GetAssetPath(type));
            if (config != null && !config.BelongsTo(type))
                throw new ArgumentException("路径映射 SO 属于其他命令：" + config.CommandType);
            return config;
        }

        public static EditorCommandPathMappingConfig CreateOrLoad(Type type)
        {
            var config = Load(type);
            if (config != null) return config;
            string path = GetAssetPath(type);
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("路径已被其他资源占用：" + path);
            var defaults = type.GetCustomAttribute<EditorCommandPathMappingAttribute>().DefaultAliasPathPairs;
            if (defaults.Length % 2 != 0) throw new ArgumentException("默认路径映射必须按名称、路径成对声明。");
            EnsureFolder("Assets", "PMRProjectSettings");
            EnsureFolder("Assets/PMRProjectSettings", "CLI");
            config = ScriptableObject.CreateInstance<EditorCommandPathMappingConfig>();
            config.Bind(type);
            for (int i = 0; i < defaults.Length; i += 2)
                config.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = defaults[i], Path = defaults[i + 1] });
            AssetDatabase.CreateAsset(config, path);
            Undo.RegisterCreatedObjectUndo(config, "创建 EditorCommand 路径映射");
            AssetDatabase.SaveAssets();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            return config;
        }

        public static EditorCommandPathMappingConfig SetMapping(Type type, string alias, string path)
        {
            alias = EditorCommandPath.Required(alias);
            path = EditorCommandPath.Required(path);
            var config = Load(type);
            var match = FindMapping(config, alias);
            config = config ?? CreateOrLoad(type);
            // A newly created config may contain this alias in its defaults.
            match = match ?? FindMapping(config, alias);
            if (match != null && match.Path == path) return config;
            Undo.RecordObject(config, "修改 EditorCommand 路径映射");
            if (match == null)
                config.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = alias, Path = path });
            else match.Path = path;
            Save(config);
            return config;
        }

        public static bool RemoveMapping(Type type, string alias)
        {
            alias = EditorCommandPath.Required(alias);
            var config = Load(type);
            var match = FindMapping(config, alias);
            if (match == null) return false;
            Undo.RecordObject(config, "删除 EditorCommand 路径映射");
            config.Mappings.Remove(match);
            Save(config);
            return true;
        }

        private static EditorCommandPathMappingConfig.Mapping FindMapping(EditorCommandPathMappingConfig config, string alias)
        {
            var matches = config?.Mappings.Where(mapping => mapping != null &&
                string.Equals(mapping.Alias?.Trim(), alias, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches != null && matches.Length > 1) throw new ArgumentException("路径映射名称重复：" + alias);
            return matches?.FirstOrDefault();
        }

        private static void Save(EditorCommandPathMappingConfig config)
        {
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssetIfDirty(config);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        internal static string ResolveArguments(Type type, string arguments)
        {
            if (!IsEnabled(type)) return arguments;
            // Querying or executing a command never creates its project assets.
            return Load(type)?.Resolve(arguments) ?? arguments;
        }

        private static void EnsureFolder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(path) && string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, name)))
                throw new InvalidOperationException("无法创建目录：" + path);
        }
    }
}
