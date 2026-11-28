using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace PMR.Editor
{
    /// <summary>Shared, cached display rules. Registration ownership and runtime identity stay separate.</summary>
    internal sealed class PMR_RegistrationMetadata
    {
        private static readonly Dictionary<Type, PMR_RegistrationMetadata> cache = new Dictionary<Type, PMR_RegistrationMetadata>();
        public string Alias { get; }
        public string[] Tags { get; }

        private PMR_RegistrationMetadata(Type type)
        {
            string alias = string.Empty;
            var tags = new List<string>();
            for (Type current = type; current != null; current = current.BaseType)
            {
                if (alias.Length == 0)
                    alias = current.GetCustomAttributes<PMR_AliasAttribute>(false)
                        .Select(attribute => attribute.Alias?.Trim()).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
                if (tags.Count == 0)
                    tags.AddRange(current.GetCustomAttributes<PMR_TagAttribute>(false)
                        .SelectMany(attribute => attribute.Tags).Where(tag => !string.IsNullOrWhiteSpace(tag))
                        .Select(tag => tag.Trim()));
            }
            if (alias.Length == 0)
                alias = type.GetCustomAttribute<CommandInstructionAttribute>(true)?.Title?.Trim() ?? string.Empty;
            Alias = alias;
            Tags = tags.Where(tag => !string.IsNullOrWhiteSpace(tag)).Select(tag => tag.Trim())
                .ToArray();
        }

        public string DisplayName(Type type) => Alias.Length == 0 ? type.Name : Alias;

        public static void AddItem<T>(PMR_SearchTreeNode<T> root, IEnumerable<string> tags,
            PMR_SearchTreeNode<T> item) where T : class
        {
            PMR_SearchTreeNode<T> parent = root;
            foreach (string tag in tags ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(tag)) continue;
                string name = tag.Trim();
                PMR_SearchTreeNode<T> folder = parent.Children.FirstOrDefault(child => child.IsGroup &&
                    string.Equals(child.DisplayName, name, StringComparison.OrdinalIgnoreCase));
                if (folder == null)
                {
                    folder = PMR_SearchTreeNode<T>.Group("tag:" + name, name);
                    parent.Add(folder);
                }
                parent = folder;
            }
            parent.Add(item);
        }

        public static int CountItems<T>(PMR_SearchTreeNode<T> node) where T : class =>
            node.IsGroup ? node.Children.Sum(child => CountItems(child)) : 1;

        public static PMR_RegistrationMetadata Get(Type type)
        {
            if (!cache.TryGetValue(type, out PMR_RegistrationMetadata metadata))
            {
                metadata = new PMR_RegistrationMetadata(type);
                cache.Add(type, metadata);
            }
            return metadata;
        }
    }
}
