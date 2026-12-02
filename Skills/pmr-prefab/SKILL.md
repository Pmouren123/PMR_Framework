---
name: pmr-prefab
description: 制作、整理或审查 PMR 风格的非 UI Unity Prefab，按脚本（Fuctions/Function/Functions/Components）、Renderers、Physics、Effects、OtherPrefabs 划分层级并命名节点。不用于 UI Prefab、面板或 Canvas 的内部结构。
---

# PMR 非 UI Prefab 制作规则

本规范是项目约定，适用于角色、道具、场景物件等非 UI Prefab。UI 不按此规则划分；UI 面板使用已有的 UI 规范。

## 标准层级

五个分组都是 Prefab 本体的直接子节点，彼此并列。脚本分组允许命名为 `Fuctions`、`Function`、`Functions` 或 `Components`，它们表示同一职责；同一本体只选用其中一个，不重复建立。优先沿用现有 Prefab 或项目的命名，下面用最初约定的 `Fuctions` 示意。

```text
Prefab（本体，使用实际物件名）
├── Fuctions（脚本）
│   ├── 脚本名A                 [对应脚本组件，如果存在]
│   └── 脚本名B                 [对应脚本组件，如果存在]
├── Renderers（视觉）
│   ├── Sprite名                [SpriteRenderer + 对应 Sprite]
│   ├── Texture名               [承载对应 Texture 的渲染组件/材质]
│   └── 本体名+Animator名        [Animator]
├── Physics（物理）
│   ├── Collider1（按用途命名）  [Collider / Collider2D]
│   └── Collider2（按用途命名）  [Collider / Collider2D]
├── Effects（效果）
│   ├── Effect1（使用实际效果名）
│   └── Effect2（使用实际效果名）
└── OtherPrefabs（其他 Prefab）
    └── 嵌套Prefab（本体）
        ├── Fuctions
        ├── Renderers
        ├── Physics
        ├── Effects
        └── OtherPrefabs
```

图中的中文解释、组件标记和 `+` 不属于固定节点名；`本体名+Animator名` 表示拼接两者。分组使用空 GameObject，内容节点按下面的规则创建并挂载组件。内容数量取决于实际物件，不为示意节点创建无用途的组件或资源。

## 节点归属与命名

| 分组 | 制作规则 |
| --- | --- |
| 脚本分组（`Fuctions` / `Function` / `Functions` / `Components`，四选一） | 每个功能脚本建立一个空 GameObject，以脚本类名命名。有对应的、可挂载的 MonoBehaviour 时挂载该脚本；只有结构占位时保持为空，不伪造脚本。普通 C# 类、PMR Model/System 等不可挂载类型不作为组件添加。 |
| `Renderers` | Sprite 节点以 Sprite 资源名命名并配置 SpriteRenderer；Texture 节点以 Texture 资源名命名，使用实际需要的渲染组件及材质引用该纹理。Texture 本身是资源，不能直接作为组件挂载。Animator 节点以本体名与 Animator 名拼接命名；有 Controller 时使用其资源名标识该 Animator，否则沿用明确的动画用途名。 |
| `Physics` | 每个碰撞体建立独立节点，按用途命名，例如 `BodyCollider`、`GroundCheckCollider`、`InteractionTrigger`。`Collider1`、`Collider2` 是层级示意，有明确用途时使用用途名。 |
| `Effects` | 每个效果建立独立节点，使用效果名或用途名，例如 `HitFlash`、`DustTrail`。粒子、拖尾等效果组件及其专用子层级放在对应效果节点下。 |
| `OtherPrefabs` | 放置独立物件的嵌套 Prefab 实例，保留 Prefab 连接。每个可编辑的非 UI 嵌套 Prefab，本体内部继续应用相同的五分组规则。 |

组件依赖的子结构归所属内容节点管理，不把动画骨骼、模型网格或效果内部节点强行拆散。第三方或模型导入 Prefab 不为套用规则而随意解包；可用符合本规范的外层 Prefab 包装，并保留其内部必需结构。UI 即使被非 UI Prefab 引用，也不递归套用此规则。

## 制作与整理

1. 先确认目标为非 UI Prefab，再创建或核对本体下的五个并列分组。
2. 按职责创建内容节点，使用真实脚本名、资源名或用途名，配置已有组件与资源，并连接序列化引用。
3. 新建分组使用局部位置零、旋转零、缩放一，具体位置、旋转和尺寸由内容节点表达。
4. 整理已有 Prefab 前，检查脚本的组件查找方式、序列化引用、动画绑定路径及物理组件归属。调整父子关系后验证这些依赖；不要仅为了层级外观破坏运行行为。
5. 保存 Prefab，核对下列验收项。没有实际运行验证时，明确说明验证范围。

### Unity 组件约束

- 脚本搬到 `Fuctions/脚本名` 后，`GetComponent`、`transform` 和碰撞回调的对象上下文可能改变。通过适当的引用或事件转发保持功能；依赖同一 GameObject 的组件不能直接拆开。
- Rigidbody/Rigidbody2D 按实际物理主体放置，必要时保留在本体。`Physics` 下的碰撞体须归属预期刚体；不要为每个碰撞体机械地添加刚体。
- Animator 节点应包含其需要驱动的视觉子结构。已有动画绑定、Avatar、骨骼和 Root Motion 依赖须保持有效；修改层级会改变绑定路径时，先处理并验证绑定。
- 为满足 Unity 必需的组件共址或绑定关系而保留例外时，说明具体节点、原因和验证结果，不静默改变这份规则。

## 验收

- 本体下存在五个并列分组：一个脚本分组（`Fuctions` / `Function` / `Functions` / `Components` 四选一），以及 `Renderers`、`Physics`、`Effects`、`OtherPrefabs`；脚本分组不因别名而重复创建。
- 内容按职责归组，节点已按脚本、资源或用途命名，没有遗留的无意义 `GameObject` 名称。
- 已有脚本正确挂载，没有 Missing Script；所需资源和序列化引用有效。
- 视觉显示、动画绑定、碰撞体与刚体归属在调整后保持正确；功能脚本不依赖已经失效的路径或组件查找。
- 嵌套 Prefab 连接保留，可编辑的非 UI 子 Prefab 递归遵守本规范；UI 结构保持其自身规范。
