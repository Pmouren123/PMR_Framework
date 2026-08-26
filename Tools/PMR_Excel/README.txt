PMR Excel 双向转换工具
======================

打开方式:
- PMR_Framework -> Tools -> Excel -> SO 转 Excel
- PMR_Framework -> Tools -> Excel -> Excel 转 SO

Project 窗口选中 ScriptableObject 后，也可通过 Assets -> PMR Excel 快捷导入或导出。

SO 转 Excel
-----------

1. 在 Project 中选择一个或多个 ScriptableObject，并点击“添加当前选择”。
2. 选择 .xlsx 输出路径。
3. 按需设置隐藏字段、脚本引用和显示名称选项。
4. 检查工作簿预览并点击“导出 Excel”。

一个 xlsx 可以包含多个 Sheet，每个 Sheet 对应一个 SO。首列是结构标记，缩进表示嵌套域。

Excel 转 SO
-----------

1. 选择要写入的现有 ScriptableObject。
2. 选择由 PMR 导出的 .xlsx 文件。
3. 检查工作表预览。
4. 点击“导入并覆盖目标 SO”并确认。

导入通过 SerializedObject 写入并支持 Undo。目标资产的字段结构必须与工作簿中的属性路径匹配；无法解析的字段或类型会显示为警告。此面板不会生成 C# 类型，也不会创建新的 ScriptableObject 资产。

工作簿约定
----------

- `$PMR`: 文件格式和版本。
- `$SO`: 当前 Sheet 的 SO 资产域，第二列保存 Assets 路径。
- `$CLASS`: 类或结构体域。
- `$LIST`: 数组或 List 域。
- `$ITEM`: List 元素域，导入时按出现顺序重建下标。
- `$TEMPLATE`: 空 List 的元素结构模板，不参与导入；复制该域并改为 `$ITEM` 可新增元素。
- 标记前每两个空格代表一级嵌套。首列为空的行属于当前最深标记域，后续列依次为字段名、类型和值。
- ObjectReference 使用 Assets/... 路径；Texture2D 还会尝试 Assets/Sprites/{SO名称}。
- 使用“显示名称”导出的列主要用于人工阅读；需要回写时应保留默认属性名。
