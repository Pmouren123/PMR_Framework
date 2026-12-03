# PMR Editor 目录

本目录的脚本统一由根目录的 `PMRFrameworkEditor.asmdef` 编译，仅用于 Unity Editor。

框架 `Base/Editor` 下的 `BaseDataWindow`、`BaseGraphWindow`、GraphView 与宿主接口通过 `PMRFrameworkEditor.asmref` 共享此程序集。运行时图数据与驱动在 `Base/Graphs`，属于 `PMRFramework`。图编辑基类的继承、端口与可选黑板约定见 [BaseGraph](../Base/Editor/BaseGraph.md)。

| 目录 | 职责 |
| --- | --- |
| [Build](Build/) | PMR_Setting 项目构建策略、独立平台处理器及构建前校验 |
| [CLIEditorCore](CLIEditorCore/) | CLI 编辑器会话、窗口和桥接 |
| [CreateMultipleMonoScripts](CreateMultipleMonoScripts/) | 批量 C# 脚本创建、模板与 AI 入口 |
| [Diagnostics](Diagnostics/) | System、Model、事件调试面板，数据采集与 AI 查询 |
| [Inspectors](Inspectors/) | 自定义 Inspector 和序列化属性绘制器 |
| [Menus](Menus/) | 框架通用菜单与场景入口创建 |
| [Modules](Modules/) | 模块元数据、JSON 协议、路径、创建与编辑工具 |
| [PMR_PackageManager](PMR_PackageManager/) | 包发现、依赖解析、安装、导入、更新及 `Config/` 配置 |
| [Toolkit](Toolkit/) | 可复用的 Inspector 控件、搜索树窗口、编辑器基类、标签页接口、注入工具和共享文本 |

新增脚本按职责放入对应目录。功能专用菜单随功能目录存放；可选模块自身的编辑器代码放在该模块的 `Editor/` 下。

移动 Unity 资源时同时移动同名 `.meta`，保留 GUID。调整源码路径后同步检查文档、Skill 和测试项目中的引用。目录分类不改变已有类型名称、命名空间或菜单入口。

包管理器通过 `PMR_ModulePackageRegistry.cs` 所在目录定位 `Config/`，其代码与配置需保持相邻。运行时 CLI 仍由框架根目录的 `CLIRunTimeCore/` 及 `PMRFramework` 程序集拥有。
