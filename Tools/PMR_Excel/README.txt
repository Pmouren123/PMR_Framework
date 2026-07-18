PMR_Excel 导表工具
==================

打开方式: 菜单 PMR_Framework -> Excel导表工具

------
Excel 标记规则
------

列 A 为标记列, 不参与数据导入.
数据从列 B 开始读取.

| 列 A          | 列 B 及之后    | 说明                          |
|--------------|---------------|------------------------------|
| ##           | (忽略整行)     | 注释行, 不导入                  |
| $Class       | 类名          | 定义数据类名, B 列为类名          |
| $type-name   | 字段名...     | 定义字段名列表                  |
| $type        | 类型...       | 定义字段类型列表                |
| (空)         | 值...         | 数据行, 共 M 列                |

标记大小写不敏感: $CLASS / $class / $Type 等均可识别.


------
使用流程
------

1. 打开面板, 浏览选择 .xlsx 文件
2. 选择要导入的 Sheet
3. 点击 扫描类型 -> 面板显示字段定义/脚本预览/导入区域
4. (可选) 编辑 SO文件名 和 菜单名
5. 检查脚本预览(C# / SO / JSON 三个 Tab)
6. 配置三个输出目录:
   - 脚本目录: C# 类文件输出位置
   - SO 目录:   ScriptableObject 资产输出位置
   - JSON 目录: JSON 文件输出位置
7. 点击 生成 C#  -> 等待 Unity 编译完成
8. 点击 生成 SO   -> 生成带数据的 ScriptableObject
9. 点击 生成 JSON -> 生成带数据的 JSON 文件


------
面板区域
------

顶部横幅: 工具名称 + 实时统计(类名 | N 条数据)

1. 文件选择: 浏览 Excel / 重新加载
2. Sheet 选择: 下拉列表
3. 扫描按钮: 扫描类型
4. 字段定义: 序号 / 字段名 / 类型 / 示例值
5. 脚本预览(C# / SO / JSON Tab): 可滚动预览即将生成的内容(前 5 行)
6. 导入生成: SO 配置 + 三个输出目录 + 三个生成按钮


------
生成文件示例
------

Excel:
  | A         | B           | C    | D   |
  | $Class    | MonsterData |      |     |
  | $type-name| ID          | Name | HP  |
  | $type     | int         | string| int |
  |           | 1001        | 史莱姆| 100 |

生成 C# (MonsterData.cs):
  [Serializable]
  public class MonsterDataItem
  {
      public int ID;
      public string Name;
      public int HP;
  }
  [CreateAssetMenu(fileName = "MonsterData", menuName = "Excel/MonsterData")]
  public class MonsterData : ScriptableObject
  {
      public List<MonsterDataItem> items = new List<MonsterDataItem>();
  }

生成 SO (MonsterData.asset):
  ScriptableObject 资产, items 列表已填充数据

生成 JSON (MonsterData.json):
  [{"ID":1001, "Name":"史莱姆", "HP":100}]
