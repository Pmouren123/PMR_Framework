using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Tools.Editor
{
    public sealed class CreateMultipleMonoScriptsWindow : EditorWindow
    {
        private const string ControlNameFirstRow = "CreateMultiMono.Name.0";

        [Serializable]
        private sealed class ScriptEntry
        {
            public string className = string.Empty;
            public string ns = string.Empty;
            public string baseClass = string.Empty;
            public MonoScriptKind kind;
        }

        private string _folder = "Assets";
        private string _defaultNamespace = string.Empty;
        private string _defaultBaseClass = MonoScriptNameUtility.DefaultBaseClass;
        private readonly List<ScriptEntry> _entries = new List<ScriptEntry>();
        private Vector2 _listScroll;
        private Vector2 _previewScroll;
        private bool _focusFirstField = true;
        private string _status = string.Empty;
        private MessageType _statusType = MessageType.None;

        public static void Open(string folder)
        {
            CreateMultipleMonoScriptsWindow window = CreateInstance<CreateMultipleMonoScriptsWindow>();
            window.titleContent = new GUIContent("创建多个 C# 脚本");
            window.minSize = new Vector2(760f, 500f);
            window._folder = MonoScriptPathUtility.NormalizeAssetPath(folder);
            window._defaultNamespace = MonoScriptPathUtility.InferNamespace(window._folder);
            window._defaultBaseClass = MonoScriptNameUtility.DefaultBaseClass;
            window.ResetEntries(5);
            window.CenterOnMainWindow(900f, 580f);
            window.ShowUtility();
            window.Focus();
        }

        private void OnGUI()
        {
            HandleWindowShortcuts();

            EditorGUILayout.Space(8f);
            DrawHeader();
            EditorGUILayout.Space(6f);
            DrawFolder();
            EditorGUILayout.Space(4f);
            DrawDefaultNamespace();
            EditorGUILayout.Space(4f);
            DrawDefaultBaseClass();
            EditorGUILayout.Space(8f);
            DrawScriptList();
            EditorGUILayout.Space(6f);
            DrawPreview();
            DrawStatus();
            GUILayout.FlexibleSpace();
            DrawButtons();
            EditorGUILayout.Space(8f);
        }

        private void DrawHeader()
        {
            EditorGUILayout.BeginHorizontal();
            GUIContent icon = EditorGUIUtility.IconContent("cs Script Icon");
            GUILayout.Label(icon, GUILayout.Width(28f), GUILayout.Height(28f));
            EditorGUILayout.BeginVertical();
            GUILayout.Label("创建多个 C# 脚本", EditorStyles.boldLabel);
            GUILayout.Label("逐行选择 class、interface、enum 或 struct，可混合批量创建。", EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawFolder()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("保存到", GUILayout.Width(56f));
            EditorGUILayout.SelectableLabel(_folder, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            if (GUILayout.Button("定位", GUILayout.Width(48f)))
            {
                UnityEngine.Object folderObject = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(_folder);
                if (folderObject != null)
                {
                    EditorGUIUtility.PingObject(folderObject);
                    Selection.activeObject = folderObject;
                }
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawDefaultNamespace()
        {
            EditorGUILayout.LabelField("默认 Namespace", EditorStyles.boldLabel);
            _defaultNamespace = EditorGUILayout.TextField(_defaultNamespace);
            EditorGUILayout.LabelField("单行 Namespace 留空时使用默认值；也可写成 GameCore.Combat。", EditorStyles.miniLabel);
        }

        private void DrawDefaultBaseClass()
        {
            EditorGUILayout.LabelField("默认基类（仅 Class）", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            _defaultBaseClass = EditorGUILayout.TextField(_defaultBaseClass);
            if (GUILayout.Button("选择基类 ▾", GUILayout.Width(96f)))
                ShowBaseClassMenu(_defaultBaseClass, false, value => _defaultBaseClass = value);
            if (GUILayout.Button("Mono", GUILayout.Width(48f)))
                _defaultBaseClass = "MonoBehaviour";
            if (GUILayout.Button("SO", GUILayout.Width(36f)))
                _defaultBaseClass = "ScriptableObject";
            if (GUILayout.Button("无", GUILayout.Width(36f)))
                _defaultBaseClass = string.Empty;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("Class 可选择 PMR 基类或手动输入；单例中的 {ClassName} 自动替换为各行类名。", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("Class 行留空使用默认基类；填 - 或 none 取消继承。其他类型不使用默认基类。", EditorStyles.miniLabel);
        }

        private void DrawScriptList()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("脚本列表", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ 添加脚本", GUILayout.Width(88f)))
            {
                _entries.Add(new ScriptEntry());
                _status = string.Empty;
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("脚本名", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField("类型", EditorStyles.miniBoldLabel, GUILayout.Width(88f));
            EditorGUILayout.LabelField("Namespace", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField("基类 / 接口 / 枚举底层类型", EditorStyles.miniBoldLabel);
            GUILayout.Space(26f);
            EditorGUILayout.EndHorizontal();

            _listScroll = EditorGUILayout.BeginScrollView(_listScroll, GUILayout.MinHeight(150f));
            for (int i = 0; i < _entries.Count; i++)
                DrawEntryRow(i);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawEntryRow(int index)
        {
            ScriptEntry entry = _entries[index];
            EditorGUILayout.BeginHorizontal();

            string nameControl = index == 0 ? ControlNameFirstRow : $"CreateMultiMono.Name.{index}";
            GUI.SetNextControlName(nameControl);
            entry.className = EditorGUILayout.TextField(entry.className);

            if (_focusFirstField && index == 0 && Event.current.type == EventType.Repaint)
            {
                EditorGUI.FocusTextInControl(ControlNameFirstRow);
                _focusFirstField = false;
            }

            entry.kind = (MonoScriptKind)EditorGUILayout.EnumPopup(entry.kind, GUILayout.Width(88f));

            DrawHintField(
                $"CreateMultiMono.NS.{index}",
                ref entry.ns,
                string.IsNullOrWhiteSpace(_defaultNamespace) ? string.Empty : _defaultNamespace.Trim());

            string baseHint;
            switch (entry.kind)
            {
                case MonoScriptKind.Interface:
                    baseHint = "父接口（可留空）";
                    break;
                case MonoScriptKind.Enum:
                    baseHint = "int（可填 byte 等）";
                    break;
                case MonoScriptKind.Struct:
                    baseHint = "实现接口（可留空）";
                    break;
                default:
                    baseHint = string.IsNullOrWhiteSpace(_defaultBaseClass) ? "不继承" : _defaultBaseClass.Trim();
                    break;
            }
            EditorGUILayout.BeginHorizontal();
            DrawHintField($"CreateMultiMono.Base.{index}", ref entry.baseClass, baseHint);
            if (entry.kind == MonoScriptKind.Class && GUILayout.Button("▾", GUILayout.Width(22f)))
                ShowBaseClassMenu(entry.baseClass, true, value => entry.baseClass = value);
            EditorGUILayout.EndHorizontal();

            if (GUILayout.Button("×", GUILayout.Width(22f)))
            {
                _entries.RemoveAt(index);
                if (_entries.Count == 0)
                    _entries.Add(new ScriptEntry());
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.EndHorizontal();
        }

        private void ShowBaseClassMenu(string current, bool allowDefault, Action<string> select)
        {
            var menu = new GenericMenu();
            if (allowDefault)
                AddBaseClassMenuItem(menu, "使用默认基类", string.Empty, current, select);
            AddBaseClassMenuItem(menu, "无继承", allowDefault ? "none" : string.Empty, current, select);
            menu.AddSeparator(string.Empty);
            AddBaseClassMenuItem(menu, "Unity/MonoBehaviour", "MonoBehaviour", current, select);
            AddBaseClassMenuItem(menu, "Unity/ScriptableObject", "ScriptableObject", current, select);
            menu.AddSeparator(string.Empty);
            AddBaseClassMenuItem(menu, "PMR/PMR_BaseSystem", "PMR_BaseSystem", current, select);
            AddBaseClassMenuItem(menu, "PMR/PMR_BaseModel", "PMR_BaseModel", current, select);
            AddBaseClassMenuItem(menu, "PMR/BaseSlot", "BaseSlot", current, select);
            AddBaseClassMenuItem(menu, "PMR/PMR_BaseCommand", "PMR_BaseCommand", current, select);
            AddBaseClassMenuItem(menu, "PMR/PMR_BaseCommand<int>", "PMR_BaseCommand<int>", current, select);
            AddBaseClassMenuItem(menu, "PMR/PMR_BaseCommand<string>", "PMR_BaseCommand<string>", current, select);
            AddBaseClassMenuItem(menu, "PMR/PMR_Singleton<当前类>", "PMR_Singleton<{ClassName}>", current, select);
            AddBaseClassMenuItem(menu, "PMR/PMR_MonoSingleton<当前类>", "PMR_MonoSingleton<{ClassName}>", current, select);
            menu.ShowAsContext();
        }

        private void AddBaseClassMenuItem(GenericMenu menu, string label, string value, string current, Action<string> select)
        {
            bool selected = string.Equals(current?.Trim() ?? string.Empty, value, StringComparison.Ordinal);
            menu.AddItem(new GUIContent(label), selected, () =>
            {
                // Commit the active text field before assigning a menu selection.
                GUI.FocusControl(null);
                select(value);
                _status = string.Empty;
                Repaint();
            });
        }

        private static void DrawHintField(string controlName, ref string value, string hint)
        {
            Rect rect = EditorGUILayout.GetControlRect();
            GUI.SetNextControlName(controlName);
            value = EditorGUI.TextField(rect, value);
            if (!string.IsNullOrEmpty(value) || string.IsNullOrEmpty(hint))
                return;
            if (GUI.GetNameOfFocusedControl() == controlName)
                return;

            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.45f);
            Rect hintRect = new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height);
            GUI.Label(hintRect, hint, EditorStyles.miniLabel);
            GUI.color = old;
        }

        private void DrawPreview()
        {
            List<MonoScriptCreatePlan> plans = CollectPlans(out List<string> errors);
            EditorGUILayout.LabelField($"预览（{plans.Count} 个）", EditorStyles.boldLabel);

            if (errors.Count > 0)
                EditorGUILayout.HelpBox(string.Join("\n", errors), MessageType.Warning);

            if (plans.Count == 0)
            {
                EditorGUILayout.HelpBox("填写至少一个合法脚本名后，将在此预览生成路径。", MessageType.Info);
                return;
            }

            _previewScroll = EditorGUILayout.BeginScrollView(_previewScroll, GUILayout.MinHeight(72f), GUILayout.MaxHeight(120f));
            foreach (MonoScriptCreatePlan plan in plans)
            {
                string nsText = string.IsNullOrEmpty(plan.Namespace) ? "(全局命名空间)" : plan.Namespace;
                string baseText = string.IsNullOrEmpty(plan.BaseClass) ? string.Empty : $" : {plan.BaseClass}";
                string keyword = MonoScriptNameUtility.GetDeclarationKeyword(plan.Kind);
                string exists = plan.Exists ? "  [已存在]" : string.Empty;
                EditorGUILayout.LabelField(
                    $"{keyword} {plan.ClassName}{baseText}  |  {nsText}  →  {plan.AssetPath}{exists}",
                    EditorStyles.miniLabel);
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawStatus()
        {
            if (string.IsNullOrEmpty(_status) || _statusType == MessageType.None)
                return;
            EditorGUILayout.HelpBox(_status, _statusType);
        }

        private void DrawButtons()
        {
            List<MonoScriptCreatePlan> plans = CollectPlans(out _);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("取消", GUILayout.Height(28f)))
                Close();

            EditorGUI.BeginDisabledGroup(plans.Count == 0);
            GUI.backgroundColor = new Color(0.45f, 0.85f, 0.5f);
            if (GUILayout.Button($"创建 {plans.Count} 个脚本", GUILayout.Height(28f), GUILayout.MinWidth(160f)))
                CreateScripts(plans);
            GUI.backgroundColor = Color.white;
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
        }

        private void HandleWindowShortcuts()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown)
                return;

            if (e.keyCode == KeyCode.Escape)
            {
                e.Use();
                Close();
                return;
            }

            if (e.keyCode == KeyCode.Return && (e.control || e.command))
            {
                List<MonoScriptCreatePlan> plans = CollectPlans(out _);
                if (plans.Count > 0)
                {
                    e.Use();
                    CreateScripts(plans);
                }
            }
        }

        private void CreateScripts(List<MonoScriptCreatePlan> plans)
        {
            if (plans == null || plans.Count == 0)
                return;

            var existing = new List<string>();
            foreach (MonoScriptCreatePlan plan in plans)
            {
                if (plan.Exists)
                    existing.Add(plan.AssetPath);
            }

            bool overwrite = false;
            if (existing.Count > 0)
            {
                string message = "以下文件已存在，将跳过：\n\n" + string.Join("\n", existing);
                int remaining = plans.Count - existing.Count;
                if (remaining == 0)
                {
                    EditorUtility.DisplayDialog("创建多个 C# 脚本", message + "\n\n没有可创建的新脚本。", "确定");
                    return;
                }

                message += "\n\n是否继续创建其余脚本？";
                if (!EditorUtility.DisplayDialog("创建多个 C# 脚本", message, "继续创建", "取消"))
                    return;
            }

            var specs = new List<MonoScriptCreateSpec>(plans.Count);
            foreach (MonoScriptCreatePlan plan in plans)
                specs.Add(new MonoScriptCreateSpec(plan.ClassName, plan.Namespace, plan.BaseClass ?? string.Empty, plan.Kind));

            MonoScriptCreateResult result = MonoScriptCreator.Create(
                _folder,
                _defaultNamespace,
                specs,
                new MonoScriptCreateOptions
                {
                    DefaultBaseClass = _defaultBaseClass,
                    Overwrite = overwrite,
                    RefreshAssetDatabase = true,
                    PingAndSelect = true
                });

            if (!result.Succeeded)
            {
                _status = result.ToString();
                _statusType = MessageType.Error;
                return;
            }

            Debug.Log($"已创建 {result.CreatedPaths.Count} 个脚本：\n" + string.Join("\n", result.CreatedPaths));
            Close();
        }

        private List<MonoScriptCreatePlan> CollectPlans(out List<string> errors)
        {
            errors = new List<string>();
            return MonoScriptCreator.Plan(_folder, _defaultNamespace, _defaultBaseClass, CollectSpecs(), errors);
        }

        private List<MonoScriptCreateSpec> CollectSpecs()
        {
            var specs = new List<MonoScriptCreateSpec>(_entries.Count);
            foreach (ScriptEntry entry in _entries)
            {
                specs.Add(new MonoScriptCreateSpec(
                    entry.className == null ? string.Empty : entry.className,
                    entry.ns,
                    ToSpecBaseClass(entry.baseClass),
                    entry.kind));
            }

            return specs;
        }

        private static string ToSpecBaseClass(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            if (MonoScriptNameUtility.IsNoneBaseClassToken(raw))
                return string.Empty;
            return raw.Trim();
        }

        private void ResetEntries(int count)
        {
            _entries.Clear();
            for (int i = 0; i < count; i++)
                _entries.Add(new ScriptEntry());
        }

        private void CenterOnMainWindow(float width, float height)
        {
            Rect main = new Rect(120f, 80f, 1280f, 720f);
            try
            {
                main = EditorGUIUtility.GetMainWindowPosition();
            }
            catch (Exception)
            {
            }

            position = new Rect(
                main.x + Mathf.Max(0f, (main.width - width) * 0.5f),
                main.y + Mathf.Max(0f, (main.height - height) * 0.32f),
                width,
                height);
        }
    }
}
