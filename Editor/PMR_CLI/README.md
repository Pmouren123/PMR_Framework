# PMR CLI

## 内嵌 CMD

PMR CLI 窗口会启动一个隐藏的 `cmd.exe` 进程，并把标准输出和标准错误流式显示到终端面板。

所有命令都会发送到同一个 CMD 进程，所以 `cd`、`set` 等会话状态会一直保留，直到窗口关闭或点击 `restart` 重启终端。

CMD 会话启动时执行 `chcp 65001`，输出读取也使用 UTF-8。

工具栏快捷命令：

```bat
cls
cd project
dir
dotnet build
restart
```

## 外部调用

其他 Editor 脚本可以直接打开 PMR CLI，并把终端命令发送到这个窗口里的同一个 CMD 会话：

```csharp
using PMR_CLI;

PMR_CLIWindow.OpenOrGet();
PMR_CLIWindow.RunCommand("dir");
PMR_CLIWindow.RunCommand("dotnet build PMRFrameworkEditor.csproj");
PMR_CLIWindow.RunCommands(new[]
{
    "cd /d \"E:\\UnityProject\\PF\"",
    "dir"
});
```

命令会原样发送，不会对 `codex` 或其他可执行文件名做特殊改写。

编辑器窗口路径：`PMR_Framework > Tools > CLI 命令行`

## 原有 PMR 命令

窗口仍保留原来的 PMR 伪命令注册接口：

```csharp
PMR_CLIWindow.RegisterCommand("mypanel", "说明", args => { });
PMR_CLIWindow.UnregisterCommand("mypanel");
```

这些接口用于扩展 PMR CLI 内部命令；需要执行真实终端命令时，请使用 `RunCommand` 或 `RunCommands`。
