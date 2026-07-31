using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public class PMR_ExcelPanel : EditorWindow
    {
        // ===== 持久化 (EditorPrefs 防 Domain Reload 丢失) =====
        private static string _lastExcelPath;
        private static string _lastScriptDir;
        private static string _lastSODir;
        private static string _lastJsonDir;
        private const string PrefScriptDir = "PMR_Excel_ScriptDir";
        private const string PrefSODir = "PMR_Excel_SODir";
        private const string PrefJsonDir = "PMR_Excel_JsonDir";
        private const string DefScriptDir = "Assets/Resources/ExcelData/Scripts";
        private const string DefSODir = "Assets/Resources/ExcelData/SO";
        private const string DefJsonDir = "Assets/Resources/ExcelData/Json";

        private string excelPath = "";
        private string[] sheetNames;
        private int selectedSheetIndex = -1;
        private Vector2 scrollPos;

        // 扫描结果
        private string typeName = "";
        private List<string> paramNames = new List<string>();
        private List<string> paramTypes = new List<string>();
        private List<List<string>> dataRows = new List<List<string>>();

        // 预览Tab
        private int previewTab = 0;
        private Vector2 previewScroll;
        private static readonly string[] previewTabs = { "C# 脚本", "SO 资产", "JSON" };

        // SO 配置
        private string soFileName = "";
        private string soMenuName = "Excel";
        private string jsonFileName = "";

        // 扫描缓存 (Domain Reload 后恢复)
        private static string ScanCachePath => Path.Combine(Application.temporaryCachePath, "pmr_excel_scan.json");

        // UI样式
        private GUIStyle headerStyle;
        private bool stylesBuilt;

        [MenuItem("PMR_Framework/Tools/Excel导表")]
        public static void Open()
        {
            var w = GetWindow<PMR_ExcelPanel>("Excel导表工具");
            w.minSize = new Vector2(480, 500);
            w.Show();
        }

        private void OnEnable()
        {
            excelPath = _lastExcelPath ?? "";
            if (!string.IsNullOrEmpty(excelPath) && File.Exists(excelPath))
                LoadSheetNames();

            // 从 EditorPrefs 恢复输出路径 (Domain Reload 后不丢失)
            _lastScriptDir = EditorPrefs.GetString(PrefScriptDir, DefScriptDir);
            _lastSODir = EditorPrefs.GetString(PrefSODir, DefSODir);
            _lastJsonDir = EditorPrefs.GetString(PrefJsonDir, DefJsonDir);

            LoadScanCache();
        }

        // 纹理缓存 (避免每帧创建新纹理)
        private static Dictionary<Color, Texture2D> _texCache = new Dictionary<Color, Texture2D>();

        private void OnDisable()
        {
            _lastExcelPath = excelPath;
            // 持久化输出路径到 EditorPrefs, 防止 Domain Reload 后还原默认值
            EditorPrefs.SetString(PrefScriptDir, _lastScriptDir);
            EditorPrefs.SetString(PrefSODir, _lastSODir);
            EditorPrefs.SetString(PrefJsonDir, _lastJsonDir);
            // 清理纹理缓存
            foreach (var t in _texCache.Values)
                DestroyImmediate(t);
            _texCache.Clear();
        }

        private void BuildStyles()
        {
            if (stylesBuilt) return;
            stylesBuilt = true;

            headerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 0, 4, 4)
            };
        }

        private void OnGUI()
        {
            BuildStyles();

            // ═══ 顶部横幅 ═══
            DrawBanner();

            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

            // ═══ 步骤 1: 选择文件 ═══
            DrawSection("选择 Excel 文件", Color.white, DrawFileSelector);

            if (sheetNames != null && sheetNames.Length > 0)
                DrawSection("选择 Sheet", new Color(0.6f, 0.9f, 0.6f), DrawSheetSelector);

            if (selectedSheetIndex >= 0)
                DrawSection("扫描", new Color(0.6f, 0.7f, 0.9f), DrawScanButton);

            if (paramNames.Count > 0)
            {
                DrawSection("字段定义", new Color(0.9f, 0.8f, 0.5f), DrawParamTable);
                DrawSection("脚本预览", new Color(0.9f, 0.6f, 0.6f), DrawScriptPreview);
                DrawSection("导入生成", new Color(0.5f, 0.9f, 0.5f), DrawImportSection);
            }

            EditorGUILayout.EndScrollView();
        }

        #region 绘制区域

        private void DrawBanner()
        {
            var bannerBg = MakeColorTex(new Color(0.15f, 0.15f, 0.18f));
            var bannerStyle = new GUIStyle { normal = { background = bannerBg }, padding = new RectOffset(12, 12, 10, 10) };

            EditorGUILayout.BeginHorizontal(bannerStyle, GUILayout.Height(36));
            EditorGUILayout.LabelField("PMR Excel 导表工具", headerStyle);
            GUILayout.FlexibleSpace();

            if (!string.IsNullOrEmpty(typeName) && dataRows.Count > 0)
            {
                var statStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.6f, 0.8f, 0.6f) } };
                EditorGUILayout.LabelField($"{typeName}  |  {dataRows.Count} 条数据", statStyle,
                    GUILayout.Height(24));
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(4);
        }

        private void DrawSection(string title, Color accent, Action drawContent)
        {
            var bg = MakeColorTex(new Color(0.17f, 0.17f, 0.17f));
            var boxStyle = new GUIStyle(EditorStyles.helpBox)
            {
                normal = { background = bg },
                padding = new RectOffset(10, 10, 8, 8),
                margin = new RectOffset(4, 4, 4, 4)
            };

            EditorGUILayout.BeginVertical(boxStyle);
            var titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                padding = new RectOffset(0, 0, 2, 4),
                normal = { textColor = accent }
            };
            EditorGUILayout.LabelField(title, titleStyle);

            // 标题下分割线
            var lineRect = EditorGUILayout.GetControlRect(false, 1);
            EditorGUI.DrawRect(lineRect, new Color(0.3f, 0.3f, 0.3f));
            EditorGUILayout.Space(4);

            drawContent();
            EditorGUILayout.EndVertical();
        }

        private void DrawFileSelector()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("文件路径", GUILayout.Width(52));
            excelPath = EditorGUILayout.TextField(excelPath);

            var btnStyle = new GUIStyle(GUI.skin.button) { fixedWidth = 64, fixedHeight = 20 };
            if (GUILayout.Button("浏览", btnStyle))
            {
                string path = EditorUtility.OpenFilePanel("选择 Excel 文件", "", "xlsx");
                if (!string.IsNullOrEmpty(path))
                {
                    excelPath = path;
                    _lastExcelPath = path;
                    ResetScan();
                    LoadSheetNames();
                }
            }
            if (GUILayout.Button("重新加载", btnStyle))
            {
                ResetScan();
                LoadSheetNames();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawSheetSelector()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("工作表", GUILayout.Width(52));

            int prev = selectedSheetIndex;
            selectedSheetIndex = EditorGUILayout.Popup(selectedSheetIndex, sheetNames);

            if (prev != selectedSheetIndex)
                ResetScan();

            EditorGUILayout.LabelField($"{sheetNames.Length} 个Sheet", GUILayout.Width(70));
            EditorGUILayout.EndHorizontal();
        }

        private void DrawScanButton()
        {
            EditorGUILayout.BeginHorizontal();
            var scanBtn = new GUIStyle(GUI.skin.button)
            {
                fixedHeight = 26,
                fontSize = 12,
                fontStyle = FontStyle.Bold
            };
            var scanBg = MakeColorTex(new Color(0.25f, 0.45f, 0.7f));
            scanBtn.normal.background = scanBg;
            scanBtn.normal.textColor = Color.white;
            scanBtn.hover.background = MakeColorTex(new Color(0.3f, 0.5f, 0.8f));

            if (GUILayout.Button("扫描", scanBtn, GUILayout.Width(80)))
            {
                ScanSheet();
            }

            if (!string.IsNullOrEmpty(typeName))
            {
                var infoStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    padding = new RectOffset(10, 0, 4, 0),
                    normal = { textColor = new Color(0.5f, 0.8f, 0.5f) }
                };
                EditorGUILayout.LabelField(
                    $"  {typeName} ({paramNames.Count} 字段, {dataRows.Count} 行)", infoStyle);
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawParamTable()
        {
            // 类名
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("类名", GUILayout.Width(52));
            typeName = EditorGUILayout.TextField(typeName, GUILayout.Width(200));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(4);

            // 字段表格
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("#", GUILayout.Width(24));
            EditorGUILayout.LabelField("字段名", EditorStyles.boldLabel, GUILayout.Width(140));
            EditorGUILayout.LabelField("类型", EditorStyles.boldLabel, GUILayout.Width(100));
            EditorGUILayout.LabelField("示例值", EditorStyles.miniLabel, GUILayout.MinWidth(80));
            EditorGUILayout.EndHorizontal();

            GUI.color = new Color(0.5f, 0.5f, 0.5f);
            EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);
            GUI.color = Color.white;

            for (int i = 0; i < paramNames.Count; i++)
            {
                if (string.IsNullOrEmpty(paramNames[i])) continue;

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField((i + 1).ToString(), GUILayout.Width(24));
                paramNames[i] = EditorGUILayout.TextField(paramNames[i], GUILayout.Width(140));
                if (i < paramTypes.Count)
                    paramTypes[i] = EditorGUILayout.TextField(paramTypes[i], GUILayout.Width(100));
                else
                    EditorGUILayout.LabelField("", GUILayout.Width(100));

                // 取第一行的示例值
                string sample = dataRows.Count > 0 && i < dataRows[0].Count ? dataRows[0][i] : "";
                sample = sample.Length > 18 ? sample.Substring(0, 15) + ".." : sample;
                EditorGUILayout.LabelField(sample, EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawScriptPreview()
        {
            if (paramNames.Count == 0) return;

            EditorGUILayout.LabelField($"共 {dataRows.Count} 行数据", EditorStyles.miniLabel);
            EditorGUILayout.Space(2);

            // Toolbar Tab
            previewTab = GUILayout.Toolbar(previewTab, previewTabs);

            // 内容
            string content = previewTab switch
            {
                0 => BuildScriptPreview(),
                1 => BuildSOPreview(),
                2 => BuildJsonPreview(),
                _ => ""
            };

            var codeStyle = new GUIStyle(EditorStyles.textArea)
            {
                fontSize = 11,
                wordWrap = false,
                richText = false,
                stretchHeight = true
            };

            // 只读 + 可滚动
            previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.MinHeight(180));
            GUI.enabled = false;
            EditorGUILayout.TextArea(content, codeStyle, GUILayout.ExpandHeight(true));
            GUI.enabled = true;
            EditorGUILayout.EndScrollView();
        }

        private string BuildScriptPreview()
        {
            if (string.IsNullOrEmpty(typeName) || paramNames.Count == 0)
                return "// 请先扫描 Excel";

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using UnityEngine;");
            sb.AppendLine();
            sb.AppendLine($"[Serializable]");
            sb.AppendLine($"public class {typeName}");
            sb.AppendLine("{");
            for (int i = 0; i < paramNames.Count; i++)
            {
                string pType = i < paramTypes.Count ? MapType(paramTypes[i]) : "string";
                sb.AppendLine($"    public {pType} {paramNames[i]};");
            }
            sb.AppendLine("}");
            sb.AppendLine();
            string fname = string.IsNullOrEmpty(soFileName) ? typeName : soFileName;
            string mname = string.IsNullOrEmpty(soMenuName) ? "Excel" : soMenuName;
            sb.AppendLine($"[CreateAssetMenu(fileName = \"{fname}\", menuName = \"{mname}/{fname}\")]");
            sb.AppendLine($"public class {typeName}SO : ScriptableObject");
            sb.AppendLine("{");
            string previewListName = char.ToLowerInvariant(typeName[0]) + typeName.Substring(1) + "s";
            sb.AppendLine($"    public List<{typeName}> {previewListName} = new List<{typeName}>();");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine($"// ---- 数据行: {dataRows.Count} ----");
            for (int r = 0; r < Mathf.Min(3, dataRows.Count); r++)
            {
                sb.Append("// ");
                for (int c = 0; c < paramNames.Count && c < dataRows[r].Count; c++)
                {
                    sb.Append($"{paramNames[c]}={dataRows[r][c]}");
                    if (c < paramNames.Count - 1) sb.Append(", ");
                }
                sb.AppendLine();
            }
            if (dataRows.Count > 3)
                sb.AppendLine($"// ... 共 {dataRows.Count} 行");
            return sb.ToString();
        }

        private string BuildSOPreview()
        {
            if (string.IsNullOrEmpty(typeName) || paramNames.Count == 0)
                return "// 请先扫描 Excel";

            var sb = new System.Text.StringBuilder();
            string assetName = string.IsNullOrEmpty(soFileName) ? typeName : soFileName;
            sb.AppendLine($"// {assetName}.asset (ScriptableObject)");
            sb.AppendLine($"// 路径: {_lastSODir}/{assetName}.asset");
            sb.AppendLine();

            for (int r = 0; r < Mathf.Min(5, dataRows.Count); r++)
            {
                sb.AppendLine($"// [{r}]");
                for (int c = 0; c < paramNames.Count && c < dataRows[r].Count; c++)
                {
                    string type = c < paramTypes.Count ? paramTypes[c] : "string";
                    sb.AppendLine($"//   {type} {paramNames[c]} = {dataRows[r][c]}");
                }
                sb.AppendLine();
            }
            if (dataRows.Count > 5)
                sb.AppendLine($"// ... 共 {dataRows.Count} 行");
            return sb.ToString();
        }

        private string BuildJsonPreview()
        {
            if (string.IsNullOrEmpty(typeName) || paramNames.Count == 0)
                return "[]";

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("[");

            int previewRows = dataRows.Count > 0 ? Mathf.Min(5, dataRows.Count) : 1;
            for (int r = 0; r < previewRows; r++)
            {
                sb.Append("  {");
                for (int c = 0; c < paramNames.Count; c++)
                {
                    string val = dataRows.Count > 0 && c < dataRows[r].Count ? dataRows[r][c] : "";
                    string name = paramNames[c];
                    bool isNum = c < paramTypes.Count &&
                        (paramTypes[c] == "int" || paramTypes[c] == "float" ||
                         paramTypes[c] == "double" || paramTypes[c] == "bool");

                    if (dataRows.Count > 0)
                        sb.Append(isNum
                            ? $"\"{name}\": {val}"
                            : $"\"{name}\": \"{EscapeJson(val)}\"");
                    else
                        sb.Append($"\"{name}\": \"\"");
                    if (c < paramNames.Count - 1) sb.Append(", ");
                }
                sb.Append("}");
                if (r < previewRows - 1 || dataRows.Count > previewRows) sb.Append(",");
                sb.AppendLine();
            }
            if (dataRows.Count > 5)
                sb.AppendLine($"  // ... 共 {dataRows.Count} 行");
            sb.AppendLine("]");
            return sb.ToString();
        }

        private void DrawImportSection()
        {
            // SO 配置
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("SO 文件", GUILayout.Width(52));
            soFileName = EditorGUILayout.TextField(soFileName, GUILayout.Width(150));
            EditorGUILayout.LabelField("菜单", GUILayout.Width(32));
            soMenuName = EditorGUILayout.TextField(soMenuName, GUILayout.Width(150));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(2);

            // JSON 文件名
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("JSON文件", GUILayout.Width(52));
            jsonFileName = EditorGUILayout.TextField(jsonFileName);
            EditorGUILayout.EndHorizontal();

            // C# 脚本输出目录
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("脚本目录", GUILayout.Width(52));
            _lastScriptDir = EditorGUILayout.TextField(_lastScriptDir);
            if (GUILayout.Button("..", GUILayout.Width(28)))
                _lastScriptDir = BrowseFolder("选择 C# 脚本输出目录", _lastScriptDir);
            EditorGUILayout.EndHorizontal();

            // SO 输出目录
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("SO 目录", GUILayout.Width(52));
            _lastSODir = EditorGUILayout.TextField(_lastSODir);
            if (GUILayout.Button("..", GUILayout.Width(28)))
                _lastSODir = BrowseFolder("选择 SO 资产输出目录", _lastSODir);
            EditorGUILayout.EndHorizontal();

            // JSON 输出目录
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("JSON目录", GUILayout.Width(52));
            _lastJsonDir = EditorGUILayout.TextField(_lastJsonDir);
            if (GUILayout.Button("..", GUILayout.Width(28)))
                _lastJsonDir = BrowseFolder("选择 JSON 输出目录", _lastJsonDir);
            EditorGUILayout.EndHorizontal();

            string jsonNamePreview = !string.IsNullOrEmpty(jsonFileName) ? jsonFileName : typeName;
            EditorGUILayout.HelpBox(
                $"C#:  {_lastScriptDir}/{typeName}SO.cs\n" +
                $"SO:  {_lastSODir}/{(string.IsNullOrEmpty(soFileName) ? typeName : soFileName)}.asset\n" +
                $"JSON:{_lastJsonDir}/{jsonNamePreview}.json", MessageType.Info);

            // 确认路径按钮
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("确定路径", GUILayout.Height(24), GUILayout.Width(80)))
            {
                SaveOutputPaths();
                EditorUtility.DisplayDialog("已确认", "输出路径已保存。", "确定");
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();

            // 按钮1: 生成C#类
            var btnBlue = new GUIStyle(GUI.skin.button)
            {
                fixedHeight = 30,
                fontSize = 11,
                fontStyle = FontStyle.Bold
            };
            btnBlue.normal.background = MakeColorTex(new Color(0.25f, 0.45f, 0.7f));
            btnBlue.normal.textColor = Color.white;
            btnBlue.hover.background = MakeColorTex(new Color(0.3f, 0.5f, 0.8f));

            if (GUILayout.Button("生成 C#", btnBlue))
                DoGenerateScript();

            // 按钮2: 生成SO
            bool hasScript = CanResolveSOType();
            GUI.enabled = hasScript;

            var btnGreen = new GUIStyle(GUI.skin.button)
            {
                fixedHeight = 30,
                fontSize = 11,
                fontStyle = FontStyle.Bold
            };
            if (hasScript)
            {
                btnGreen.normal.background = MakeColorTex(new Color(0.25f, 0.6f, 0.35f));
                btnGreen.normal.textColor = Color.white;
                btnGreen.hover.background = MakeColorTex(new Color(0.3f, 0.7f, 0.4f));
            }

            if (GUILayout.Button("生成 SO", btnGreen))
                DoGenerateSO();

            GUI.enabled = true;

            // 按钮3: 生成JSON
            var btnOrange = new GUIStyle(GUI.skin.button)
            {
                fixedHeight = 30,
                fontSize = 11,
                fontStyle = FontStyle.Bold
            };
            btnOrange.normal.background = MakeColorTex(new Color(0.65f, 0.4f, 0.15f));
            btnOrange.normal.textColor = Color.white;
            btnOrange.hover.background = MakeColorTex(new Color(0.75f, 0.5f, 0.2f));

            if (GUILayout.Button("生成 JSON", btnOrange))
                DoGenerateJson();

            EditorGUILayout.EndHorizontal();
        }
        #endregion

        #region 逻辑
        private void ResetScan()
        {
            paramNames.Clear();
            paramTypes.Clear();
            dataRows.Clear();
            typeName = "";
        }

        private void LoadSheetNames()
        {
            try
            {
                sheetNames = PMR_ExcelReader.GetSheetNames(excelPath);
                selectedSheetIndex = sheetNames.Length > 0 ? 0 : -1;
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("错误", $"读取 Excel 失败:\n{e.Message}", "确定");
            }
        }

        private void ScanSheet()
        {
            try
            {
                var rows = PMR_ExcelReader.ReadSheet(excelPath, sheetNames[selectedSheetIndex]);
                paramNames.Clear();
                paramTypes.Clear();
                dataRows.Clear();
                typeName = "";

                foreach (var row in rows)
                {
                    if (row.Count == 0) continue;
                    string firstCell = row[0]?.Trim() ?? "";

                    if (firstCell.StartsWith("##"))
                        continue;

                    if (firstCell.Equals("$Class", StringComparison.OrdinalIgnoreCase))
                    {
                        typeName = row.Count > 1 ? row[1]?.Trim() : "";
                        continue;
                    }

                    if (firstCell.StartsWith("$type-name", StringComparison.OrdinalIgnoreCase))
                    {
                        paramNames = row.Skip(1).Select(c => c?.Trim() ?? "").ToList();
                        continue;
                    }

                    if (firstCell.StartsWith("$type", StringComparison.OrdinalIgnoreCase))
                    {
                        paramTypes = row.Skip(1).Select(c => c?.Trim() ?? "string").ToList();
                        continue;
                    }

                    dataRows.Add(row.Skip(1).ToList());
                }

                if (paramTypes.Count == 0 && paramNames.Count > 0)
                    paramTypes = Enumerable.Repeat("string", paramNames.Count).ToList();

                if (string.IsNullOrEmpty(typeName))
                    typeName = sheetNames[selectedSheetIndex] + "Data";

                // 自动填充SO/JSON文件名
                if (string.IsNullOrEmpty(soFileName))
                    soFileName = typeName + "SO";
                if (string.IsNullOrEmpty(jsonFileName))
                    jsonFileName = typeName;
                if (string.IsNullOrEmpty(soMenuName) || soMenuName == "Excel")
                    soMenuName = "Excel";

                Debug.Log($"[PMR_Excel] 扫描完成: {typeName} | {paramNames.Count}字段 | {dataRows.Count}行");

                SaveScanCache();

                // 自动滚动到结果区域
                scrollPos = new Vector2(0, float.MaxValue);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("错误", $"扫描失败:\n{e.Message}", "确定");
            }
        }

        private string BrowseFolder(string title, string fallback)
        {
            string dataPath = Application.dataPath.Replace("/", "\\");
            string startPath = fallback.StartsWith("Assets") ? dataPath + fallback.Substring(6) : dataPath;
            string selected = EditorUtility.OpenFolderPanel(title, startPath, "");
            if (string.IsNullOrEmpty(selected)) return fallback;
            selected = selected.Replace("/", "\\");
            return selected.StartsWith(dataPath) ? "Assets" + selected.Substring(dataPath.Length) : fallback;
        }

        private void SaveOutputPaths()
        {
            EditorPrefs.SetString(PrefScriptDir, _lastScriptDir);
            EditorPrefs.SetString(PrefSODir, _lastSODir);
            EditorPrefs.SetString(PrefJsonDir, _lastJsonDir);
        }

        private bool CanResolveSOType()
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            string soTypeName = typeName + "SO";
            return AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => a.GetTypes())
                .Any(t => t.Name == soTypeName && typeof(ScriptableObject).IsAssignableFrom(t));
        }

        private void DoGenerateScript()
        {
            try
            {
                SaveOutputPaths();

                string scriptPath = $"{_lastScriptDir}/{typeName}SO.cs";
                if (File.Exists(scriptPath))
                {
                    if (!EditorUtility.DisplayDialog("覆盖确认",
                        $"文件已存在:\n{scriptPath}\n\n是否覆盖?", "覆盖", "取消"))
                        return;
                }

                if (!Directory.Exists(_lastScriptDir))
                    Directory.CreateDirectory(_lastScriptDir);

                string generatedPath = GenerateDataClass(_lastScriptDir, typeName);
                AssetDatabase.Refresh();

                EditorUtility.DisplayDialog("完成",
                    $"C# 类已生成\n{generatedPath}\n\n等待编译完成后即可生成 SO 资产。", "确定");
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("错误", $"生成失败:\n{e.Message}", "确定");
            }
        }

        private void DoGenerateSO()
        {
            try
            {
                SaveOutputPaths();
                string soTypeName = typeName + "SO";
                var type = AppDomain.CurrentDomain.GetAssemblies()
                    .SelectMany(a => a.GetTypes())
                    .FirstOrDefault(t => t.Name == soTypeName && typeof(ScriptableObject).IsAssignableFrom(t));

                if (type == null)
                {
                    EditorUtility.DisplayDialog("提示",
                        $"未找到类型 {soTypeName}\n请先生成 C# 类并等待编译完成。", "确定");
                    return;
                }

                if (!Directory.Exists(_lastSODir))
                    Directory.CreateDirectory(_lastSODir);

                var so = CreateInstance(type);
                FillSOData(so, type);

                string assetName = string.IsNullOrEmpty(soFileName) ? typeName : soFileName;
                string assetPath = $"{_lastSODir}/{assetName}.asset";

                // 如果已存在同名资产则删除
                if (AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath) != null)
                    AssetDatabase.DeleteAsset(assetPath);

                AssetDatabase.CreateAsset(so, assetPath);
                EditorUtility.SetDirty(so);
                AssetDatabase.SaveAssets();

                Selection.activeObject = so;
                EditorGUIUtility.PingObject(so);
                EditorUtility.DisplayDialog("完成", $"SO 已创建\n{assetPath}", "确定");
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("错误", $"生成失败:\n{e.Message}", "确定");
            }
        }

        private void DoGenerateJson()
        {
            try
            {
                SaveOutputPaths();
                if (!Directory.Exists(_lastJsonDir))
                    Directory.CreateDirectory(_lastJsonDir);

                string jsonName = !string.IsNullOrEmpty(jsonFileName) ? jsonFileName : typeName;
                string jsonPath = $"{_lastJsonDir}/{jsonName}.json";
                string json = GenerateJsonString();
                File.WriteAllText(jsonPath, json);
                AssetDatabase.Refresh();

                EditorUtility.DisplayDialog("完成", $"JSON 已生成\n{jsonPath}", "确定");
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("错误", $"生成 JSON 失败:\n{e.Message}", "确定");
            }
        }

        private string GenerateJsonString()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("[");
            for (int r = 0; r < dataRows.Count; r++)
            {
                sb.Append("  {");
                for (int c = 0; c < paramNames.Count && c < dataRows[r].Count; c++)
                {
                    string val = dataRows[r][c];
                    string name = paramNames[c];
                    bool isNum = c < paramTypes.Count &&
                        (paramTypes[c] == "int" || paramTypes[c] == "float" || paramTypes[c] == "double" || paramTypes[c] == "bool");
                    sb.Append(isNum
                        ? $"\"{name}\":{val}"
                        : $"\"{name}\":\"{EscapeJson(val)}\"");
                    if (c < paramNames.Count - 1) sb.Append(", ");
                }
                sb.Append("}");
                if (r < dataRows.Count - 1) sb.Append(",");
                sb.AppendLine();
            }
            sb.AppendLine("]");
            return sb.ToString();
        }

        private string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
        }
        private void FillSOData(ScriptableObject so, Type soType)
        {
            string listFieldName = char.ToLowerInvariant(typeName[0]) + typeName.Substring(1) + "s";
            var itemsField = soType.GetField(listFieldName);
            if (itemsField == null)
            {
                Debug.LogError($"[PMR_Excel] SO类型 {soType.Name} 缺少 {listFieldName} 字段");
                return;
            }

            var itemType = itemsField.FieldType.GetGenericArguments()[0];
            var list = Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType));
            var addMethod = list.GetType().GetMethod("Add");

            foreach (var row in dataRows)
            {
                var item = Activator.CreateInstance(itemType);
                for (int i = 0; i < paramNames.Count && i < row.Count; i++)
                {
                    string val = row[i] ?? "";
                    var field = itemType.GetField(paramNames[i]);
                    if (field == null)
                    {
                        Debug.LogWarning($"[PMR_Excel] 字段 {paramNames[i]} 在类型 {itemType.Name} 中未找到");
                        continue;
                    }
                    object converted = ConvertValue(val, field.FieldType);
                    field.SetValue(item, converted);
                }
                addMethod.Invoke(list, new[] { item });
            }

            itemsField.SetValue(so, list);
            Debug.Log($"[PMR_Excel] SO数据填充完成: {dataRows.Count} 条");
        }

        private object ConvertValue(string str, Type targetType)
        {
            if (string.IsNullOrEmpty(str)) return targetType.IsValueType ? Activator.CreateInstance(targetType) : null;

            try
            {
                if (targetType == typeof(int)) return int.Parse(str);
                if (targetType == typeof(float)) return float.Parse(str);
                if (targetType == typeof(double)) return double.Parse(str);
                if (targetType == typeof(bool)) return bool.Parse(str);
                if (targetType == typeof(string)) return str;
                if (targetType == typeof(Vector3))
                {
                    var p = str.Split(',');
                    return p.Length >= 3 ? new Vector3(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2])) : Vector3.zero;
                }
                if (targetType == typeof(Vector2))
                {
                    var p = str.Split(',');
                    return p.Length >= 2 ? new Vector2(float.Parse(p[0]), float.Parse(p[1])) : Vector2.zero;
                }
            }
            catch { }
            return targetType.IsValueType ? Activator.CreateInstance(targetType) : null;
        }

        private string GenerateDataClass(string dir, string name)
        {
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string fileName = string.IsNullOrEmpty(soFileName) ? name : soFileName;
            string menuName = string.IsNullOrEmpty(soMenuName) ? "Excel" : soMenuName;

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using UnityEngine;");
            sb.AppendLine();
            sb.AppendLine($"[Serializable]");
            sb.AppendLine($"public class {name}");
            sb.AppendLine("{");
            for (int i = 0; i < paramNames.Count; i++)
            {
                string pType = i < paramTypes.Count ? MapType(paramTypes[i]) : "string";
                sb.AppendLine($"    public {pType} {paramNames[i]};");
            }
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine($"[CreateAssetMenu(fileName = \"{fileName}\", menuName = \"{menuName}/{fileName}\")]");
            sb.AppendLine($"public class {name}SO : ScriptableObject");
            sb.AppendLine("{");
            string listFieldName = char.ToLowerInvariant(name[0]) + name.Substring(1) + "s";
            sb.AppendLine($"    public List<{name}> {listFieldName} = new List<{name}>();");
            sb.AppendLine("}");

            string path = $"{dir}/{name}SO.cs";
            File.WriteAllText(path, sb.ToString());
            return path;
        }

        private string MapType(string excelType)
        {
            return excelType.ToLower() switch
            {
                "int" => "int",
                "float" => "float",
                "double" => "double",
                "bool" => "bool",
                "string" => "string",
                "vector3" => "Vector3",
                "vector2" => "Vector2",
                _ => "string"
            };
        }

        /// <summary>生成纯色 1x1 Texture2D (带缓存, 窗口关闭时清理)</summary>
        private Texture2D MakeColorTex(Color color)
        {
            if (!_texCache.TryGetValue(color, out var t) || t == null)
            {
                t = new Texture2D(1, 1);
                t.SetPixel(0, 0, color);
                t.Apply();
                t.hideFlags = HideFlags.HideAndDontSave;
                _texCache[color] = t;
            }
            return t;
        }

        [Serializable]
        private class ScanCacheData
        {
            public string typeName;
            public string[] paramNames;
            public string[] paramTypes;
            public string[] dataRows;  // 每行用 \t 分隔各列
            public string soFileName;
            public string soMenuName;
            public string jsonFileName;
        }

        private void SaveScanCache()
        {
            try
            {
                var cache = new ScanCacheData
                {
                    typeName = typeName,
                    paramNames = paramNames.ToArray(),
                    paramTypes = paramTypes.ToArray(),
                    dataRows = dataRows.Select(r => string.Join("\t", r)).ToArray(),
                    soFileName = soFileName,
                    soMenuName = soMenuName,
                    jsonFileName = jsonFileName
                };
                string json = JsonUtility.ToJson(cache);
                File.WriteAllText(ScanCachePath, json);
            }
            catch { }
        }

        private void LoadScanCache()
        {
            try
            {
                if (!File.Exists(ScanCachePath)) return;
                string json = File.ReadAllText(ScanCachePath);
                var cache = JsonUtility.FromJson<ScanCacheData>(json);
                if (cache == null) return;

                typeName = cache.typeName ?? "";
                paramNames = (cache.paramNames ?? new string[0]).ToList();
                paramTypes = (cache.paramTypes ?? new string[0]).ToList();
                dataRows = (cache.dataRows ?? new string[0])
                    .Select(r => r.Split('\t').ToList()).ToList();
                soFileName = cache.soFileName ?? "";
                soMenuName = cache.soMenuName ?? "Excel";
                jsonFileName = cache.jsonFileName ?? "";
            }
            catch { File.Delete(ScanCachePath); }
        }
        #endregion
    }
}
