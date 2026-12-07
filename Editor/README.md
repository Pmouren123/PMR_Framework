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

## 模块最低 Unity 版本

模块协议 `com.pmr.framework.module` 1.7.0 新增 `module.minUnityVersion`，官方源协议 1.4.0 在每个 source 上保存同名字段，派生模块目录协议升级为 1.3.0。该字段与 PMR `frameworkVersion`、依赖模块的 `version` 分开，例如：

```json
"module": {
    "id": "PMR.Example",
    "codeType": "PMR.Editor.ExampleModule",
    "minUnityVersion": "2022.3"
}
```

在模块创建器、模块编辑器的 Config/Official 页填写“最低 Unity 版本”。新模块默认当前编辑器版本，可根据实际验证结果降低要求；保存时拒绝空值或无效格式。支持 `2022.3`、`6000.4.0`、`6000.5.3f1`，按数字和 `a < b < f < p` 比较。

包管理器详情显示最低版本、当前版本及兼容结果；安装计划检查传递依赖。Git、磁盘、整合包及更新的导入器会在复制或覆盖前检查实际模块 JSON，不兼容时保留原文件。旧模块缺少或留空时显示“未声明”并提示，仍允许安装；没有验证依据时不为旧模块猜填版本。整合包协议不变，版本要求来自所引用模块自身的 JSON。
