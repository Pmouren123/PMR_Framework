using System;
using System.Collections.Generic;
using System.Linq;

namespace PMR
{
    /// <summary>Resolves declarations against the current, registered host set. Never creates Systems or Commands.</summary>
    internal sealed class CliCommandRegistry
    {
        private readonly Func<IEnumerable<PMR_BaseSystem>> hosts;
        private readonly Func<PMR_BaseSystem, bool> available;
        private readonly IReadOnlyList<CliCommandInfo> local;

        internal CliCommandRegistry(Func<IEnumerable<PMR_BaseSystem>> hosts, Func<PMR_BaseSystem, bool> available,
            IReadOnlyList<CliCommandInfo> local)
        {
            this.hosts = hosts;
            this.available = available;
            this.local = local;
        }

        internal IReadOnlyList<CliCommandInfo> GetCommands()
        {
            var result = new List<CliCommandInfo>(local);
            var visited = new HashSet<PMR_BaseSystem>();
            foreach (var host in hosts() ?? Enumerable.Empty<PMR_BaseSystem>())
            {
                if (!available(host) || !visited.Add(host)) continue;
                foreach (var command in host.Commands)
                    if (CliCommandCatalog.TryGet(command.GetType(), out var declaration))
                        result.Add(declaration.Bind(host, command));
            }
            var present = new HashSet<Type>(result.Select(info => info.CommandType));
            foreach (var declared in CliCommandCatalog.Declarations)
                if (!present.Contains(declared.CommandType)) result.Add(declared);
            return result;
        }

        internal Dictionary<string, List<CliCommandInfo>> Bindings()
        {
            var bindings = new Dictionary<string, List<CliCommandInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (var info in GetCommands())
                foreach (string name in new[] { info.Name }.Concat(info.Aliases))
                {
                    if (!bindings.TryGetValue(name, out var candidates))
                        bindings.Add(name, candidates = new List<CliCommandInfo>());
                    if (!candidates.Contains(info)) candidates.Add(info);
                }
            return bindings;
        }

        internal bool IsAlive(CliCommandInfo info) => (info.Command is CliInputCommand && local.Contains(info)) ||
            (available(info.Host) && info.Host.HasCommand(info.Command) &&
             (hosts() ?? Enumerable.Empty<PMR_BaseSystem>()).Any(host => ReferenceEquals(host, info.Host)));

        internal bool Resolve(string name, out CliCommandInfo info, out string code, out string error)
        {
            info = null;
            if (!Bindings().TryGetValue(name, out var candidates))
            {
                code = "UNKNOWN_COMMAND";
                error = "未知命令。输入 /help 查看可用命令。";
                return false;
            }
            if (candidates.Count != 1)
            {
                code = "AMBIGUOUS_COMMAND";
                error = "CLI 命令存在多个宿主：" + name + "（" + string.Join(" / ", candidates.Select(candidate =>
                    candidate.CommandType.FullName + (candidate.Host != null ? " @ " + HostLabel(candidate.Host) : ""))) +
                    "）。请缩小宿主范围。";
                return false;
            }
            info = candidates[0];
            if (!IsAlive(info))
            {
                code = "HOST_UNAVAILABLE";
                error = "命令宿主未就绪或已注销：" + name + " → " +
                    string.Join(", ", info.HostTypes.Select(type => type.FullName)) + "。不会自动创建 System。";
                return false;
            }
            error = null;
            code = "RESOLVED";
            return true;
        }

        private static string HostLabel(PMR_BaseSystem host)
        {
#if UNITY_6000_3_OR_NEWER
            string id = host.GetEntityId().ToString();
#else
            string id = host.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture);
#endif
            return host.gameObject.scene.name + "/" + host.name + "#" + id;
        }
    }
}
