# PMR CLI

编辑器窗口: PMR_Framework > CLI 命令行
AI 优先通过此 CLI 与 PMR 框架交互.

## 流程

1. 改代码前: `cl warn`
2. 改代码后: `cl` 验证无新增错误
3. 查询框架: `fw` `pnl` `sys`
4. 改配置: `setting key value`

## 命令

```
编译
  cl [error|warn] [N]    Editor.log 编译日志, 默认30条
日志
  log [error|warn] [N]   运行时日志, 默认20条
  lc                     清空日志缓冲
框架
  fw                     框架状态
  sys [filter]           System列表 (PlayMode)
  mdl [filter]           Model列表 (PlayMode)
  pnl [filter]           UI Panel列表
  panel <id>             Panel详情
配置
  cfg                    查看全部
  cfg <k>                查看单项
  cfg <k> <v>            修改
  可改项: enableModelMgr enableSystemMgr enableFrameworkEvents enableServerNet enableLocalNet transportMode enableAudio enableStorage storagePath cameraAsChild
查询
  scn [N] [filter]       场景层级树+组件参数
  find <name>            模糊搜索GameObject
  sel <path>             Project中定位资源
搭建
  new <名>               创建空GameObject (选中则作为子对象)
  cube/sphere/plane/capsule/cyl/quad <名>  创建基元
  del <名>               删除
  mv <A> <B>             A移到B下
  setpos <名> <x> <y> <z>    世界坐标
  setrot <名> <x> <y> <z>    Euler旋转
  setscale <名> <x> <y> <z>  本地缩放
  addcomp <名> <类型>        添加组件 (如 BoxCollider, Rigidbody)
  setprop <名> <组件> <字段> <值>  设置属性
  save                   保存场景
其他
  ?                      帮助
  cls                    清屏
  ver                    版本
```

## 搭建示例

```
cube Floor
setscale Floor 10 0.1 10
setpos Floor 0 0 0
cube Wall
setpos Wall 0 2 -5
setscale Wall 10 4 0.5
sphere Ball
setpos Ball 0 2 0
addcomp Ball Rigidbody
save
```

## 扩展接口

```csharp
PMR_CLIWindow.RegisterCommand("mypanel", "说明", args => { ... });
PMR_CLIWindow.UnregisterCommand("mypanel");
```
