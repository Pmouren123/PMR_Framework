using System;
using System.IO;
using System.Linq;
using System.Text;
using Tools.Editor;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace PMR.Editor
{
    internal sealed class CliCommandCreateWindow : EditorWindow
    {
        [SerializeField] private bool editorCommand;
        [SerializeField] private string className = "NewCommand", commandName = "Test", ns = "";
        [SerializeField] private string hint = "<参数>", description = "请填写命令说明";
        [SerializeField] private string folder;
        [SerializeField] private bool pathMapping;
        [SerializeField] private string hostTypeName = "";
        private TextAsset template;
        private string error;
        private Vector2 previewScroll;
        private Action<string> created;

        internal static void Open(bool editorCommand, Action<string> created)
        {
            var window = CreateInstance<CliCommandCreateWindow>();
            window.editorCommand = editorCommand;
            window.created = created;
            window.folder = editorCommand ? "Assets/Editor/Commands" : "Assets/Scripts/Commands";
            window.titleContent = new GUIContent(editorCommand ? "新建 EditorCommand" : "新建 CLICommand");
            window.template = AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(
                editorCommand ? CliCommandScriptTemplate.EditorTemplateGuid : CliCommandScriptTemplate.RuntimeTemplateGuid));
            window.minSize = new Vector2(620, 540);
            window.ShowUtility();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(editorCommand ? "EditorCommand 模板" : "CLICommand 模板", EditorStyles.boldLabel);
            template = (TextAsset)EditorGUILayout.ObjectField("模板文件", template, typeof(TextAsset), false);
            className = EditorGUILayout.TextField("类名", className);
            ns = EditorGUILayout.TextField("命名空间", ns);
            commandName = EditorGUILayout.TextField("CLI 调用名", commandName);
            hint = EditorGUILayout.TextField("参数提示", hint);
            description = EditorGUILayout.TextField("说明", description);
            if (editorCommand) pathMapping = EditorGUILayout.Toggle("启用路径映射", pathMapping);
            else hostTypeName = EditorGUILayout.TextField(new GUIContent("宿主 System 类型", "直接输入类型名，例如 TestSystem 或 Game.TestSystem；重名时填写完整命名空间。"), hostTypeName);
            using (new EditorGUILayout.HorizontalScope())
            {
                folder = EditorGUILayout.TextField("保存目录", folder);
                if (GUILayout.Button("选择", GUILayout.Width(48)))
                {
                    string selected = EditorUtility.OpenFolderPanel("选择脚本保存目录", Application.dataPath, "");
                    if (!string.IsNullOrEmpty(selected))
                    {
                        string relative = FileUtil.GetProjectRelativePath(selected);
                        if (relative == "Assets" || relative.StartsWith("Assets/", StringComparison.Ordinal)) folder = relative;
                        else error = "请选择当前项目 Assets 下的目录。";
                    }
                }
            }
            EditorGUILayout.HelpBox(editorCommand
                ? "生成在 Editor 目录中；目标程序集需要引用 PMRFrameworkEditor 和 PMRFramework。无需 System 注册，编译后会自动发现。"
                : "直接输入宿主 System 类型名，例如 TestSystem 或 Game.TestSystem。使用 CliCommand<TSystem, string> 模板；自动添加 RegisterCLICommand，宿主就绪后显示命令。", MessageType.Info);
            string source = null, validation = null;
            try { source = BuildSource(); }
            catch (ArgumentException exception) { validation = exception.Message; }
            EditorGUILayout.LabelField("代码预览", EditorStyles.boldLabel);
            previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.MinHeight(160));
            string preview = source ?? validation;
            EditorGUILayout.SelectableLabel(preview, EditorStyles.textArea, GUILayout.Height(
                Mathf.Max(180, EditorStyles.textArea.CalcHeight(new GUIContent(preview), Mathf.Max(100, position.width - 40)))));
            EditorGUILayout.EndScrollView();
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("取消", GUILayout.Width(75))) Close();
                using (new EditorGUI.DisabledScope(source == null))
                    if (GUILayout.Button("从模板创建", GUILayout.Width(110))) CreateScript(source);
            }
            EditorGUILayout.Space(8);
        }

        private string BuildSource()
        {
            if (template == null) throw new ArgumentException("请选择命令模板文件。");
            Type host = editorCommand ? null : ResolveHostType();
            string typeName = host?.FullName.Replace('+', '.');
            string source = CliCommandScriptTemplate.Build(template.text, editorCommand, className.Trim(), ns.Trim(),
                commandName.Trim(), hint, description, typeName, pathMapping);
            if (source.Contains("{{")) throw new ArgumentException("模板含有未知或未替换的占位符。");
            return source;
        }

        private Type ResolveHostType()
        {
            string name = (hostTypeName ?? "").Trim();
            if (name.StartsWith("global::", StringComparison.Ordinal)) name = name.Substring("global::".Length);
            if (name.Length == 0) throw new ArgumentException("请输入宿主 System 类型名，例如 TestSystem 或 Game.TestSystem。");
            var matches = TypeCache.GetTypesDerivedFrom<PMR_BaseSystem>().Where(type =>
                type.FullName?.Replace('+', '.') == name || type.Name == name).ToArray();
            if (matches.Length == 0) throw new ArgumentException("找不到宿主 System 类型：" + name + "。请检查名称及脚本编译状态。");
            if (matches.Length > 1) throw new ArgumentException("宿主 System 类型重名，请输入完整命名空间：" + string.Join("、", matches.Select(type => type.FullName.Replace('+', '.'))));
            var host = matches[0];
            if (host.IsAbstract || !host.IsVisible || host.ContainsGenericParameters)
                throw new ArgumentException("宿主必须是公开、非抽象且不含未绑定泛型参数的 PMR_BaseSystem 派生类。");
            return host;
        }

        private void CreateScript(string source)
        {
            try
            {
                string destination = (folder ?? "").Replace('\\', '/').Trim().TrimEnd('/');
                if (destination != "Assets" && !destination.StartsWith("Assets/", StringComparison.Ordinal))
                    throw new ArgumentException("保存目录必须位于 Assets 下。");
                if (destination.Split('/').Any(part => part == "." || part == ".." || part.Length == 0))
                    throw new ArgumentException("保存目录不能包含空段或相对跳转。");
                bool hasEditor = destination.Split('/').Any(part => part.Equals("Editor", StringComparison.OrdinalIgnoreCase));
                if (editorCommand && !hasEditor) destination += "/Editor/Commands";
                if (!editorCommand && hasEditor) throw new ArgumentException("CLICommand 必须放在运行时目录，不能位于 Editor 文件夹下。");
                string assetPath = destination + "/" + className.Trim() + ".cs";
                string fullPath = MonoScriptPathUtility.GetFullPath(assetPath);
                if (File.Exists(fullPath) || File.Exists(fullPath + ".meta")) throw new ArgumentException("目标脚本或其 Meta 已存在，请更换类名或目录。");
                string typeName = string.IsNullOrWhiteSpace(ns) ? className.Trim() : ns.Trim() + "." + className.Trim();
                if (CompilationPipeline.GetAssemblies(AssembliesType.Editor).Any(assembly => Type.GetType(typeName + ", " + assembly.name, false) != null))
                    throw new ArgumentException("项目中已存在该完整类型名称，请更换类名或命名空间。");
                ValidateAssembly(assetPath);
                if (!MonoScriptPathUtility.TryEnsureFolder(destination, out string folderError)) throw new ArgumentException(folderError);
                // CreateNew protects existing source even if another editor writes after validation.
                using (var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(true))) writer.Write(source);
                created?.Invoke(typeName);
                AssetDatabase.ImportAsset(assetPath);
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(assetPath);
                if (script != null) { Selection.activeObject = script; EditorGUIUtility.PingObject(script); }
                Close();
            }
            catch (Exception exception) { error = exception.Message; }
        }

        private void ValidateAssembly(string assetPath)
        {
            string name = Path.GetFileNameWithoutExtension(CompilationPipeline.GetAssemblyNameFromScriptPath(assetPath));
            var assembly = CompilationPipeline.GetAssemblies(AssembliesType.Editor).FirstOrDefault(candidate => candidate.name == name);
            if (assembly == null) return; // A new default folder can have no compilation entry until its first script is imported.
            bool isEditor = (assembly.flags & AssemblyFlags.EditorAssembly) != 0;
            if (editorCommand != isEditor) throw new ArgumentException("目标程序集的 Editor/运行时归属与命令类型不符，请选择对应目录或调整 asmdef。");
            string[] required = editorCommand ? new[] { "PMRFramework", "PMRFrameworkEditor" } : new[] { "PMRFramework", ResolveHostType().Assembly.GetName().Name };
            foreach (string dependency in required.Distinct())
                if (assembly.name != dependency && !assembly.assemblyReferences.Any(reference => reference.name == dependency) &&
                    !assembly.compiledAssemblyReferences.Any(reference => Path.GetFileNameWithoutExtension(reference) == dependency))
                    throw new ArgumentException("目标程序集缺少引用：" + dependency + "。请选择正确目录或先配置 asmdef。");
        }
    }
}
