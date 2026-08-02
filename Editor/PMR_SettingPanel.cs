using PMR;
using UnityEditor;
using UnityEngine;

public class PMR_SettingPanel : EditorWindow
{
    #region Styles

    private GUIStyle _bannerStyle;
    private GUIStyle _foldStyle;
    private GUIStyle _boxStyle;
    private GUIStyle _subLabelStyle;
    private GUIStyle _tabStyle;
    private GUIStyle _tabActiveStyle;
    private bool _stylesCached;

    private void CacheStyles()
    {
        if (_stylesCached) return;
        _stylesCached = true;

        _bannerStyle = new GUIStyle
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.95f, 0.95f, 0.95f) },
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(0, 0, 8, 8)
        };

        _foldStyle = new GUIStyle(EditorStyles.foldout)
        {
            fontStyle = FontStyle.Bold,
            fontSize = 13,
            richText = true,
            padding = new RectOffset(22, 0, 4, 4)
        };

        _boxStyle = new GUIStyle(GUI.skin.box)
        {
            padding = new RectOffset(12, 12, 8, 8),
            margin = new RectOffset(8, 8, 4, 4)
        };

        _subLabelStyle = new GUIStyle(EditorStyles.miniLabel)
        {
            richText = true,
            wordWrap = true,
            padding = new RectOffset(2, 0, 0, 4)
        };

        _tabStyle = new GUIStyle(EditorStyles.toolbarButton)
        {
            fontSize = 11,
            fixedHeight = 26,
            fontStyle = FontStyle.Normal,
            normal = { textColor = new Color(0.55f, 0.55f, 0.55f) },
            alignment = TextAnchor.MiddleCenter
        };

        _tabActiveStyle = new GUIStyle(EditorStyles.toolbarButton)
        {
            fontSize = 11,
            fixedHeight = 26,
            fontStyle = FontStyle.Bold,
            normal = { textColor = Color.white },
            alignment = TextAnchor.MiddleCenter
        };
    }

    #endregion

    private PMR_Setting setting;
    private SerializedObject serializedSetting;
    private Vector2 scrollPosition;
    private int _currentTab;

    private static readonly string[] _tabNames =
    {
        "核心", "联机", "服务器", "音频", "UI", "存储", "资源"
    };

    private bool foldCore = true;
    private bool foldLocalNet = true;
    private bool foldSync = true;
    private bool foldRoom = true;
    private bool foldPhysics;
    private bool foldOptimize;

    [MenuItem("PMR_Framework/Config/全局设置")]
    public static void Open()
    {
        var window = GetWindow<PMR_SettingPanel>("全局设置");
        window.LoadSetting();
        window.minSize = new Vector2(420, 540);
        window.Show();
    }

    private void OnEnable() => LoadSetting();

    private void LoadSetting()
    {
        string[] guids = AssetDatabase.FindAssets("t:PMR_Setting");
        if (guids.Length > 0)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            setting = AssetDatabase.LoadAssetAtPath<PMR_Setting>(path);
        }
        serializedSetting = setting != null ? new SerializedObject(setting) : null;
    }

    private void OnGUI()
    {
        CacheStyles();
        DrawHeader();

        if (setting == null)
        {
            EditorGUILayout.Space(20);
            EditorGUILayout.HelpBox("未找到 PMR_Setting.asset\n请右键 Project 窗口 -> Create -> PMR_Framework -> Setting", MessageType.Warning);
            if (GUILayout.Button("自动创建", GUILayout.Height(32)))
                CreateSettingAsset();
            return;
        }

        serializedSetting.Update();
        DrawTabBar();
        EditorGUILayout.Space(6);

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        switch (_currentTab)
        {
            case 0: DrawCore(); break;
            case 1: DrawLocalNet(); break;
            case 2: DrawServerNet(); break;
            case 3: DrawAudio(); break;
            case 4: DrawUI(); break;
            case 5: DrawStorage(); break;
            case 6: DrawInventory(); break;
        }

        EditorGUILayout.Space(12);
        EditorGUILayout.EndScrollView();
        serializedSetting.ApplyModifiedProperties();
    }

    #region 各 Tab 内容

    private void DrawCore()
    {
        DrawSection(ref foldCore, "核心模块", "#5C6BC0",
            () =>
            {
                DrawToggle("enableModelMgr", "Model 管理器", "模型/视图数据管理层");
                DrawToggle("enableSystemMgr", "System 管理器", "全局系统生命周期管理");
                DrawToggle("enableFrameworkEvents", "框架事件系统", "跨模块事件通信");
            },
            "框架基础");
    }

    private void DrawLocalNet()
    {
        var lanEnabled = serializedSetting.FindProperty("enableLocalNet")?.boolValue ?? false;

        DrawToggle("enableLocalNet", "启用局域网联机", "Host/Client P2P 模式");
        EditorGUILayout.Space(4);

        if (!lanEnabled)
        {
            EditorGUILayout.LabelField("<color=#888>  开启后配置传输、同步、房间、优化等参数</color>", _subLabelStyle);
            return;
        }

        DrawSection(ref foldLocalNet, "传输", "#FF7043",
            () =>
            {
                EditorGUILayout.BeginVertical(_boxStyle);
                DrawProp("transportMode", "传输协议", "Udp 内置可靠层 | Kcp 双通道 | Ws WebSocket");
                DrawProp("hostPort", "Host 端口", "Host 监听端口 (默认 7777)");
                DrawProp("heartbeatInterval", "心跳间隔(秒)", "定期 Ping 检测存活");
                DrawProp("heartbeatTimeout", "心跳超时(秒)", "超过此时间视为断开");
                EditorGUILayout.EndVertical();
            },
            "传输层 & 心跳");

        // 同步配置
        DrawSection(ref foldSync, "同步配置", "#66BB6A",
            () =>
            {
                DrawProp("syncMode", "生成模式", "Auto: 连入自动生成 | Manual: 手动调用 Spawn");
                bool isAuto = serializedSetting.FindProperty("syncMode")?.enumValueIndex == 0;
                if (isAuto)
                {
                    DrawPropField("playerPrefab", "玩家预制体");
                    EditorGUILayout.LabelField("  <color=#888>未拖入则不会自动生成</color>", _subLabelStyle);
                    DrawProp("playerCameraPrefab", "摄像机预制体", "不填则使用 Player 子 Camera");
                    DrawProp("cameraAsChild", "摄像机为子对象", "");
                }
                else
                {
                    EditorGUILayout.LabelField("  <color=#888>Manual: 自行调用 PMR_NetworkSync.Spawn()</color>", _subLabelStyle);
                }
            },
            "玩家对象生成策略");

        // 房间发现
        DrawSection(ref foldRoom, "房间发现", "#EF5350",
            () =>
            {
                DrawProp("roomBroadcastPort", "UDP 广播端口", "Host 广播 / Client 扫描共用");
                DrawProp("roomBroadcastInterval", "广播间隔(秒)", "房间广告发送频率");
                DrawProp("roomMaxPlayers", "最大人数", "房间人数上限");
                DrawProp("roomRequirePassword", "需要密码", "加入是否需要密码");
            },
            "UDP 广播发现局域网房间");

        // 物理同步
        DrawSection(ref foldPhysics, "物理同步", "#26C6DA",
            () =>
            {
                DrawProp("physicsVelocityThreshold", "速度阈值", "低于此值不发送");
                DrawProp("physicsCalibrateInterval", "校准间隔(秒)", "Position 校准周期");
                DrawProp("physicsCalibrateStrength", "校准强度", "0=信任本地 | 1=强制拉回");
            },
            "SyncRigidbody / SyncRigidbody2D");

        // 网络优化
        DrawSection(ref foldOptimize, "网络优化", "#9CCC65",
            () =>
            {
                DrawProp("compressThreshold", "压缩阈值(字节)", "超过此值 GZip 压缩");
                DrawProp("batchMaxMessages", "批处理上限", "单帧最大合并消息");
            },
            "带宽优化参数");
    }

    private void DrawServerNet()
    {
        DrawToggle("enableServerNet", "HTTP/WebSocket 服务器", "连接远程服务器 (MMO/大厅)");
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("<color=#888>  需要部署远程服务器时开启</color>", _subLabelStyle);
    }

    private void DrawAudio()
    {
        DrawToggle("enableAudio", "启用音频模块", "AudioManager + AudioMixer");
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("<color=#888>  音频播放与管理</color>", _subLabelStyle);
    }

    private void DrawUI()
    {
        DrawToggle("enableUI", "启用 UI 模块", "UIManager 面板栈管理");
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("<color=#888>  UI 面板打开/关闭/层级管理</color>", _subLabelStyle);
    }

    private void DrawStorage()
    {
        DrawToggle("enableStorage", "启用存储模块", "JSON/Binary 本地文件读写");
        var enabled = serializedSetting.FindProperty("enableStorage")?.boolValue ?? false;
        if (enabled)
        {
            EditorGUILayout.Space(4);

            var pathProp = serializedSetting.FindProperty("storagePath");
            var defaultPath = System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "PMR_Saves");
            var currentValue = pathProp?.stringValue ?? "";
            var resolvedPath = string.IsNullOrWhiteSpace(currentValue) ? defaultPath : currentValue;

            // 输入框
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(new GUIContent("存储路径", "默认 Application.persistentDataPath/PMR_Saves"), GUILayout.Width(110));
            pathProp.stringValue = EditorGUILayout.TextField(pathProp.stringValue);
            EditorGUILayout.EndHorizontal();

            if (string.IsNullOrWhiteSpace(currentValue))
                EditorGUILayout.LabelField($"<color=#888>  默认路径: {defaultPath}</color>", _subLabelStyle);

            // 当前路径 + 打开按钮
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"当前路径: {resolvedPath}", _subLabelStyle);
            if (GUILayout.Button("打开文件夹", GUILayout.Width(80)))
            {
                if (!System.IO.Directory.Exists(resolvedPath))
                    System.IO.Directory.CreateDirectory(resolvedPath);
                var fullPath = System.IO.Path.GetFullPath(resolvedPath);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{fullPath}\"");
            }
            EditorGUILayout.EndHorizontal();
        }
    }

    private void DrawInventory()
    {
        EditorGUILayout.LabelField("资源库", EditorStyles.boldLabel);
        EditorGUILayout.Space(4);
        EditorGUILayout.PropertyField(serializedSetting.FindProperty("inventory"), GUIContent.none);
    }

    #endregion

    #region 绘制工具

    private void DrawHeader()
    {
        EditorGUILayout.Space(2);
        var headerRect = EditorGUILayout.GetControlRect(false, 38);
        EditorGUI.DrawRect(headerRect, new Color(0.13f, 0.13f, 0.13f));

        var titleRect = new Rect(headerRect.x, headerRect.y + 2, headerRect.width, 22);
        EditorGUI.LabelField(titleRect, "PMR Framework", new GUIStyle(_bannerStyle));

        var subRect = new Rect(headerRect.x, headerRect.y + 22, headerRect.width, 14);
        EditorGUI.LabelField(subRect, "<color=#777>全局设置</color>",
            new GUIStyle(EditorStyles.centeredGreyMiniLabel) { richText = true });

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        EditorGUILayout.LabelField("  SO", GUILayout.Width(28));
        setting = (PMR_Setting)EditorGUILayout.ObjectField(setting, typeof(PMR_Setting), false);
        if (GUILayout.Button("定位", EditorStyles.miniButton, GUILayout.Width(36)) && setting != null)
        {
            Selection.activeObject = setting;
            EditorGUIUtility.PingObject(setting);
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawTabBar()
    {
        var bgRect = EditorGUILayout.GetControlRect(false, 28);
        EditorGUI.DrawRect(bgRect, new Color(0.16f, 0.16f, 0.16f));

        // 各模块启用状态
        bool[] enabled = new bool[_tabNames.Length];
        enabled[0] = serializedSetting.FindProperty("enableModelMgr")?.boolValue
            ?? serializedSetting.FindProperty("enableSystemMgr")?.boolValue
            ?? serializedSetting.FindProperty("enableFrameworkEvents")?.boolValue
            ?? true;
        enabled[1] = serializedSetting.FindProperty("enableLocalNet")?.boolValue ?? false;
        enabled[2] = serializedSetting.FindProperty("enableServerNet")?.boolValue ?? false;
        enabled[3] = serializedSetting.FindProperty("enableAudio")?.boolValue ?? false;
        enabled[4] = serializedSetting.FindProperty("enableUI")?.boolValue ?? false;
        enabled[5] = serializedSetting.FindProperty("enableStorage")?.boolValue ?? false;
        enabled[6] = true;

        Color onColor  = new Color(0.18f, 0.42f, 0.18f);
        Color offColor = new Color(0.48f, 0.20f, 0.20f);
        Color activeColor = new Color(0.28f, 0.28f, 0.28f);

        float tabWidth = (bgRect.width - 4) / _tabNames.Length;
        for (int i = 0; i < _tabNames.Length; i++)
        {
            var tabRect = new Rect(bgRect.x + 2 + tabWidth * i, bgRect.y, tabWidth - 2, 28);
            bool isActive = i == _currentTab;

            if (isActive)
                EditorGUI.DrawRect(tabRect, activeColor);
            else
                EditorGUI.DrawRect(tabRect, enabled[i] ? onColor : offColor);

            if (GUI.Toggle(tabRect, isActive, _tabNames[i], _tabStyle) && !isActive)
                _currentTab = i;
        }
    }

    private void DrawSection(ref bool fold, string title, string color, System.Action drawContent, string desc = null)
    {
        EditorGUILayout.BeginVertical(_boxStyle);
        fold = EditorGUILayout.Foldout(fold, $"<color={color}>{title}</color>", true, _foldStyle);

        if (!fold && !string.IsNullOrEmpty(desc))
            EditorGUILayout.LabelField($"<color=#888>{desc}</color>", _subLabelStyle);
        else if (fold)
        {
            if (!string.IsNullOrEmpty(desc))
                EditorGUILayout.LabelField($"<color=#666>{desc}</color>", _subLabelStyle);
            drawContent?.Invoke();
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawToggle(string propName, string label, string tooltip)
    {
        var prop = serializedSetting.FindProperty(propName);
        if (prop == null) return;
        var content = string.IsNullOrEmpty(tooltip) ? new GUIContent(label) : new GUIContent(label, tooltip);
        prop.boolValue = EditorGUILayout.Toggle(content, prop.boolValue);
    }

    private void DrawPropField(string propName, string label)
    {
        var prop = serializedSetting.FindProperty(propName);
        if (prop == null) return;
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField(label, GUILayout.Width(90));
        EditorGUILayout.PropertyField(prop, GUIContent.none);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawProp(string propName, string label, string tooltip = null)
    {
        var prop = serializedSetting.FindProperty(propName);
        if (prop == null) return;
        var content = string.IsNullOrEmpty(tooltip) ? new GUIContent(label) : new GUIContent(label, tooltip);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField(content, GUILayout.Width(110));
        EditorGUILayout.PropertyField(prop, GUIContent.none);
        EditorGUILayout.EndHorizontal();
    }

    #endregion

    #region 创建 Asset

    private void CreateSettingAsset()
    {
        var asset = CreateInstance<PMR_Setting>();
        string path = EditorUtility.SaveFilePanelInProject("保存 PMR_Setting", "PMR_Setting", "asset", "选择保存路径");
        if (string.IsNullOrEmpty(path)) return;
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        setting = asset;
        serializedSetting = new SerializedObject(setting);
    }

    #endregion
}
