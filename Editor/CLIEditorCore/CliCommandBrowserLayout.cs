using System;
using System.Collections.Generic;
using System.Linq;

namespace PMR.Editor
{
    /// <summary>Local browser folders contain shortcuts; command registration remains authoritative.</summary>
    [Serializable]
    internal sealed class CliCommandBrowserLayout
    {
        [Serializable]
        internal sealed class Folder
        {
            public string id, name, parentId;
        }

        [Serializable]
        internal sealed class Shortcut
        {
            public string commandKey, folderId;
        }

        public List<Folder> folders = new List<Folder>();
        public List<Shortcut> shortcuts = new List<Shortcut>();

        internal Folder Find(string id) => folders.FirstOrDefault(folder => folder.id == id);

        internal Folder CreateFolder(string name, string parentId = "")
        {
            name = (name ?? "").Trim();
            parentId = parentId ?? "";
            if (name.Length == 0 || name == "." || name == ".." || name.IndexOfAny(new[] { '/', '\\', '\r', '\n' }) >= 0)
                throw new ArgumentException("请输入有效的文件夹名称，不能包含斜杠或换行。");
            if (parentId.Length > 0 && Find(parentId) == null) throw new ArgumentException("父文件夹已不存在。");
            if (folders.Any(folder => folder.parentId == parentId && string.Equals(folder.name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("同级文件夹名称已存在。");
            var created = new Folder { id = Guid.NewGuid().ToString("N"), name = name, parentId = parentId };
            folders.Add(created);
            return created;
        }

        internal void DeleteFolder(string id)
        {
            var deleted = new HashSet<string>(StringComparer.Ordinal) { id };
            bool changed;
            do
            {
                changed = false;
                foreach (var folder in folders)
                    if (deleted.Contains(folder.parentId) && deleted.Add(folder.id)) changed = true;
            } while (changed);
            folders.RemoveAll(folder => deleted.Contains(folder.id));
            shortcuts.RemoveAll(shortcut => deleted.Contains(shortcut.folderId));
        }

        internal void AddCommand(string folderId, string commandKey)
        {
            if (Find(folderId) == null) throw new ArgumentException("文件夹已不存在。");
            if (string.IsNullOrWhiteSpace(commandKey)) throw new ArgumentException("命令标识不能为空。");
            if (!shortcuts.Any(shortcut => shortcut.folderId == folderId && shortcut.commandKey == commandKey))
                shortcuts.Add(new Shortcut { folderId = folderId, commandKey = commandKey });
        }

        internal void RemoveCommand(string folderId, string commandKey) =>
            shortcuts.RemoveAll(shortcut => shortcut.folderId == folderId && shortcut.commandKey == commandKey);

        internal string GetPath(string id)
        {
            var names = new List<string>();
            var visited = new HashSet<string>();
            for (var folder = Find(id); folder != null && visited.Add(folder.id); folder = Find(folder.parentId))
                names.Add(folder.name);
            names.Reverse();
            return string.Join("/", names);
        }
    }
}
