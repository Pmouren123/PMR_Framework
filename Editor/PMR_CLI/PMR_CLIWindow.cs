using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using PMR;
using PMR_Model;
using PMR_System;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PMR_CLI
{
    /// <summary>
    /// PMR CLI 命令行工具, 供 AI 在编辑器环境下通过文本命令与 PMR 框架交互
    /// </summary>
    public class PMR_CLIWindow : EditorWindow
    {
        private const string Version = "1.0";
    private const int MaxLogChars = 50000;
    private const int MaxConsoleEntries = 200;

    private string inputText = "";
    private string outputText = "";
    private Vector2 outputScroll;
    private bool scrollToEnd;

    private readonly List<string> history = new List<string>();
    private int historyPos = -1;

    private readonly Dictionary<string, CommandHandler> commands = new Dictionary<string, CommandHandler>();

    private readonly List<ConsoleEntry> consoleBuffer = new List<ConsoleEntry>();
    private readonly Queue<string> cmdOutputQueue = new Queue<string>();
    private Process cmdProcess;
    private bool cmdRunning;

    // 美化样式
    private GUIStyle _terminalStyle;
    private GUIStyle _inputStyle;
    private GUIStyle _promptStyle;
    private GUIStyle _headerStyle;
    private GUIStyle _quickBtnStyle;
    private GUIStyle _statusStyle;
    private int _errCount;
    private int _warnCount;
    private int _logCount;

        private struct ConsoleEntry
        {
            public string message;
            public string stackTrace;
            public LogType type;
        }

        private delegate void CommandHandler(string[] args);

        // ---- 外部面板注册接口 ----
        private struct ExternalCommand
        {
            public string name;
            public string description;
            public Action<string[]> handler;
        }

        private static readonly List<ExternalCommand> s_externalCommands = new List<ExternalCommand>();

        /// <summary>
        /// 注册外部命令, 供其他 Editor 面板扩展 CLI 功能
        /// </summary>
        /// <param name="name">命令名 (小写, 如 "mypanel")</param>
        /// <param name="description">帮助说明</param>
        /// <param name="handler">回调: void(string[] args)</param>
        public static void RegisterCommand(string name, string description, Action<string[]> handler)
        {
            name = name.ToLowerInvariant();
            // 去重
            s_externalCommands.RemoveAll(c => c.name == name);
            s_externalCommands.Add(new ExternalCommand
            {
                name = name,
                description = description,
                handler = handler
            });
        }

        public static void UnregisterCommand(string name)
        {
            name = name.ToLowerInvariant();
            s_externalCommands.RemoveAll(c => c.name == name);
        }

        public static int RunBatchCommand(string input, out string output)
        {
            var window = CreateInstance<PMR_CLIWindow>();
            try
            {
                window.RegisterCommands();
                window.MergeExternalCommands();
                bool success = window.Execute(input);
                output = window.outputText;
                return success ? 0 : 1;
            }
            finally
            {
                DestroyImmediate(window);
            }
        }

        // 将外部命令合并到实例字典
        private void MergeExternalCommands()
        {
            foreach (var ec in s_externalCommands)
            {
                // 不覆盖内置命令
                if (!commands.ContainsKey(ec.name))
                {
                    commands[ec.name] = args => ec.handler(args);
                }
            }
        }

        [MenuItem("PMR_Framework/Tools/CLI 命令行")]
        public static void Open()
        {
            OpenOrGet();
        }

        public static PMR_CLIWindow OpenOrGet()
        {
            var window = GetWindow<PMR_CLIWindow>("PMR CLI");
            window.minSize = new Vector2(500, 350);
            window.Show();
            return window;
        }

        public static void RunCommand(string command)
        {
            var window = OpenOrGet();
            window.RunCmdLine(command);
        }

        public static void RunCommands(IEnumerable<string> commandLines)
        {
            if (commandLines == null)
                return;

            var window = OpenOrGet();
            foreach (string commandLine in commandLines)
            {
                window.RunCmdLine(commandLine);
            }
        }

        private void OnEnable()
        {
            RegisterCommands();
            MergeExternalCommands();
            Application.logMessageReceived += OnConsoleLog;
            EditorApplication.update += FlushCmdOutput;
            StartCmd();
            AppendLine("[PMR CLI v" + Version + "] 输入 'help' 查看可用命令");
        }
        private void OnDisable()
        {
            StopCmd();
            EditorApplication.update -= FlushCmdOutput;
            Application.logMessageReceived -= OnConsoleLog;
        }

        private void OnGUI()
        {
            InitStyles();

            // === Header ===
            DrawHeader();

            // === 快捷按钮 ===
            DrawQuickBar();

            // === 输出区域 ===
            DrawTerminal();

            // === 输入区域 ===
            DrawInputBar();

            if (scrollToEnd)
            {
                outputScroll.y = float.MaxValue;
                scrollToEnd = false;
                Repaint();
            }

            // 自动聚焦
            if (Event.current.type == EventType.Layout)
            {
                GUI.FocusControl("CLI_InputField");
            }

            // 键盘事件
            if (Event.current.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "CLI_InputField")
            {
                switch (Event.current.keyCode)
                {
                    case KeyCode.Return:
                    case KeyCode.KeypadEnter:
                        RunCmdLine(inputText);
                        Event.current.Use();
                        break;
                    case KeyCode.UpArrow:
                        NavigateHistory(-1);
                        Event.current.Use();
                        break;
                    case KeyCode.DownArrow:
                        NavigateHistory(1);
                        Event.current.Use();
                        break;
                }
            }
        }

        private void InitStyles()
        {
            if (_terminalStyle != null) return;

            _terminalStyle = new GUIStyle(EditorStyles.textArea)
            {
                richText = true,
                wordWrap = true,
                font = Font.CreateDynamicFontFromOSFont("Consolas", 13),
                normal = { textColor = new Color(0.82f, 0.88f, 0.82f) }
            };

            _inputStyle = new GUIStyle(EditorStyles.textField)
            {
                font = Font.CreateDynamicFontFromOSFont("Consolas", 13),
                normal = { textColor = new Color(0.9f, 0.9f, 0.7f) },
                focused = { textColor = Color.white }
            };

            _promptStyle = new GUIStyle(EditorStyles.label)
            {
                font = Font.CreateDynamicFontFromOSFont("Consolas", 13),
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.3f, 0.85f, 0.3f) },
                fixedWidth = 24
            };

            _headerStyle = new GUIStyle(EditorStyles.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.7f, 0.7f, 0.7f) },
                alignment = TextAnchor.MiddleLeft
            };

            _quickBtnStyle = new GUIStyle(EditorStyles.miniButton)
            {
                fontSize = 10,
                font = Font.CreateDynamicFontFromOSFont("Consolas", 10),
                fixedHeight = 20,
                margin = new RectOffset(1, 1, 0, 0)
            };

            _statusStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 10,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleRight,
                richText = true
            };
        }

        private void DrawHeader()
        {
            var headerRect = EditorGUILayout.GetControlRect(false, 22);
            EditorGUI.DrawRect(headerRect, new Color(0.14f, 0.14f, 0.14f));

            var titleRect = new Rect(headerRect.x + 8, headerRect.y + 2, 100, 18);
            EditorGUI.LabelField(titleRect, "PMR CLI", new GUIStyle(_headerStyle) { fontSize = 12 });

            var verRect = new Rect(headerRect.x + 80, headerRect.y + 4, 60, 16);
            EditorGUI.LabelField(verRect, $"v{Version}", new GUIStyle(_statusStyle) { normal = { textColor = new Color(0.4f, 0.7f, 0.4f) } });

            var rightRect = new Rect(headerRect.x + headerRect.width - 260, headerRect.y + 3, 252, 18);
            string statusText = $"<color=#FF6666>E:{_errCount}</color>  <color=#FFBB33>W:{_warnCount}</color>  <color=#AAAAAA>L:{_logCount}</color>";
            EditorGUI.LabelField(rightRect, statusText, _statusStyle);
        }

        private void DrawQuickBar()
        {
            var barRect = EditorGUILayout.GetControlRect(false, 22);
            EditorGUI.DrawRect(barRect, new Color(0.18f, 0.18f, 0.18f));

            float btnW = 48;
            float x = barRect.x + 4;
            float y = barRect.y + 1;

            if (GUI.Button(new Rect(x, y, btnW, 20), "cls", _quickBtnStyle)) RunCmdLine("cls");
            x += btnW + 2;
            if (GUI.Button(new Rect(x, y, btnW + 24, 20), "cd project", _quickBtnStyle)) RunCmdLine("cd /d \"" + Directory.GetCurrentDirectory() + "\"");
            x += btnW + 26;
            if (GUI.Button(new Rect(x, y, btnW, 20), "dir", _quickBtnStyle)) RunCmdLine("dir");
            x += btnW + 2;
            if (GUI.Button(new Rect(x, y, btnW + 36, 20), "dotnet build", _quickBtnStyle)) RunCmdLine("dotnet build PMRFrameworkEditor.csproj");
            x += btnW + 38;
            if (GUI.Button(new Rect(x, y, btnW + 8, 20), "restart", _quickBtnStyle)) RestartCmd();
        }

        private void DrawTerminal()
        {
            var bgRect = EditorGUILayout.GetControlRect(false, GUILayout.ExpandHeight(true));
            bgRect = new Rect(bgRect.x, bgRect.y - 2, bgRect.width, bgRect.height + 2);
            EditorGUI.DrawRect(bgRect, new Color(0.08f, 0.10f, 0.08f));

            var scrollRect = new Rect(bgRect.x + 4, bgRect.y + 4, bgRect.width - 8, bgRect.height - 8);
            outputScroll = GUI.BeginScrollView(scrollRect, outputScroll, 
                new Rect(0, 0, scrollRect.width - 16, _terminalStyle.CalcHeight(new GUIContent(outputText), scrollRect.width - 16)));

            GUI.Label(new Rect(0, 0, scrollRect.width - 16, _terminalStyle.CalcHeight(new GUIContent(outputText), scrollRect.width - 16)),
                outputText, _terminalStyle);

            GUI.EndScrollView();
        }

        private void DrawInputBar()
        {
            var barRect = EditorGUILayout.GetControlRect(false, 24);
            EditorGUI.DrawRect(barRect, new Color(0.12f, 0.12f, 0.12f));

            var promptRect = new Rect(barRect.x + 6, barRect.y + 4, 18, 18);
            EditorGUI.LabelField(promptRect, ">", _promptStyle);

            var inputRect = new Rect(barRect.x + 28, barRect.y + 2, barRect.width - 80, 20);
            GUI.SetNextControlName("CLI_InputField");
            inputText = GUI.TextField(inputRect, inputText, _inputStyle);

            var btnRect = new Rect(barRect.x + barRect.width - 46, barRect.y + 2, 40, 20);
            if (GUI.Button(btnRect, "Run", EditorStyles.miniButtonRight))
                RunCmdLine(inputText);
        }

        #region Command Registry

        private void RegisterCommands()
        {
            // 基础
            commands["help"] = CmdHelp;
            commands["?"] = CmdHelp;
            commands["clear"] = CmdClear;
            commands["cls"] = CmdClear;
            commands["version"] = CmdVersion;
            commands["ver"] = CmdVersion;

            // 框架状态
            commands["framework"] = CmdFramework;
            commands["fw"] = CmdFramework;

            // System
            commands["systems"] = CmdSystems;
            commands["sys"] = CmdSystems;

            // Model
            commands["models"] = CmdModels;
            commands["mdl"] = CmdModels;

            // Panel
            commands["panels"] = CmdPanels;
            commands["pnl"] = CmdPanels;
            commands["panel"] = CmdPanelDetail;

            // 配置
            commands["setting"] = CmdSetting;
            commands["cfg"] = CmdSetting;

            // 场景 & 查找
            commands["scene"] = CmdScene;
            commands["scn"] = CmdScene;
            commands["find"] = CmdFind;
            commands["select"] = CmdSelect;
            commands["sel"] = CmdSelect;

            // Console 日志
            commands["console"] = CmdConsole;
            commands["log"] = CmdConsole;
            commands["logclear"] = CmdLogClear;
            commands["lc"] = CmdLogClear;

            // 编译日志 (读取 Editor.log)
            commands["complog"] = CmdCompLog;
            commands["cl"] = CmdCompLog;

            // CLI 测试
            commands["test"] = CmdTest;

            // 场景搭建
            commands["new"] = CmdNewGO;
            commands["cube"] = args => CreatePrimitive(args, PrimitiveType.Cube);
            commands["sphere"] = args => CreatePrimitive(args, PrimitiveType.Sphere);
            commands["plane"] = args => CreatePrimitive(args, PrimitiveType.Plane);
            commands["capsule"] = args => CreatePrimitive(args, PrimitiveType.Capsule);
            commands["cyl"] = args => CreatePrimitive(args, PrimitiveType.Cylinder);
            commands["quad"] = args => CreatePrimitive(args, PrimitiveType.Quad);
            commands["del"] = CmdDeleteGO;
            commands["mv"] = CmdMoveUnder;
            commands["setpos"] = CmdSetPos;
            commands["setrot"] = CmdSetRot;
            commands["setscale"] = CmdSetScale;
            commands["addcomp"] = CmdAddComp;
            commands["setprop"] = CmdSetProp;
            commands["save"] = CmdSaveScene;
        }

        #endregion

        #region Command Implementations

        private void CmdHelp(string[] args)
        {
            AppendLine("===== PMR CLI 命令列表 =====");
            AppendLine("");
            AppendLine("  help / ?                   显示帮助");
            AppendLine("  clear / cls                清屏");
            AppendLine("  version / ver              框架版本");
            AppendLine("");
            AppendLine("  framework / fw             框架运行状态");
            AppendLine("  systems / sys [filter]     System 列表");
            AppendLine("  models / mdl [filter]      Model 列表");
            AppendLine("");
            AppendLine("  panels / pnl [filter]      已注册 Panel 列表");
            AppendLine("  panel <id>                 查看 Panel 详情");
            AppendLine("");
            AppendLine("  setting / cfg              查看框架配置");
            AppendLine("  setting <key>              查看指定配置项");
            AppendLine("  setting <key> <value>      修改配置项");
            AppendLine("");
            AppendLine("  scene / scn [N] [filter]    场景层级树");
            AppendLine("  find <name>                按名称查找 GameObject");
            AppendLine("  select / sel <path>        选中指定资源路径");
            AppendLine("");
            AppendLine("--- 场景搭建 ---");
            AppendLine("  new <名>                   创建空GameObject (若选中则作为子对象)");
            AppendLine("  cube/sphere/plane/capsule/cyl/quad <名>  创建基元");
            AppendLine("  del <名>                   删除GameObject");
            AppendLine("  mv <A> <B>                 A移动到B下");
            AppendLine("  setpos <名> <x> <y> <z>    世界坐标");
            AppendLine("  setrot <名> <x> <y> <z>    Euler旋转");
            AppendLine("  setscale <名> <x> <y> <z>  本地缩放");
            AppendLine("  addcomp <名> <类型>        添加组件 (如 Rigidbody, BoxCollider)");
            AppendLine("  setprop <名> <组件> <属性> <值>  设置属性 (如 setprop Player BoxCollider isTrigger true)");
            AppendLine("  save                       保存场景");
            AppendLine("");
            AppendLine("  log / console [N]          查看 Console 日志");
            AppendLine("  log [error|warn|log] [N]   按类型过滤日志");
            AppendLine("  logclear / lc              清空日志缓冲区");
            AppendLine("  complog / cl [error|warn] [N]  编译日志 (读取 Editor.log)");
            AppendLine("");
            AppendLine("  test list [group]             列出所有 [PMR_CLITest] 测试");
            AppendLine("  test run <name>               执行指定测试");
            AppendLine("  test run all [group]          执行所有测试 (可选分组)");

            // 外部注册命令
            if (s_externalCommands.Count > 0)
            {
                AppendLine("");
                AppendLine("--- 扩展命令 ---");
                foreach (var ec in s_externalCommands)
                {
                    AppendLine("  " + ec.name + "  " + ec.description);
                }
            }
        }

        private void CmdClear(string[] args)
        {
            outputText = "";
        }

        private void CmdVersion(string[] args)
        {
            AppendLine("PMR CLI v" + Version);
            AppendLine("Unity: " + Application.unityVersion);
        }

        private void CmdFramework(string[] args)
        {
            var fw = PMR_Framework.Instance;
            AppendLine("===== 框架状态 =====");

            if (fw == null)
            {
                AppendLine("PMR_Framework 未实例化 (场景中无 PMR_Framework 组件)");
                return;
            }

            AppendLine("已初始化: " + (fw.IsInitialized ? "是" : "否"));

            var sysMgr = fw.SystemMgr;
            if (sysMgr != null)
            {
                AppendLine("SystemMgr: " + sysMgr.Count + " 个 System");
                if (Application.isPlaying && sysMgr.IsAsyncInitializing)
                    AppendLine("  异步初始化中: " + (int)(sysMgr.AsyncInitProgress * 100) + "%");
            }
            else
            {
                AppendLine("SystemMgr: 未启用");
            }

            var mdlMgr = fw.ModelMgr;
            if (mdlMgr != null)
            {
                AppendLine("ModelMgr: " + mdlMgr.Count + " 个 Model");
            }
            else
            {
                AppendLine("ModelMgr: 未启用");
            }

            var setting = fw.Setting;
            if (setting != null)
                AppendLine("Setting: " + AssetDatabase.GetAssetPath(setting));
            else
                AppendLine("Setting: 未配置");
        }

        private void CmdSystems(string[] args)
        {
            if (!CheckPlayMode("systems")) return;

            var mgr = PMR_SystemMgr.Instance;
            if (mgr == null)
            {
                AppendLine("SystemMgr 未启用");
                return;
            }

            string filter = args.Length > 0 ? args[0].ToLowerInvariant() : null;
            var list = mgr.Systems;

            AppendLine("===== 已注册 System (" + list.Count + ") =====");

            for (int i = 0; i < list.Count; i++)
            {
                var sys = list[i];
                string name = sys.GetType().Name;

                if (filter != null && !name.ToLowerInvariant().Contains(filter))
                    continue;

                string status = sys.IsInitialized ? "[OK]" : "[--]";
                string goInfo = "";
                if (sys is MonoBehaviour mb && mb != null)
                    goInfo = "  go:" + mb.gameObject.name;

                AppendLine("  " + status + " P" + sys.Priority + "  " + name + goInfo);
            }
        }

        private void CmdModels(string[] args)
        {
            if (!CheckPlayMode("models")) return;

            var mgr = PMR_ModelMgr.Instance;
            if (mgr == null)
            {
                AppendLine("ModelMgr 未启用");
                return;
            }

            string filter = args.Length > 0 ? args[0].ToLowerInvariant() : null;

            AppendLine("===== 已注册 Model (" + mgr.Count + ") =====");

            foreach (var model in mgr.GetAllModels())
            {
                if (model == null) continue;

                string name = model.GetType().Name;
                if (filter != null && !name.ToLowerInvariant().Contains(filter))
                    continue;

                string extra = "";
                if (model is PMR_BaseModel bm)
                    extra = "  init:" + bm.IsInitialized;

                AppendLine("  " + name + extra);
            }
        }

        private void CmdPanels(string[] args)
        {
            var db = LoadPanelDatabase();
            if (db == null)
            {
                AppendLine("未找到 PMR_Panel 数据库");
                return;
            }

            string filter = args.Length > 0 ? args[0].ToLowerInvariant() : null;
            var panels = db.Panels;

            AppendLine("===== 已注册 Panel (" + panels.Count + ") =====");

            for (int i = 0; i < panels.Count; i++)
            {
                var p = panels[i];
                if (p == null) continue;

                string id = p.PanelId;
                if (filter != null && !id.ToLowerInvariant().Contains(filter) &&
                    !p.PanelName.ToLowerInvariant().Contains(filter))
                    continue;

                string prefabInfo = p.Prefab != null ? p.Prefab.name : "(无预制体)";
                AppendLine("  " + id + "  " + p.PanelName + "  [" + prefabInfo + "]");
            }
        }

        private void CmdPanelDetail(string[] args)
        {
            if (args.Length == 0)
            {
                AppendLine("用法: panel <panelId>");
                return;
            }

            var db = LoadPanelDatabase();
            if (db == null)
            {
                AppendLine("未找到 PMR_Panel 数据库");
                return;
            }

            string id = args[0];
            if (!db.TryGetPanel(id, out var entry))
            {
                AppendLine("未找到 Panel: " + id);
                return;
            }

            AppendLine("===== Panel 详情 =====");
            AppendLine("ID:       " + entry.PanelId);
            AppendLine("名称:     " + entry.PanelName);
            AppendLine("Prefab:   " + (entry.Prefab != null ? AssetDatabase.GetAssetPath(entry.Prefab) : "(无)"));
            AppendLine("隐藏保留: " + entry.KeepInstanceOnHide);
            AppendLine("Sibling:  " + entry.SiblingIndex);
            AppendLine("Layer:    " + entry.Layer);
            AppendLine("Modal:    " + entry.IsModal);
        }

        private void CmdSetting(string[] args)
        {
            var fw = PMR_Framework.Instance;
            PMR_Setting setting = null;

            if (fw != null && fw.Setting != null)
            {
                setting = fw.Setting;
            }
            else
            {
                // 在项目中查找
                var guids = AssetDatabase.FindAssets("t:PMR_Setting");
                if (guids.Length > 0)
                {
                    setting = AssetDatabase.LoadAssetAtPath<PMR_Setting>(
                        AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }

            if (setting == null)
            {
                AppendLine("未找到 PMR_Setting 资源");
                return;
            }

            if (args.Length == 0)
            {
                // 显示所有配置
                AppendLine("===== 框架配置 =====");
                AppendLine("路径: " + AssetDatabase.GetAssetPath(setting));
                AppendLine("");
                AppendLine("enableModelMgr:       " + setting.enableModelMgr);
                AppendLine("enableSystemMgr:      " + setting.enableSystemMgr);
                AppendLine("enableFrameworkEvents:" + setting.enableFrameworkEvents);
                AppendLine("enableServerNet:      " + setting.enableServerNet);
                AppendLine("enableLocalNet:       " + setting.enableLocalNet);
                AppendLine("transportMode:        " + setting.transportMode);
                AppendLine("cameraAsChild:        " + setting.cameraAsChild);
                AppendLine("enableAudio:          " + setting.enableAudio);
                AppendLine("enableStorage:        " + setting.enableStorage);
                AppendLine("storagePath:          " + setting.storagePath);
                AppendLine("playerPrefab:         " + (setting.playerPrefab != null ? setting.playerPrefab.name : "(无)"));
                AppendLine("playerCameraPrefab:   " + (setting.playerCameraPrefab != null ? setting.playerCameraPrefab.name : "(无)"));
                AppendLine("inventory:            " + (setting.inventory != null ? setting.inventory.name : "(无)"));
            }
            else if (args.Length == 1)
            {
                // 查看单项
                var val = GetSettingField(setting, args[0]);
                if (val != null)
                    AppendLine(args[0] + " = " + val);
                else
                    AppendLine("未知配置项: " + args[0]);
            }
            else
            {
                if (SetSettingField(setting, args[0], args[1], out string error))
                {
                    EditorUtility.SetDirty(setting);
                    AssetDatabase.SaveAssets();
                    AppendLine("已设置 " + args[0] + " = " + args[1]);
                }
                else
                {
                    AppendLine("设置失败: " + (error ?? args[0]));
                }
            }
        }

        private void CmdScene(string[] args)
        {
            AppendLine("===== 场景信息 =====");
            var scene = SceneManager.GetActiveScene();
            AppendLine("当前场景: " + scene.name);

            int maxDepth = -1; // -1 = 全部层级
            string filter = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (int.TryParse(args[i], out int d))
                    maxDepth = Mathf.Max(-1, d);
                else
                    filter = args[i].ToLowerInvariant();
            }

            var roots = scene.GetRootGameObjects();
            AppendLine("根对象数: " + roots.Length + " 层级深度: " + (maxDepth < 0 ? "全部" : maxDepth.ToString()));
            AppendLine("");

            foreach (var go in roots)
                PrintHierarchy(go.transform, "", 0, maxDepth, filter);
        }

        private void PrintHierarchy(Transform t, string indent, int depth, int maxDepth, string filter)
        {
            if (maxDepth >= 0 && depth > maxDepth) return;

            bool match = filter == null || t.name.ToLowerInvariant().Contains(filter);
            bool hasChild = t.childCount > 0;
            bool deeper = maxDepth < 0 || depth < maxDepth;

            if (match || (hasChild && deeper && HasMatchingDescendant(t, filter, depth + 1, maxDepth)))
            {
                int childCount = t.childCount;
                string extra = childCount > 0 ? " [" + childCount + "子]" : "";
                AppendLine("  " + indent + t.name + extra);

                // 输出组件及参数
                var comps = t.GetComponents<Component>();
                string compIndent = "  " + indent + "  ";
                foreach (var c in comps)
                {
                    if (c is Transform) continue;
                    var type = c.GetType();
                    string fields = GetComponentFields(c);
                    AppendLine(compIndent + type.Name + (fields.Length > 0 ? ": " + fields : ""));
                }

                if (deeper)
                {
                    string childIndent = indent + "  ";
                    for (int i = 0; i < childCount; i++)
                        PrintHierarchy(t.GetChild(i), childIndent, depth + 1, maxDepth, filter);
                }
            }
        }

        private string GetComponentFields(Component comp)
        {
            var parts = new List<string>();
            var type = comp.GetType();
            var flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

            foreach (var f in type.GetFields(flags))
            {
                // 跳过事件/委托/非序列化标记
                if (f.IsNotSerialized) continue;
                if (typeof(Delegate).IsAssignableFrom(f.FieldType)) continue;

                string val = FormatFieldValue(f.GetValue(comp), f.FieldType);
                if (val != null)
                    parts.Add(f.Name + "=" + val);
            }

            // 属性 (getter only, 序列化属性通常有 backing field, 这里只补充常用项)
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                // 只取无对应 field 的属性 (如 enabled)
                if (type.GetField(p.Name, flags) != null) continue;
                if (typeof(Delegate).IsAssignableFrom(p.PropertyType)) continue;

                try
                {
                    string val = FormatFieldValue(p.GetValue(comp), p.PropertyType);
                    if (val != null)
                        parts.Add(p.Name + "=" + val);
                }
                catch { }
            }

            return string.Join(", ", parts);
        }

        private static string FormatFieldValue(object val, Type fieldType)
        {
            if (val == null) return fieldType.IsValueType ? null : "null";
            if (val.Equals(true)) return "true";
            if (val.Equals(false)) return "false";

            if (val is int i) return i.ToString();
            if (val is float f) return f.ToString("0.##");
            if (val is double d) return d.ToString("0.##");
            if (val is long l) return l.ToString();
            if (val is string s) return "\"" + s + "\"";
            if (val is Enum e) return e.ToString();
            if (val is LayerMask lm) return lm.value.ToString();

            if (val is Vector2 v2) return "(" + v2.x.ToString("0.##") + "," + v2.y.ToString("0.##") + ")";
            if (val is Vector3 v3) return "(" + v3.x.ToString("0.##") + "," + v3.y.ToString("0.##") + "," + v3.z.ToString("0.##") + ")";
            if (val is Vector4 v4) return "(" + v4.x.ToString("0.##") + "," + v4.y.ToString("0.##") + "," + v4.z.ToString("0.##") + "," + v4.w.ToString("0.##") + ")";
            if (val is Vector2Int v2i) return "(" + v2i.x + "," + v2i.y + ")";
            if (val is Vector3Int v3i) return "(" + v3i.x + "," + v3i.y + "," + v3i.z + ")";
            if (val is Quaternion q) return "(" + q.x.ToString("0.##") + "," + q.y.ToString("0.##") + "," + q.z.ToString("0.##") + "," + q.w.ToString("0.##") + ")";
            if (val is Color c) return "(" + c.r.ToString("0.##") + "," + c.g.ToString("0.##") + "," + c.b.ToString("0.##") + "," + c.a.ToString("0.##") + ")";
            if (val is Color32 c32) return "#" + c32.r.ToString("X2") + c32.g.ToString("X2") + c32.b.ToString("X2");
            if (val is Rect r) return "(" + r.x.ToString("0.##") + "," + r.y.ToString("0.##") + "," + r.width.ToString("0.##") + "," + r.height.ToString("0.##") + ")";
            if (val is RectInt ri) return "(" + ri.x + "," + ri.y + "," + ri.width + "," + ri.height + ")";
            if (val is Bounds b) return "(c:" + b.center.ToString() + ",s:" + b.size.ToString() + ")";
            if (val is BoundsInt bi) return "(p:" + bi.position + ",s:" + bi.size + ")";
            if (val is AnimationCurve) return "[curve]";
            if (val is Gradient) return "[gradient]";

            if (val is UnityEngine.Object obj)
                return obj ? obj.name : "null";

            return fieldType.Name; // 复杂类型只显示类型名
        }

        private bool HasMatchingDescendant(Transform t, string filter, int depth, int maxDepth)
        {
            if (maxDepth >= 0 && depth > maxDepth) return false;
            if (filter == null) return t.childCount > 0;
            for (int i = 0; i < t.childCount; i++)
            {
                var child = t.GetChild(i);
                if (child.name.ToLowerInvariant().Contains(filter))
                    return true;
                if (HasMatchingDescendant(child, filter, depth + 1, maxDepth))
                    return true;
            }
            return false;
        }

        private void CmdFind(string[] args)
        {
            if (args.Length == 0)
            {
                AppendLine("用法: find <名称>");
                return;
            }

            string name = args[0];
            var all = Resources.FindObjectsOfTypeAll<GameObject>();
            var found = new List<GameObject>();

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].hideFlags == HideFlags.NotEditable ||
                    all[i].hideFlags == HideFlags.HideAndDontSave)
                    continue;

                if (all[i].name.ToLowerInvariant().Contains(name.ToLowerInvariant()))
                    found.Add(all[i]);
            }

            if (found.Count == 0)
            {
                AppendLine("未找到: " + name);
                return;
            }

            AppendLine("===== 找到 " + found.Count + " 个结果 =====");
            for (int i = 0; i < found.Count && i < 30; i++)
            {
                var go = found[i];
                string path = GetGameObjectPath(go);
                bool isPrefab = go.scene.name == null;
                AppendLine((isPrefab ? "[Prefab]" : "[Scene]") + " " + path);
            }

            if (found.Count > 30)
                AppendLine("...(仅显示前 30 个)");
        }

        private void CmdSelect(string[] args)
        {
            if (args.Length == 0)
            {
                AppendLine("用法: select <资源路径>");
                return;
            }

            string path = args[0];
            var obj = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (obj == null)
            {
                AppendLine("未找到资源: " + path);
                return;
            }

            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
            AppendLine("已选中: " + path + " (" + obj.GetType().Name + ")");
        }

        private void CmdConsole(string[] args)
        {
            LogType? filterType = null;
            int count = 20;
            int argIdx = 0;

            // 解析参数: log [error|warn|log] [N]
            if (args.Length > argIdx)
            {
                string firstArg = args[argIdx].ToLowerInvariant();
                if (firstArg == "error" || firstArg == "err")
                {
                    filterType = LogType.Error;
                    argIdx++;
                }
                else if (firstArg == "warn" || firstArg == "warning")
                {
                    filterType = LogType.Warning;
                    argIdx++;
                }
                else if (firstArg == "log" || firstArg == "info")
                {
                    filterType = LogType.Log;
                    argIdx++;
                }
            }

            if (args.Length > argIdx && int.TryParse(args[argIdx], out int parsedCount))
            {
                count = Mathf.Clamp(parsedCount, 1, MaxConsoleEntries);
                argIdx++;
            }

            lock (consoleBuffer)
            {
                if (consoleBuffer.Count == 0)
                {
                    AppendLine("Console 缓冲区为空");
                    return;
                }

                string filterLabel = filterType.HasValue ? " (" + filterType.Value + ")" : "";
                AppendLine("===== Console 日志" + filterLabel + " 最近 " + Mathf.Min(count, consoleBuffer.Count) + " / " + consoleBuffer.Count + " =====");

                int shown = 0;
                for (int i = consoleBuffer.Count - 1; i >= 0 && shown < count; i--)
                {
                    var entry = consoleBuffer[i];

                    // 类型过滤
                    if (filterType.HasValue)
                    {
                        if (filterType == LogType.Error)
                        {
                            if (entry.type != LogType.Error &&
                                entry.type != LogType.Exception &&
                                entry.type != LogType.Assert)
                                continue;
                        }
                        else if (entry.type != filterType.Value)
                        {
                            continue;
                        }
                    }

                    string prefix;
                    switch (entry.type)
                    {
                        case LogType.Error:
                        case LogType.Exception:
                        case LogType.Assert:
                            prefix = "[ERR]";
                            break;
                        case LogType.Warning:
                            prefix = "[WRN]";
                            break;
                        default:
                            prefix = "[LOG]";
                            break;
                    }

                    AppendLine(prefix + " " + entry.message);
                    if (!string.IsNullOrEmpty(entry.stackTrace))
                        AppendLine("     " + entry.stackTrace.Split('\n')[0]);

                    shown++;
                }
            }
        }

        private void CmdLogClear(string[] args)
        {
            lock (consoleBuffer)
            {
                int count = consoleBuffer.Count;
                consoleBuffer.Clear();
                _errCount = 0;
                _warnCount = 0;
                _logCount = 0;
                AppendLine("已清空 " + count + " 条日志");
            }
        }

        private void CmdCompLog(string[] args)
        {
            int count = 30;
            string filter = null; // error / warn / null(全部)

            int argIdx = 0;
            if (args.Length > argIdx)
            {
                string a = args[argIdx].ToLowerInvariant();
                if (a == "error" || a == "err") { filter = "error"; argIdx++; }
                else if (a == "warn" || a == "warning") { filter = "warn"; argIdx++; }
            }

            if (args.Length > argIdx && int.TryParse(args[argIdx], out int n))
                count = Mathf.Clamp(n, 1, 200);

            string logPath = Application.dataPath.Replace("/Assets", "") + "/Logs/Editor.log";
            if (!File.Exists(logPath))
            {
                AppendLine("未找到 Editor.log: " + logPath);
                return;
            }

            try
            {
                var lines = File.ReadAllLines(logPath);
                var matches = new List<string>();

                for (int i = lines.Length - 1; i >= 0 && matches.Count < count; i--)
                {
                    string line = lines[i];
                    bool isError = line.Contains("error CS") || line.Contains(": error ") || line.Contains("Exception:");
                    bool isWarn = line.Contains("warning CS") || line.Contains(": warning ");

                    if (!isError && !isWarn) continue;
                    if (filter == "error" && !isError) continue;
                    if (filter == "warn" && !isWarn) continue;

                    matches.Add(line);
                }

                if (matches.Count == 0)
                {
                    AppendLine("Editor.log 中没有编译错误或警告");
                    return;
                }

                string filterLabel = filter != null ? " (" + filter + ")" : "";
                AppendLine("===== Editor.log 编译日志" + filterLabel + " =====");

                for (int i = matches.Count - 1; i >= 0; i--)
                {
                    string line = matches[i];
                    if (line.StartsWith("Assets"))
                        line = "  " + line;
                    AppendLine(line);
                }
            }
            catch (Exception e)
            {
                AppendLine("读取 Editor.log 失败: " + e.Message);
            }
        }

        // === CLI 测试 ===

        private struct TestMethodInfo
        {
            public MethodInfo method;
            public PMR_CLITestAttribute attr;
            public Type ownerType;
        }

        private static List<TestMethodInfo> DiscoverTests()
        {
            var result = new List<TestMethodInfo>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch { continue; }

                foreach (var t in types)
                {
                    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
                    {
                        var attr = m.GetCustomAttribute<PMR_CLITestAttribute>();
                        if (attr == null) continue;

                        // 静态方法零参数 / 实例方法零参数
                        if (m.GetParameters().Length != 0) continue;

                        result.Add(new TestMethodInfo { method = m, attr = attr, ownerType = t });
                    }
                }
            }
            return result;
        }

        private void CmdTest(string[] args)
        {
            if (args.Length == 0)
            {
                AppendLine("用法: test list | test run <name|all> [group]");
                return;
            }

            string action = args[0].ToLowerInvariant();
            var allTests = DiscoverTests();

            switch (action)
            {
                case "list":
                {
                    string group = args.Length > 1 ? args[1].ToLowerInvariant() : null;
                    int shown = 0;

                    AppendLine("");
                    AppendLine("  ===== CLI 测试列表 =====");
                    AppendLine($"  发现 {allTests.Count} 个测试");
                    AppendLine("  -------------------------------");

                    string lastGroup = "";
                    foreach (var t in allTests)
                    {
                        string name = GetTestName(t);
                        string g = t.attr.Group ?? "-";
                        if (group != null && g.ToLowerInvariant() != group) continue;

                        if (g != lastGroup)
                        {
                            lastGroup = g;
                            AppendLine($"  <color=#888>[{g}]</color>");
                        }

                        string tag = t.method.IsStatic ? "S" : "I";
                        string tagColor = t.method.IsStatic ? "#42A5F5" : "#AB47BC";
                        AppendLine($"    <color={tagColor}>[{tag}]</color> {name}");
                        shown++;
                    }

                    if (group != null && shown == 0)
                        AppendLine("  无匹配分组: " + group);

                    AppendLine("  -------------------------------");
                    AppendLine($"  显示 {shown} 个");
                    break;
                }

                case "run":
                {
                    if (args.Length < 2)
                    {
                        AppendLine("用法: test run <name|all> [group]");
                        return;
                    }

                    string target = args[1];
                    string groupFilter = args.Length > 2 ? args[2] : null;

                    if (target.ToLowerInvariant() == "all")
                    {
                        var toRun = allTests;
                        if (groupFilter != null)
                            toRun = allTests.FindAll(t =>
                                (t.attr.Group ?? "").ToLowerInvariant() == groupFilter.ToLowerInvariant());

                        if (toRun.Count == 0)
                        {
                            AppendLine("无匹配测试");
                            return;
                        }

                        AppendLine("");
                        AppendLine("  ===== 开始执行测试 =====");
                        string lastGroup = "";
                        int pass = 0, fail = 0;
                        float totalMs = 0f;

                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        foreach (var t in toRun)
                        {
                            string g = t.attr.Group ?? "-";
                            if (g != lastGroup)
                            {
                                if (lastGroup != "")
                                    AppendLine("");
                                lastGroup = g;
                                AppendLine($"  <color=#888>══ {g} ══</color>");
                            }

                            float elapsed = RunSingleTest(t);
                            totalMs += elapsed;
                            if (elapsed >= 0) pass++; else fail++;
                        }
                        sw.Stop();

                        AppendLine("");
                        AppendLine("  ══════════════════════════════");
                        AppendLine($"  <color=#66BB6A>通过: {pass}</color>  " +
                                   (fail > 0 ? $"<color=#FF6666>失败: {fail}</color>  " : "") +
                                   $"耗时: {totalMs:F0}ms");
                        AppendLine($"  总: {toRun.Count} | 用时: {sw.ElapsedMilliseconds}ms");
                    }
                    else
                    {
                        var match = allTests.Find(t =>
                            GetTestName(t).ToLowerInvariant() == target.ToLowerInvariant());

                        if (match.method == null)
                        {
                            AppendLine("未找到测试: " + target);
                            return;
                        }

                        AppendLine("");
                        AppendLine("  ===== 执行测试 =====");
                        RunSingleTest(match);
                        AppendLine("");
                    }
                    break;
                }

                default:
                    AppendLine("未知操作: " + action + ", 可用: list, run");
                    break;
            }
        }

        private float RunSingleTest(TestMethodInfo info)
        {
            string name = GetTestName(info);
            string g = info.attr.Group ?? "";
            string label = name;
            if (!string.IsNullOrEmpty(g)) label = g + "::" + name;

            AppendLine($"  <color=#FFBB33>▶</color> {label} ...");

            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                object instance = null;
                if (!info.method.IsStatic)
                    instance = Activator.CreateInstance(info.ownerType);

                info.method.Invoke(instance, null);
                sw.Stop();
                AppendLine($"  <color=#66BB6A>  OK</color> ({sw.ElapsedMilliseconds}ms)");
                return sw.ElapsedMilliseconds;
            }
            catch (TargetInvocationException ex)
            {
                sw.Stop();
                string errMsg = ex.InnerException?.Message ?? ex.Message;
                if (errMsg.Length > 120) errMsg = errMsg.Substring(0, 120) + "...";
                AppendLine($"  <color=#FF6666>  FAIL ({sw.ElapsedMilliseconds}ms)</color>");
                AppendLine($"       <color=#FF8888>{errMsg}</color>");
                return -1f;
            }
            catch (Exception ex)
            {
                sw.Stop();
                string errMsg = ex.Message;
                if (errMsg.Length > 120) errMsg = errMsg.Substring(0, 120) + "...";
                AppendLine($"  <color=#FF6666>  FAIL ({sw.ElapsedMilliseconds}ms)</color>");
                AppendLine($"       <color=#FF8888>{errMsg}</color>");
                return -1f;
            }
        }

        private static string GetTestName(TestMethodInfo info)
        {
            return !string.IsNullOrEmpty(info.attr.Name)
                ? info.attr.Name
                : info.method.Name;
        }

        // ---- 场景搭建命令 ----

        private void CmdNewGO(string[] args)
        {
            if (args.Length < 1) { AppendLine("用法: new <名称>"); return; }
            var go = new GameObject(args[0]);
            if (Selection.activeTransform != null)
                go.transform.SetParent(Selection.activeTransform, false);
            Undo.RegisterCreatedObjectUndo(go, "CLI new");
            Selection.activeGameObject = go;
            AppendLine("创建: " + go.name);
        }

        // PrimitiveType 由 RegisterCommands 中的 lambda 分派
        private void CreatePrimitive(string[] args, PrimitiveType pt)
        {
            if (args.Length < 1) { AppendLine("用法: " + pt.ToString().ToLower() + " <名称>"); return; }
            string name = args[0];
            var go = GameObject.CreatePrimitive(pt);
            go.name = name;
            if (Selection.activeTransform != null)
                go.transform.SetParent(Selection.activeTransform, false);
            Undo.RegisterCreatedObjectUndo(go, "CLI " + pt);
            Selection.activeGameObject = go;
            AppendLine("创建: " + go.name + " (" + pt + ")");
        }

        private void CmdDeleteGO(string[] args)
        {
            if (args.Length < 1) { AppendLine("用法: del <名称>"); return; }
            var go = FindGOByName(args[0]);
            if (go == null) { AppendLine("未找到: " + args[0]); return; }
            string name = go.name;
            Undo.DestroyObjectImmediate(go);
            AppendLine("已删除: " + name);
        }

        private void CmdMoveUnder(string[] args)
        {
            if (args.Length < 2) { AppendLine("用法: mv <源名> <目标名>"); return; }
            var src = FindGOByName(args[0]);
            var dst = FindGOByName(args[1]);
            if (src == null) { AppendLine("未找到源: " + args[0]); return; }
            if (dst == null) { AppendLine("未找到目标: " + args[1]); return; }
            Undo.SetTransformParent(src.transform, dst.transform, "CLI mv");
            AppendLine(args[0] + " → " + args[1]);
        }

        private void CmdSetPos(string[] args)
        {
            if (args.Length < 4) { AppendLine("用法: setpos <名称> <x> <y> <z>"); return; }
            var go = FindGOByName(args[0]);
            if (go == null) { AppendLine("未找到: " + args[0]); return; }
            if (!TryParseVector3(args, 1, out Vector3 v)) return;
            Undo.RecordObject(go.transform, "CLI setpos");
            go.transform.position = v;
            AppendLine(args[0] + ".pos = " + v);
        }

        private void CmdSetRot(string[] args)
        {
            if (args.Length < 4) { AppendLine("用法: setrot <名称> <x> <y> <z>"); return; }
            var go = FindGOByName(args[0]);
            if (go == null) { AppendLine("未找到: " + args[0]); return; }
            if (!TryParseVector3(args, 1, out Vector3 v)) return;
            Undo.RecordObject(go.transform, "CLI setrot");
            go.transform.eulerAngles = v;
            AppendLine(args[0] + ".euler = " + v);
        }

        private void CmdSetScale(string[] args)
        {
            if (args.Length < 4) { AppendLine("用法: setscale <名称> <x> <y> <z>"); return; }
            var go = FindGOByName(args[0]);
            if (go == null) { AppendLine("未找到: " + args[0]); return; }
            if (!TryParseVector3(args, 1, out Vector3 v)) return;
            Undo.RecordObject(go.transform, "CLI setscale");
            go.transform.localScale = v;
            AppendLine(args[0] + ".scale = " + v);
        }

        private void CmdAddComp(string[] args)
        {
            if (args.Length < 2) { AppendLine("用法: addcomp <名称> <组件类型>"); return; }
            var go = FindGOByName(args[0]);
            if (go == null) { AppendLine("未找到: " + args[0]); return; }

            string typeName = args[1];
            Type type = Type.GetType(typeName + ", UnityEngine") ??
                        Type.GetType(typeName + ", UnityEngine.CoreModule") ??
                        Type.GetType(typeName + ", UnityEngine.PhysicsModule") ??
                        Type.GetType(typeName + ", UnityEngine.UIModule") ??
                        Type.GetType(typeName) ??
                        Type.GetType(typeName + ", Assembly-CSharp");

            if (type == null)
            {
                AppendLine("未找到组件类型: " + typeName + " (尝试完整限定名如 UnityEngine.Rigidbody 或简写为 Rigidbody)");
                return;
            }

            var comp = Undo.AddComponent(go, type);
            AppendLine("已添加 " + type.Name + " → " + go.name);
        }

        private void CmdSetProp(string[] args)
        {
            if (args.Length < 4) { AppendLine("用法: setprop <名称> <组件> <属性> <值>"); return; }
            var go = FindGOByName(args[0]);
            if (go == null) { AppendLine("未找到: " + args[0]); return; }

            string compName = args[1];
            var comp = go.GetComponent(compName);
            if (comp == null) { AppendLine("组件不存在: " + compName); return; }

            string fieldName = args[2];
            string valueStr = args[3];
            var type = comp.GetType();
            var flags = BindingFlags.Public | BindingFlags.Instance;

            // 先尝试字段
            var field = type.GetField(fieldName, flags);
            if (field != null)
            {
                SetValue(field.FieldType, comp, v => field.SetValue(comp, v), valueStr, fieldName);
                return;
            }

            // 再尝试属性
            var prop = type.GetProperty(fieldName, flags);
            if (prop != null && prop.CanWrite)
            {
                SetValue(prop.PropertyType, comp, (v) => prop.SetValue(comp, v), valueStr, fieldName);
                return;
            }

            AppendLine("找不到 " + fieldName + " (字段或可写属性)");
        }

        private void SetValue(Type targetType, Component comp, Action<object> setter, string valueStr, string name)
        {
            try
            {
                object val = ParseValue(valueStr, targetType);
                Undo.RecordObject(comp, "CLI setprop");
                setter(val);
                AppendLine(comp.name + "." + name + " = " + val);
            }
            catch (Exception e)
            {
                AppendLine("设置失败: " + e.Message);
            }
        }

        private void CmdSaveScene(string[] args)
        {
            var scene = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(scene.path))
                AppendLine("场景未保存过, 请在编辑器用 Ctrl+S 先保存一次");
            else
            {
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
                AppendLine("已保存: " + scene.name);
            }
        }

        private static object ParseValue(string s, Type targetType)
        {
            if (targetType == typeof(float)) return float.Parse(s);
            if (targetType == typeof(int)) return int.Parse(s);
            if (targetType == typeof(bool)) return bool.Parse(s);
            if (targetType == typeof(string)) return s;
            if (targetType == typeof(double)) return double.Parse(s);
            if (targetType.IsEnum) return Enum.Parse(targetType, s, true);
            if (targetType == typeof(Vector2))
            {
                var p = s.Trim('(', ')').Split(',');
                return new Vector2(float.Parse(p[0]), float.Parse(p[1]));
            }
            if (targetType == typeof(Vector3))
            {
                var p = s.Trim('(', ')').Split(',');
                return new Vector3(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2]));
            }
            if (targetType == typeof(Vector4))
            {
                var p = s.Trim('(', ')').Split(',');
                return new Vector4(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2]), float.Parse(p[3]));
            }
            if (targetType == typeof(Color))
            {
                var p = s.Trim('(', ')').Split(',');
                return new Color(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2]), float.Parse(p[3]));
            }
            if (targetType == typeof(Quaternion))
            {
                var p = s.Trim('(', ')').Split(',');
                return new Quaternion(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2]), float.Parse(p[3]));
            }
            if (targetType == typeof(LayerMask))
                return (LayerMask)int.Parse(s);

            throw new Exception("不支持类型: " + targetType.Name);
        }

        private static bool TryParseVector3(string[] args, int startIdx, out Vector3 v)
        {
            v = Vector3.zero;
            if (!float.TryParse(args[startIdx], out v.x) ||
                !float.TryParse(args[startIdx + 1], out v.y) ||
                !float.TryParse(args[startIdx + 2], out v.z))
            {
                return false;
            }
            return true;
        }

        private static GameObject FindGOByName(string name)
        {
            var gos = SceneManager.GetActiveScene().GetRootGameObjects();
            foreach (var go in gos)
            {
                var r = FindInTree(go.transform, name.ToLowerInvariant());
                if (r != null) return r.gameObject;
            }
            return null;
        }

        private static Transform FindInTree(Transform t, string lowerName)
        {
            if (t.name.ToLowerInvariant() == lowerName) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindInTree(t.GetChild(i), lowerName);
                if (r != null) return r;
            }
            return null;
        }

        private void OnConsoleLog(string message, string stackTrace, LogType type)
        {
            lock (consoleBuffer)
            {
                if (consoleBuffer.Count >= MaxConsoleEntries)
                    consoleBuffer.RemoveAt(0);

                consoleBuffer.Add(new ConsoleEntry
                {
                    message = message,
                    stackTrace = stackTrace,
                    type = type
                });
            }

            // 更新计数
            switch (type)
            {
                case LogType.Error:
                case LogType.Exception:
                case LogType.Assert:
                    _errCount++; break;
                case LogType.Warning:
                    _warnCount++; break;
                default:
                    _logCount++; break;
            }

            if (_errCount > 999) _errCount = 999;
            if (_warnCount > 999) _warnCount = 999;
            if (_logCount > 9999) _logCount = 9999;
        }

        #endregion

        #region Execution

        private void StartCmd()
        {
            if (cmdRunning && cmdProcess != null && !cmdProcess.HasExited)
                return;

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/Q /K chcp 65001 > nul && cd /d \"" + Directory.GetCurrentDirectory() + "\"",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                cmdProcess = new Process
                {
                    StartInfo = startInfo,
                    EnableRaisingEvents = true
                };

                cmdProcess.OutputDataReceived += OnCmdOutput;
                cmdProcess.ErrorDataReceived += OnCmdOutput;
                cmdProcess.Exited += OnCmdExited;
                cmdProcess.Start();
                cmdProcess.BeginOutputReadLine();
                cmdProcess.BeginErrorReadLine();
                cmdRunning = true;

                EnqueueCmdOutput("[cmd.exe started]");
            }
            catch (Exception e)
            {
                cmdRunning = false;
                EnqueueCmdOutput("[cmd.exe failed] " + e.Message);
            }
        }

        private void RestartCmd()
        {
            StopCmd();
            outputText = "";
            StartCmd();
        }

        private void StopCmd()
        {
            if (cmdProcess == null)
                return;

            try
            {
                if (!cmdProcess.HasExited)
                {
                    cmdProcess.StandardInput.WriteLine("exit");
                    cmdProcess.WaitForExit(500);
                }

                if (!cmdProcess.HasExited)
                    cmdProcess.Kill();
            }
            catch
            {
            }
            finally
            {
                cmdProcess.Dispose();
                cmdProcess = null;
                cmdRunning = false;
            }
        }

        private void RunCmdLine(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return;

            string trimmed = input.Trim();

            if (string.Equals(trimmed, "cls", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "clear", StringComparison.OrdinalIgnoreCase))
            {
                outputText = "";
            }
            else
            {
                AppendLine("> " + trimmed);
            }

            history.Add(trimmed);
            historyPos = history.Count;
            inputText = "";

            if (!cmdRunning || cmdProcess == null || cmdProcess.HasExited)
                StartCmd();

            if (!cmdRunning || cmdProcess == null)
                return;

            try
            {
                cmdProcess.StandardInput.WriteLine(trimmed);
                cmdProcess.StandardInput.Flush();
            }
            catch (Exception e)
            {
                AppendLine("[cmd.exe write failed] " + e.Message);
                cmdRunning = false;
            }
        }

        private void OnCmdOutput(object sender, DataReceivedEventArgs e)
        {
            if (e.Data != null)
                EnqueueCmdOutput(e.Data);
        }

        private void OnCmdExited(object sender, EventArgs e)
        {
            cmdRunning = false;
            EnqueueCmdOutput("[cmd.exe exited]");
        }

        private void EnqueueCmdOutput(string line)
        {
            lock (cmdOutputQueue)
            {
                cmdOutputQueue.Enqueue(line);
            }
        }

        private void FlushCmdOutput()
        {
            bool changed = false;

            lock (cmdOutputQueue)
            {
                while (cmdOutputQueue.Count > 0)
                {
                    outputText += cmdOutputQueue.Dequeue() + "\n";
                    changed = true;
                }
            }

            if (!changed)
                return;

            if (outputText.Length > MaxLogChars)
                outputText = outputText.Substring(outputText.Length - MaxLogChars);

            scrollToEnd = true;
            Repaint();
        }

        private bool Execute(string input)
        {
            string trimmed = input.Trim();
            if (string.IsNullOrEmpty(trimmed)) return true;

            AppendLine("> " + trimmed);

            history.Add(trimmed);
            historyPos = history.Count;
            inputText = "";

            string[] parts = ParseArgs(trimmed);
            if (parts.Length == 0) return true;

            string cmd = parts[0].ToLowerInvariant();
            string[] args = new string[parts.Length - 1];
            Array.Copy(parts, 1, args, 0, args.Length);

            if (commands.TryGetValue(cmd, out var handler))
            {
                try
                {
                    handler(args);
                }
                catch (Exception e)
                {
                    AppendLine("[Error] " + e.Message);
                    return false;
                }

                return true;
            }
            else
            {
                AppendLine("未知命令: '" + cmd + "', 输入 'help' 查看可用命令");
                return false;
            }
        }

        private static string[] ParseArgs(string input)
        {
            var result = new List<string>();
            bool inQuote = false;
            var sb = new StringBuilder();

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == '"')
                {
                    inQuote = !inQuote;
                }
                else if (c == ' ' && !inQuote)
                {
                    if (sb.Length > 0)
                    {
                        result.Add(sb.ToString());
                        sb.Clear();
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }

            if (sb.Length > 0)
                result.Add(sb.ToString());

            return result.ToArray();
        }

        private void NavigateHistory(int direction)
        {
            if (history.Count == 0) return;

            historyPos += direction;
            if (historyPos < 0) historyPos = 0;
            if (historyPos >= history.Count) historyPos = history.Count - 1;

            inputText = history[historyPos];
        }

        #endregion

        #region Helpers

        private void AppendLine(string text)
        {
            outputText += text + "\n";

            // 限制长度
            if (outputText.Length > MaxLogChars)
                outputText = outputText.Substring(outputText.Length - MaxLogChars);

            scrollToEnd = true;
            if (this != null)
                Repaint();
        }

        private bool CheckPlayMode(string cmd)
        {
            if (Application.isPlaying) return true;
            AppendLine("'" + cmd + "' 仅在 PlayMode 可用");
            return false;
        }

        private static PMR_Panel LoadPanelDatabase()
        {
            var db = AssetDatabase.LoadAssetAtPath<PMR_Panel>(
                "Assets/PMRProjectSettings/UI/PMR_Panel.asset");

            if (db == null)
            {
                db = AssetDatabase.LoadAssetAtPath<PMR_Panel>(
                    "Assets/pmr_-framework/Tools/PMR_UI/Resources/PMR_Panel.asset");
            }

            if (db == null)
            {
                var guids = AssetDatabase.FindAssets("t:PMR_Panel");
                if (guids.Length > 0)
                    db = AssetDatabase.LoadAssetAtPath<PMR_Panel>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }

            return db;
        }

        private static string GetGameObjectPath(GameObject go)
        {
            string path = go.name;
            Transform parent = go.transform.parent;
            while (parent != null)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }

            return path;
        }

        private static object GetSettingField(PMR_Setting setting, string fieldName)
        {
            var field = typeof(PMR_Setting).GetField(fieldName,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (field == null) return null;

            var val = field.GetValue(setting);
            if (val is Object obj && obj != null)
                return obj.name + " (" + field.FieldType.Name + ")";

            return val;
        }

        private static bool SetSettingField(PMR_Setting setting, string fieldName, string value, out string error)
        {
            error = null;
            var field = typeof(PMR_Setting).GetField(fieldName,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (field == null)
            {
                error = "未知配置项";
                return false;
            }

            try
            {
                if (field.FieldType == typeof(bool))
                {
                    field.SetValue(setting, value.ToLowerInvariant() == "true" || value == "1");
                }
                else if (field.FieldType == typeof(int))
                {
                    field.SetValue(setting, int.Parse(value));
                }
                else if (field.FieldType == typeof(float))
                {
                    field.SetValue(setting, float.Parse(value));
                }
                else if (field.FieldType == typeof(string))
                {
                    field.SetValue(setting, value);
                }
                else if (field.FieldType.IsEnum)
                {
                    field.SetValue(setting, Enum.Parse(field.FieldType, value, true));
                }
                else
                {
                    error = "不支持修改类型: " + field.FieldType.Name;
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        #endregion
    }
}
