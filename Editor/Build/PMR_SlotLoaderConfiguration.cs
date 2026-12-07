using System;
using System.Collections.Generic;
using System.Linq;
using PMR_Model;
using UnityEditor;

namespace PMR.Editor
{
    /// <summary>Derive in the owning Editor assembly. Concrete public parameterless types are discovered automatically.</summary>
    public abstract class PMR_SlotLoaderConfiguration
    {
        public abstract string Id { get; }
        public abstract string DisplayName { get; }
        public virtual int Order => 100;
        public virtual PMR_SlotAssetBackend Backend => PMR_SlotAssetBackend.Custom;
        /// <summary>Exclusive activation symbols owned by this loader. Do not include the shared Custom backend symbol.</summary>
        public virtual IReadOnlyList<string> Defines => Array.Empty<string>();
        /// <summary>Optional inline configuration. The implementation owns serialization, Undo and saving.</summary>
        public virtual void DrawSettings() { }
        /// <summary>Read-only checks, also called before a build. Never mutate assets or PlayerSettings here.</summary>
        public virtual void Validate(BuildTarget target) { }
    }

    /// <summary>Editor-only extension registry. The framework never references optional loader modules.</summary>
    public static class PMR_SlotLoaderRegistry
    {
        public const string AddressablesId = "Addressables";
        public const string CustomerId = "Customer";
        private static IReadOnlyList<PMR_SlotLoaderConfiguration> configurations;
        public static IReadOnlyList<PMR_SlotLoaderConfiguration> Configurations => configurations ?? (configurations = Discover());

        private static IReadOnlyList<PMR_SlotLoaderConfiguration> Discover()
        {
            var result = new List<PMR_SlotLoaderConfiguration>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<PMR_SlotLoaderConfiguration>().OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                if (type.IsAbstract || type.ContainsGenericParameters) continue;
                if (type.GetConstructor(Type.EmptyTypes) == null)
                    throw new InvalidOperationException("Slot loader configuration requires a public parameterless constructor: " + type.FullName);
                result.Add((PMR_SlotLoaderConfiguration)Activator.CreateInstance(type));
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var symbols = new HashSet<string>(StringComparer.Ordinal);
            foreach (var config in result)
            {
                if (string.IsNullOrWhiteSpace(config.Id) || !ids.Add(config.Id) || string.IsNullOrWhiteSpace(config.DisplayName))
                    throw new InvalidOperationException("Slot loader configuration has an empty/duplicate identity: " + config.GetType().FullName);
                PMR_SlotLoadingPolicy.ValidateBackend(config.Backend);
                if (config.Defines == null) throw new InvalidOperationException("Loader Defines cannot be null: " + config.Id);
                foreach (string symbol in config.Defines)
                {
                    if (string.IsNullOrEmpty(symbol) || !(char.IsLetter(symbol[0]) || symbol[0] == '_')
                        || symbol.Any(c => !(char.IsLetterOrDigit(c) || c == '_')) || symbol == PMR_SlotLoadingPolicy.CustomLoaderDefine || !symbols.Add(symbol))
                        throw new InvalidOperationException("Invalid or shared Slot loader activation symbol: " + symbol);
                }
                if (config.Id != AddressablesId && config.Id != CustomerId && (config.Backend != PMR_SlotAssetBackend.Custom || config.Defines.Count == 0))
                    throw new InvalidOperationException("An optional Slot loader must use Custom with its own activation symbol: " + config.Id);
            }
            return result.OrderBy(config => config.Order).ThenBy(config => config.Id, StringComparer.Ordinal).ToList().AsReadOnly();
        }

        public static bool TryGet(string id, out PMR_SlotLoaderConfiguration configuration)
        {
            configuration = Configurations.FirstOrDefault(config => string.Equals(config.Id, id, StringComparison.Ordinal));
            return configuration != null;
        }
        public static PMR_SlotLoaderConfiguration Get(string id) => TryGet(id, out var configuration) ? configuration
            : throw new InvalidOperationException("所选 Slot 加载器未安装或未注册: " + id);

        /// <summary>Pure symbol transformation; preserves all symbols not owned by the loader registry.</summary>
        public static string[] BuildDefines(string id, IEnumerable<string> current)
        {
            var selected = Get(id);
            var symbols = new HashSet<string>(current ?? Array.Empty<string>(), StringComparer.Ordinal);
            symbols.Remove(string.Empty);
            symbols.Remove(PMR_SlotLoadingPolicy.CustomLoaderDefine);
            foreach (var config in Configurations) foreach (string define in config.Defines) symbols.Remove(define);
            if (selected.Backend == PMR_SlotAssetBackend.Custom) symbols.Add(PMR_SlotLoadingPolicy.CustomLoaderDefine);
            symbols.UnionWith(selected.Defines);
            return symbols.OrderBy(symbol => symbol, StringComparer.Ordinal).ToArray();
        }

        public static string Identify(IEnumerable<string> current)
        {
            var symbols = new HashSet<string>(current ?? Array.Empty<string>(), StringComparer.Ordinal);
            var active = Configurations.Where(config => config.Defines.Count != 0 && config.Defines.All(symbols.Contains)).ToArray();
            if (active.Length > 1 || (active.Length != 0 && !symbols.Contains(PMR_SlotLoadingPolicy.CustomLoaderDefine)))
                throw new InvalidOperationException("Slot 加载器的编译开关冲突，请重新应用资源加载设置。");
            return active.Length == 1 ? active[0].Id : symbols.Contains(PMR_SlotLoadingPolicy.CustomLoaderDefine) ? CustomerId : AddressablesId;
        }
    }
}
