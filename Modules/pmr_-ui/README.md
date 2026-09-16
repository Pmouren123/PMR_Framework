# PMR UI

PMR UI 用来创建、注册和管理 Unity 面板。

- 运行时面板统一继承 `PMR_BasePanel`。
- 业务代码只需要调用 `PMR_UI`，不用查找或保存 `PMR_UISystem` 的引用。
- `PMR_UIFader` 是通用淡入淡出器，任意 UI 物体都能用。`PMR_BasePanel` 只提供 Fader 挂槽，不强制绑定。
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

把脚本挂到面板根节点，并制作成 Prefab。需要淡入淡出时，添加 `PMR_UIFader` 并拖到面板的 Fader 挂槽；挂槽留空则普通开启/关闭。

### 3. 注册面板

选中面板根节点，选择：

`GameObject > PMR_Framework > UIPanel工具 > 注册面板`

注册时会弹出分组选择，下方是 UIKit：用来生成继承 `PMR_BasePanel` 的脚本（只声明 UI 引用，不重写父类生命周期），编译后自动挂载。如果物体上已经有面板脚本，可以取消勾选「生成面板脚本」，只完成注册。工具会创建或更新 Panel Database，并保存面板名称和 Prefab。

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
PMR_UI.Open("LoginPanel");                      // 按淡入淡出器设置显示（未启用则普通开启）
PMR_UI.Open("LoginPanel", userData);            // 同时传入数据
PMR_UI.Open("LoginPanel", null, false);         // 本次强制普通开启
PMR_UI.Open("LoginPanel", 0.2f);                // 本次淡入使用 0.2 秒
PMR_UI.Open("LoginPanel", 0.2f,
    UnityEngine.AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)); // 本次淡入使用指定曲线
```

`userData` 会传给 `OnOpen(object userData)`。时长和曲线只影响本次打开，不会修改 Prefab 设置。
`Open` 返回打开后的 `PMR_BasePanel`；打开失败时返回 `null`。

### 关闭面板

```csharp
PMR_UI.Close("LoginPanel");                     // 按淡入淡出器设置关闭（未启用则普通关闭）
PMR_UI.Close("LoginPanel", false);              // 本次强制普通关闭
PMR_UI.Close("LoginPanel", 0.2f);               // 本次淡出使用 0.2 秒
PMR_UI.Close("LoginPanel", 0.2f,
    UnityEngine.AnimationCurve.EaseInOut(0f, 0f, 1f, 1f)); // 本次淡出使用指定曲线
```

### 查询面板

```csharp
PMR_BasePanel panel = PMR_UI.Get("LoginPanel");
bool isOpen = PMR_UI.IsOpen("LoginPanel");
```

找不到面板时，`Get` 返回 `null`，`IsOpen` 返回 `false`。业务代码只用面板名称打开、关闭和查询面板。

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

打开面板时会调用 `Refresh` 并进入对应分类的栈；关闭则出栈。`Open` / `Close` 只影响被操作的那一块面板，不会顺带开关其他面板。同一父节点下的显示顺序与栈一致：全屏 → 弹窗 → 悬浮窗，后进栈的在上面。

## 面板设置

在 `PMR_BasePanel` Inspector 中可以设置：

- Panel Name：面板唯一名称，也是 `PMR_UI.Open` / `Close` 的查找键；空则使用物体名。
- Category：面板分类，只能是「全屏UI」、「弹窗UI」或「悬浮窗」。
- Fader：淡入淡出器挂槽。留空则普通开启/关闭；可指定本物体或其他物体上的 `PMR_UIFader`。

## 淡入淡出器

`PMR_UIFader` 是通用组件，任意 UI 物体都可以挂，不限于面板。需要时在编辑器里添加，再用 `GetComponent` 获取，不要运行时自动补挂。添加组件时会一并带上 `CanvasGroup`。

面板通过挂槽引用淡入淡出器，而不是强制绑定：

- 挂槽留空：普通开启/关闭。
- 禁用组件：显示和隐藏都立即完成。
- 取消勾选「淡入」：普通开启。
- 取消勾选「淡出」：普通关闭。

也可以单独挂到按钮组、HUD、提示条等物体上：

```csharp
using PMR;

PMR_UIFader fader = someUiObject.GetComponent<PMR_UIFader>();
if (fader == null)
    return;

fader.Show();                 // 按组件设置淡入，未启用则立即显示
fader.Hide();                 // 按组件设置淡出，未启用则立即隐藏
fader.Show(false);            // 普通显示
fader.Hide(false);            // 普通隐藏
fader.FadeIn();               // 从当前透明度淡入
fader.FadeOut();              // 从当前透明度淡出
fader.FadeTo(0.5f);           // 过渡到指定透明度
fader.Stop();                 // 中断正在播放的过渡
```

`Hide` 只改变透明度和交互，不会关闭 GameObject。时长和曲线可在 Inspector 里设置，也可以在单次调用时传入。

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
- `PMR_Framework/UI/UI面板配置`：查看和编辑 Panel Database。可创建分组整理面板；分组只在编辑器中使用，运行时按面板名称打开。
- `PMR_Framework/UI/UI排序工具`：调整面板层级和排序。
- `GameObject/PMR_Framework/UIPanel工具/查看已注册面板`：快速查看已注册面板。
