using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PMR_Command;

namespace PMR
{
    /// <summary>A UI-independent local CLI session. Only explicitly exposed, hosted Commands are dispatched.</summary>
    public sealed class PMR_CliSession : IDisposable
    {
        private const int HistoryLimit = 200;
        public const int UndoHistoryLimit = CommandHistory<CliCommandInfo>.DefaultLimit;
        public const int HelpPageSize = 10;
        private readonly CommandHistory<CliCommandInfo> undoHistory = new CommandHistory<CliCommandInfo>(UndoHistoryLimit);
        public int UndoCount => undoHistory.Count;
        public string NextUndo => undoHistory.Latest?.Context.Name ?? string.Empty;
        private readonly Func<bool> authority;
        private readonly CliCommandRegistry registry;
        private readonly ICliCommandInvoker invoker;
        private readonly List<CliCommandInfo> local = new List<CliCommandInfo>();
        private readonly List<CliCommandInfo> additionalLocalCommands = new List<CliCommandInfo>();
        private readonly List<string> history = new List<string>();
        private readonly List<CliLogEntry> logs = new List<CliLogEntry>();
        public IReadOnlyList<CliLogEntry> Logs => logs;
        private bool authorityEnabled;
        private int generation;
        private bool disposed;
        private CliExecutionResult activeExecution;
        public CliExecutionResult LastExecution { get; private set; }

        internal PMR_CliSession(Func<IEnumerable<PMR_BaseSystem>> systems, Func<bool> isAuthority,
            Func<PMR_BaseSystem, bool> hostAvailable, ICliCommandInvoker invoker)
        {
            authority = isAuthority ?? (() => false);
            registry = new CliCommandRegistry(systems, hostAvailable, local);
            this.invoker = invoker;
            Reset();
        }

        public event Action<string> Output;
        public event Action<CliLogEntry> Logged;
        public event Action Changed;
        internal event Action<PMR_CliSession> Disposed;
        internal Func<Type, string, string> ResolveLocalArguments { get; set; }
        public IReadOnlyList<string> History => history;
        public bool IsAuthority => !disposed && authority();
        public bool AuthorityEnabled => authorityEnabled && IsAuthority;
        public bool Busy { get; private set; }
        public bool IsDisposed => disposed;
        public Task Pending { get; private set; } = Task.CompletedTask;
        // Optional bridge for a surrounding chat transcript. Neither the module nor Commands know its UI.
        public Func<string[]> ClearExternalHistory { get; set; }
        public Action<string[]> RestoreExternalHistory { get; set; }

        public void Reset()
        {
            if (disposed) return;
            if (activeExecution != null && !activeExecution.Completed)
                Complete(activeExecution, "SESSION_RESET", "CLI 会话已重置，忽略此前执行的完成反馈。", false);
            generation++;
            undoHistory.Clear();
            authorityEnabled = false;
            Busy = false;
            Pending = Task.CompletedTask;
            ResetLocalCommands();
        }

        /// <summary>Editor adapter supplies its own local commands; runtime channels never receive them.</summary>
        internal void SetLocalCommands(IEnumerable<CliCommandInfo> commands)
        {
            if (disposed) return;
            var entries = commands?.ToArray() ?? Array.Empty<CliCommandInfo>();
            if (entries.Any(entry => entry == null || !(entry.Command is CliInputCommand)))
                throw new ArgumentException("Local CLI entries must contain a CliInputCommand instance.", nameof(commands));
            additionalLocalCommands.Clear();
            additionalLocalCommands.AddRange(entries);
            Reset();
        }

        private void ResetLocalCommands()
        {
            local.Clear();
            local.Add(new CliCommandInfo(new CliHelpCommand(), "help", CliHelpCommand.Hint, "分页查看命令和分类", "帮助"));
            local.Add(new CliCommandInfo(new CliUndoCommand(), "undo", "", "撤回上一条命令，最多保存 5 条", "撤销"));
            local.Add(new CliCommandInfo(new CliClearCommand(), "clear", "", "清除当前控制台记录", "清屏"));
            local.Add(new CliCommandInfo(new CliAuthorityCommand(), "gm", "<-1|0>", "-1 开启调试权限；0 关闭"));
            local.AddRange(additionalLocalCommands);
            Changed?.Invoke();
        }

        public void SetAuthorityEnabled(bool enabled)
        {
            authorityEnabled = enabled && IsAuthority;
            Changed?.Invoke();
        }

        public void Write(string message, CliLogLevel level = CliLogLevel.Info)
        {
            if (disposed || string.IsNullOrWhiteSpace(message)) return;
            history.Add(message);
            var entry = new CliLogEntry(message, level);
            logs.Add(entry);
            TrimHistory();
            Logged?.Invoke(entry);
            Output?.Invoke(message);
            Changed?.Invoke();
        }

        public sealed class HistorySnapshot
        {
            internal string[] Messages;
            internal string[] External;
            internal CliLogEntry[] Logs;
        }

        public HistorySnapshot ClearHistory()
        {
            var snapshot = new HistorySnapshot { Messages = history.ToArray(), Logs = logs.ToArray(), External = ClearExternalHistory?.Invoke() };
            history.Clear();
            logs.Clear();
            Changed?.Invoke();
            return snapshot;
        }

        public void RestoreHistory(HistorySnapshot snapshot)
        {
            if (snapshot == null) return;
            history.InsertRange(0, snapshot.Messages);
            logs.InsertRange(0, snapshot.Logs);
            TrimHistory();
            if (snapshot.External != null) RestoreExternalHistory?.Invoke(snapshot.External);
            Changed?.Invoke();
        }

        private void TrimHistory()
        {
            if (history.Count > HistoryLimit) history.RemoveRange(0, history.Count - HistoryLimit);
            if (logs.Count > HistoryLimit) logs.RemoveRange(0, logs.Count - HistoryLimit);
        }

        public IReadOnlyList<CliCommandInfo> GetCommands() => disposed ? Array.Empty<CliCommandInfo>() : registry.GetCommands();
        public IReadOnlyList<CliCommandInfo> GetAvailableCommands() => GetCommands().Where(Alive).ToArray();
        private bool Allowed(CliCommandInfo info) => !info.RequiresAuthority || AuthorityEnabled;
        private bool Alive(CliCommandInfo info) => !disposed && registry.IsAlive(info);
        private bool Resolve(string name, out CliCommandInfo info, CliExecutionResult result)
        {
            if (registry.Resolve(name, out info, out string code, out string error)) return true;
            Complete(result, code, error);
            return false;
        }

        /// <summary>Returns false for ordinary text. Commands always start with '/'.</summary>
        public bool TryHandle(string input)
        {
            if (disposed) return false;
            if (string.IsNullOrEmpty(input) || !input.StartsWith("/", StringComparison.Ordinal)) return false;
            Dispatch(input);
            return true;
        }

        public CliExecutionResult Dispatch(string input)
        {
            var result = new CliExecutionResult();
            LastExecution = result;
            if (disposed) return Complete(result, "SESSION_DISPOSED", "CLI 会话已释放。", false);
            if (string.IsNullOrEmpty(input) || !input.StartsWith("/", StringComparison.Ordinal))
                return Complete(result, "NOT_COMMAND", "CLI 命令须以 / 开头。");
            string body = input.Substring(1).Trim();
            int split = body.IndexOfAny(new[] { ' ', '\t' });
            string name = split < 0 ? body : body.Substring(0, split);
            string arguments = split < 0 ? string.Empty : body.Substring(split + 1).Trim();
            try
            {
                // Only the explicit '/Tag Help [page]' form enters a category. Other
                // inputs still resolve by command/alias when a command shares a tag.
                string[] helpParts = arguments.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (helpParts.Length > 0 && IsHelpName(helpParts[0]) &&
                    GetAvailableCommands().Any(info => Allowed(info) && info.Tag.Length > 0 &&
                        string.Equals(info.Tag, name, StringComparison.OrdinalIgnoreCase)))
                {
                    arguments = name + (helpParts.Length > 1 ? " " + string.Join(" ", helpParts.Skip(1)) : string.Empty);
                    name = "help";
                }
                if (!Resolve(name, out var binding, result)) return result;
                if (!Allowed(binding)) return Complete(result, "AUTHORITY_REQUIRED", "需要控制端开启调试权限：/gm -1");
                if (Busy || undoHistory.IsUndoing) return Complete(result, "BUSY", "上一条命令仍在执行，请稍候。");
                if (binding.Command is CliUndoCommand) return Undo(arguments);
                activeExecution = result;
                Pending = Execute(binding, arguments, result);
            }
            catch (Exception error) { Complete(result, "DISPATCH_FAILED", "命令注册或执行失败：" + error.Message); }
            return result;
        }

        internal CliExecutionResult DispatchHosted(PMR_BaseSystem host, ICommand command, Action invoke)
        {
            var result = new CliExecutionResult();
            LastExecution = result;
            if (disposed) return Complete(result, "SESSION_DISPOSED", "CLI 会话已释放。", false);
            if (Busy || undoHistory.IsUndoing) return Complete(result, "BUSY", "上一条命令仍在执行，请稍候。");
            var info = new CliCommandInfo(host, command);
            if (!Alive(info)) return Complete(result, "HOST_UNAVAILABLE", "命令宿主已失效或不在当前作用域。");
            if (!Allowed(info)) return Complete(result, "AUTHORITY_REQUIRED", "命令权限已失效。");
            activeExecution = result;
            Pending = Execute(info, string.Empty, result, invoke);
            return result;
        }

        private async Task Execute(CliCommandInfo info, string arguments, CliExecutionResult result, Action invoke = null)
        {
            int executionGeneration = generation;
            var command = info.Command as BaseCommand;
            int registrationVersion = command?.RegistrationVersion ?? 0;
            Busy = true;
            using var outputScope = CliOutput.Begin((message, level) =>
            {
                if (!disposed && executionGeneration == generation && !result.Completed) Write(message, level);
            });
            try
            {
                if (!Alive(info)) { Complete(result, "HOST_UNAVAILABLE", "命令宿主已失效。"); return; }
                if (!Allowed(info)) { Complete(result, "AUTHORITY_REQUIRED", "命令权限已失效。"); return; }
                using var execution = await CommandExecutor.ExecuteAsync(info.Command, () =>
                {
                    if (info.Command is CliInputCommand input)
                        input.Execute(new CliContext(this, ResolveLocalArguments?.Invoke(info.CommandType, arguments) ?? arguments));
                    else if (invoke != null) invoke();
                    else invoker.Execute(info, arguments);
                });
                if (executionGeneration != generation) return;
                if (!Alive(info) || (command != null && command.RegistrationVersion != registrationVersion))
                { Complete(result, "HOST_UNAVAILABLE", "命令宿主已注销，忽略执行结果：" + info.Name); return; }
                if (!Allowed(info)) { Complete(result, "AUTHORITY_REQUIRED", "调试权限已失效：" + info.Name); return; }
                result.HasBusinessResult = execution.HasBusinessResult;
                result.BusinessSucceeded = execution.BusinessSucceeded;
                string code = result.HasBusinessResult ? result.BusinessSucceeded ? "SUCCEEDED" : "COMMAND_REJECTED" : "INVOKED";
                undoHistory.Record(execution, info);
                Complete(result, code, code == "COMMAND_REJECTED" ? "命令未成功：" + info.Name + "，请查看业务提示。" : "已调用：" + info.Name,
                    !(info.Command is CliInputCommand) || additionalLocalCommands.Contains(info));
            }
            catch (Exception error)
            {
                if (executionGeneration == generation) Complete(result,
                    error is CommandHostUnavailableException ? "HOST_UNAVAILABLE" : error is CommandBusyException ? "BUSY" :
                    error is ArgumentException || error is FormatException || error is OverflowException ? "INVALID_ARGUMENT" : "INVOCATION_FAILED",
                    "命令失败：" + error.Message + "\n用法：" + info.Usage);
            }
            finally
            {
                if (executionGeneration == generation) { Busy = false; Changed?.Invoke(); }
            }
        }

        private CliExecutionResult Complete(CliExecutionResult result, string code, string message, bool publish = true)
        {
            result.Code = code;
            result.Message = message;
            result.Completed = true;
            if (publish) Write(message, CliLogEntry.LevelForCode(code));
            return result;
        }

        public CliExecutionResult Undo(string name = "")
        {
            var result = new CliExecutionResult();
            LastExecution = result;
            int undoGeneration = generation;
            bool locked = false;
            try
            {
                if (disposed) return Complete(result, "SESSION_DISPOSED", "CLI 会话已释放。", false);
                if (!string.IsNullOrWhiteSpace(name)) return Complete(result, "INVALID_ARGUMENT", "用法：/undo；只能撤回上一条命令，不能指定命令名。");
                if (Busy || undoHistory.IsUndoing) return Complete(result, "BUSY", "请等待当前命令完成后再撤销。");
                if (undoHistory.Count == 0) return Complete(result, "UNDO_EMPTY", "没有可撤销的命令（最多保存最近 5 条）。");
                var entry = undoHistory.Latest;
                var info = entry.Context;
                if (!Alive(info)) return Complete(result, "HOST_UNAVAILABLE", "上一条命令的宿主已失效，不能撤销。");
                if (!Allowed(info)) return Complete(result, "AUTHORITY_REQUIRED", "命令权限已失效。");
                if (!entry.SupportsUndo) return Complete(result, "UNDO_UNSUPPORTED", "上一条命令不支持撤销：" + info.Name + "。不能跳过它撤销更早的命令。");
                Busy = true;
                locked = true;
                result.HasBusinessResult = true;
                using (CliOutput.Begin((message, level) =>
                {
                    if (!disposed && undoGeneration == generation && !result.Completed) Write(message, level);
                })) result.BusinessSucceeded = undoHistory.TryUndo() == CommandUndoResult.Succeeded;
                if (generation != undoGeneration) return Complete(result, disposed ? "SESSION_DISPOSED" : "SESSION_RESET", "撤销期间 CLI 已重置，忽略此前反馈。", false);
                if (!result.BusinessSucceeded) return Complete(result, "UNDO_REJECTED", "上一条命令当前无法撤销：" + info.Name + "，记录仍保留。");
                return Complete(result, "SUCCEEDED", "已撤销：" + info.Name);
            }
            catch (Exception error) { return Complete(result, "UNDO_FAILED", error.Message); }
            finally { if (locked && undoGeneration == generation) { Busy = false; Changed?.Invoke(); } }
        }

        public string GetHelp() => GetHelp(1);

        /// <summary>Top level contains untagged Commands and category entries. Categories are paged too.</summary>
        public string GetHelp(int page, string tag = null)
        {
            if (page < 1) throw new ArgumentException("页码必须是正整数。");
            var commands = GetAvailableCommands().Where(Allowed).ToArray();
            tag = tag?.Trim();
            var entries = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrEmpty(tag))
            {
                foreach (var info in commands.Where(info => info.Tag.Length == 0))
                    entries.Add(new KeyValuePair<string, string>(info.Name, HelpLine(info)));
                foreach (var group in commands.Where(info => info.Tag.Length > 0).GroupBy(info => info.Tag, StringComparer.OrdinalIgnoreCase))
                    entries.Add(new KeyValuePair<string, string>(group.Key,
                        "/" + group.Key + " Help — 分类（" + group.Count() + " 条命令）"));
            }
            else
            {
                var matching = commands.Where(info => string.Equals(info.Tag, tag, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matching.Length == 0) throw new ArgumentException("没有可查看的命令分类：" + tag + "。输入 /help 查看菜单。");
                tag = matching[0].Tag;
                foreach (var info in matching)
                    entries.Add(new KeyValuePair<string, string>(info.Name, HelpLine(info)));
            }
            int pages = Math.Max(1, (entries.Count + HelpPageSize - 1) / HelpPageSize);
            if (page > pages) throw new ArgumentException("页码超出范围：共 " + pages + " 页。");
            string prefix = string.IsNullOrEmpty(tag) ? "/help" : "/" + tag + " Help";
            var lines = new List<string> { (string.IsNullOrEmpty(tag) ? "命令菜单" : tag + " 命令") +
                " — 第 " + page + "/" + pages + " 页（共 " + entries.Count + " 项，每页 " + HelpPageSize + " 项）" };
            lines.AddRange(entries.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Value, StringComparer.Ordinal).Skip((page - 1) * HelpPageSize).Take(HelpPageSize).Select(entry => entry.Value));
            var navigation = new List<string>();
            if (page > 1) navigation.Add("上一页：" + prefix + " " + (page - 1));
            if (page < pages) navigation.Add("下一页：" + prefix + " " + (page + 1));
            if (!string.IsNullOrEmpty(tag)) navigation.Add("返回：/help");
            if (navigation.Count > 0) lines.Add(string.Join("　", navigation));
            return string.Join("\n", lines);
        }

        private string HelpLine(CliCommandInfo info) => info.Usage + " — " + info.Description +
            (info.Aliases.Length == 0 ? string.Empty : "（" + string.Join(" / ", info.Aliases) + "）");

        private static bool IsHelpName(string name) => string.Equals(name, "help", StringComparison.OrdinalIgnoreCase) || name == "帮助";

        public string[] Suggestions(string input)
        {
            if (disposed || string.IsNullOrEmpty(input) || !input.StartsWith("/")) return Array.Empty<string>();
            string prefix = input.Substring(1);
            var commands = GetAvailableCommands().Where(Allowed).ToArray();
            var categories = commands.Where(info => info.Tag.Length > 0)
                .Select(info => info.Tag).Distinct(StringComparer.OrdinalIgnoreCase).Select(tag => "/" + tag + " Help");
            var names = prefix.Any(char.IsWhiteSpace) ? Enumerable.Empty<string>() :
                commands.SelectMany(info => new[] { info.Name }.Concat(info.Aliases)).Select(name => "/" + name);
            return names.Concat(categories).Where(name => name.Substring(1).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public void Dispose()
        {
            if (disposed) return;
            Reset();
            if (activeExecution != null && activeExecution.Code == "SESSION_RESET")
                Complete(activeExecution, "SESSION_DISPOSED", "CLI 会话已释放。", false);
            disposed = true;
            local.Clear();
            additionalLocalCommands.Clear();
            history.Clear();
            logs.Clear();
            Output = null;
            Logged = null;
            Changed = null;
            ClearExternalHistory = null;
            RestoreExternalHistory = null;
            Disposed?.Invoke(this);
            ResolveLocalArguments = null;
            Disposed = null;
        }
    }
}
