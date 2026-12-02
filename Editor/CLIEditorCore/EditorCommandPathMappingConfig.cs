using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace PMR.Editor
{
    /// <summary>One EditorCommand's project-owned path mappings.</summary>
    public sealed class EditorCommandPathMappingConfig : ScriptableObject
    {
        [Serializable]
        public sealed class Mapping
        {
            [InspectorName("名称")] public string Alias;
            [InspectorName("路径"), FormerlySerializedAs("MenuPath")] public string Path;
        }

        [SerializeField, HideInInspector] private string commandType;
        [SerializeField] private List<Mapping> mappings = new List<Mapping>();
        public string CommandType => commandType;
        public IList<Mapping> Mappings => mappings;
        internal void Bind(Type type) => commandType = type.Assembly.GetName().Name + "::" + type.FullName;
        internal bool BelongsTo(Type type) => commandType == type.Assembly.GetName().Name + "::" + type.FullName;

        public string Resolve(string input)
        {
            string name = EditorCommandPath.Required(input);
            Mapping match = null;
            foreach (var mapping in mappings)
            {
                if (mapping == null || !string.Equals(mapping.Alias?.Trim(), name, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null) throw new ArgumentException("路径映射名称重复：" + name);
                match = mapping;
            }
            if (match == null) return input;
            if (string.IsNullOrWhiteSpace(match.Path)) throw new ArgumentException("映射的目标路径为空：" + name);
            return EditorCommandPath.Required(match.Path);
        }

        public IEnumerable<string> GetValidationErrors()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mappings.Count; i++)
            {
                var mapping = mappings[i];
                if (mapping == null || string.IsNullOrWhiteSpace(mapping.Alias))
                    yield return "第 " + (i + 1) + " 条映射缺少名称。";
                else if (!names.Add(mapping.Alias.Trim()))
                    yield return "映射名称重复：" + mapping.Alias.Trim();
                if (mapping != null && string.IsNullOrWhiteSpace(mapping.Path))
                    yield return "第 " + (i + 1) + " 条映射缺少目标路径。";
            }
        }
    }
}
