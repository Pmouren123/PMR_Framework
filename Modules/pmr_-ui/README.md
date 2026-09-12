# PMR UI

PMR UI 用来创建、注册和管理 Unity 面板。

- 运行时面板统一继承 `PMR_BasePanel`。
- 业务代码只需要调用 `PMR_UI`，不用查找或保存 `PMR_UISystem` 的引用。
- UIKit 只在编辑器中使用，用来创建面板脚本、注册面板和调整排序。

## 快速上手

### 1. 创建框架入口

在 Unity 菜单中选择：

`GameObject > PMR_Framework > 创建框架入口`

在入口的 `PMR_UISystem` 组件中指定 Panel Database。

### 2. 创建面板脚本

```csharp
using PMR;

public sealed class InventoryPanel : PMR_BasePanel
{
    public override void OnOpen(object userData)
    {
        // 新实例第一次打开时执行，userData 是 Open 传入的数据
    }

    public override void OnClose()
    {
        // 面板真正关闭时执行
    }
}
```

把脚本挂到面板根节点，并制作成 Prefab。面板需要有 `CanvasGroup`，继承 `PMR_BasePanel` 时会自动添加。

### 3. 注册面板

选中面板根节点，选择：

`GameObject > PMR_Framework > UIPanel工具 > 注册面板`

工具会创建或更新 Panel Database，并保存面板的 ID、名称和 Prefab。

### 4. 在代码中使用

```csharp
using PMR;

PMR_UI.Open("InventoryPanel");
PMR_UI.Close("InventoryPanel");
```

`PMR_UI` 会自动取得当前框架中的 UI 系统，不需要手动查找对象或拖引用。

## 面板 API

### 打开面板

```csharp
PMR_UI.Open("PanelId");                         // 使用面板自己的淡入设置
PMR_UI.Open("PanelId", userData);               // 同时传入数据
PMR_UI.Open("PanelId", null, false);            // 立即显示，不播放淡入
PMR_UI.Open("PanelId", 0.2f);                   // 本次淡入使用 0.2 秒
PMR_UI.Open("PanelId", 0.2f,
    UnityEngine.AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)); // 本次淡入使用指定曲线
```

`userData` 会传给 `OnOpen(object userData)`。时长和曲线只影响本次打开，不会修改 Prefab 设置。
`Open` 返回打开后的 `PMR_BasePanel`；打开失败时返回 `null`。

### 关闭面板

```csharp
PMR_UI.Close("PanelId");                        // 使用面板自己的淡出设置
PMR_UI.Close("PanelId", false);                 // 立即关闭
PMR_UI.Close("PanelId", 0.2f);                  // 本次淡出使用 0.2 秒
PMR_UI.Close("PanelId", 0.2f,
    UnityEngine.AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)); // 本次淡出使用指定曲线
```

### 查询面板

```csharp
PMR_BasePanel panel = PMR_UI.Get("PanelId");
bool isOpen = PMR_UI.IsOpen("PanelId");
```

找不到面板时，`Get` 返回 `null`，`IsOpen` 返回 `false`。调用 API 时可以使用 Panel ID、Panel Name 或 Prefab 名称；建议业务代码固定使用 Panel ID。

### 面板生命周期

可在面板脚本中重写以下方法：

| 方法 | 调用时机 |
| --- | --- |
| `OnInit()` | 面板实例创建后调用一次 |
| `OnOpen(object userData)` | 新实例第一次打开时调用 |
| `Refresh(object userData)` | 每次打开时调用，随后面板进入对应分类的 UI 栈 |
| `OnShow()` | 每次面板显示时调用 |
| `OnHide()` | 面板隐藏时调用 |
| `OnClose()` | 面板被关闭并销毁时调用 |

打开面板时会调用 `Refresh` 并进入对应分类的栈；关闭则出栈。全屏 UI 同时只显示栈顶，关闭后恢复上一层；弹窗和悬浮窗叠在上面，不会顶掉全屏。同一父节点下的显示顺序与栈一致：全屏 → 弹窗 → 悬浮窗，后进栈的在上面。

## 面板设置

在 `PMR_BasePanel` Inspector 中可以设置：

- Panel ID：面板的唯一 ID。
- Panel Name：面板显示名称，空则使用物体名。
- Category：面板分类，只能是「全屏UI」、「弹窗UI」或「悬浮窗」。
- Enable Fade：是否使用淡入淡出。
- Fade In/Out Duration：淡入和淡出的默认时长。
- Fade In/Out Curve：淡入和淡出的默认曲线。

## 排序

### UI 和 Sprite 一起排序

给 Canvas 或 SpriteRenderer 添加 `PMR_Sorting`，然后设置相同的 `Sorting Layer`：

```csharp
using PMR;

PMR_Sorting sorting = gameObject.GetComponent<PMR_Sorting>();
sorting.SortingLayerName = "UI";
sorting.Layer = PMR_PanelLayer.Popup;
sorting.Order = 5;

int finalOrder = sorting.SortingOrder; // Popup(100) + Order(5) = 105
```

`Order` 越大越靠前。默认层级区间如下：

| Layer | 起始排序值 |
| --- | ---: |
| `Normal` | 0 |
| `Popup` | 100 |
| `TopMost` | 200 |

Canvas 与 SpriteRenderer 可以交错排序，但要满足以下条件：

- 使用相同的 Unity Sorting Layer。
- Canvas 勾选 `Override Sorting`（添加 `PMR_Sorting` 后会自动设置）。
- Canvas 使用 `World Space` 或 `Screen Space - Camera`。

`Screen Space - Overlay` Canvas 会整体显示在 SpriteRenderer 之上，不能和 Sprite 交错。普通 UGUI 子节点只能在自己的 Canvas 内排序。

### UGUI 子节点排序

同一父节点下，配置了 `PMR_Sorting` 的 UGUI 子节点会按最终排序值从小到大排列；排序值相同则保持原来的兄弟顺序。没有配置 `PMR_Sorting` 的子节点位置不会被改动。

### 排序 API

```csharp
PMR_Sorting.SortChildren(parentTransform); // 重新排列一个父节点下的 UGUI 子节点
PMR_Sorting.ApplyAll();                    // 重新应用当前场景全部排序设置
sorting.ForceApply();                      // 重新应用当前物体的设置
```

## 编辑器工具

- `PMR_Framework/UI/UIKit`：根据 Prefab 创建面板脚本。
- `PMR_Framework/UI/UI面板配置`：查看和编辑 Panel Database。
- `PMR_Framework/UI/UI排序工具`：调整面板层级和排序。
- `GameObject/PMR_Framework/UIPanel工具/查看已注册面板`：快速查看已注册面板。
