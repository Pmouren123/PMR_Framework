using System.Collections.Generic;

namespace Tools.Editor
{
    /// <summary>
    /// 供 AI / 自动化调用的批量创建 C# 脚本入口。
    /// 不要操作 <see cref="CreateMultipleMonoScriptsWindow"/>，直接调这里的静态方法。
    /// 默认创建继承 MonoBehaviour 的 class；CreateOfKind / Spec.Kind 可创建 interface、enum、struct。
    /// </summary>
    /// <example>
    /// CreateMultipleMonoScriptsAI.Create("Assets/Scripts/GameCore", "GameCore", "Player", "Enemy");
    /// CreateMultipleMonoScriptsAI.CreateWithBase("Assets/Scripts/GameCore", "GameCore", "PMR_BaseSystem", "LevelSystem");
    /// CreateMultipleMonoScriptsAI.CreatePlain("Assets/Scripts/Datas", "Datas", "LevelData");
    /// CreateMultipleMonoScriptsAI.CreateOfKind("Assets/Scripts/GameCore", "GameCore", MonoScriptKind.Interface, "IDamageable");
    /// CreateMultipleMonoScriptsAI.CreateFromLines("Assets/Scripts/GameCore", "GameCore", "interface IDamageable\nenum State : byte\nstruct DamageInfo");
    /// CreateMultipleMonoScriptsAI.CreateFromLines("Assets/Scripts/GameCore", "GameCore", "Player\nEnemy : PMR_BaseSystem\nData : none");
    /// </example>
    public static class CreateMultipleMonoScriptsAI
    {
        /// <summary>
        /// 在指定文件夹创建多个脚本，默认继承 MonoBehaviour。
        /// classNames 可以是 "Player"，也可以是 "GameCore.Combat.Player"。
        /// </summary>
        public static MonoScriptCreateResult Create(
            string folder,
            string defaultNamespace,
            params string[] classNames)
        {
            return Create(folder, defaultNamespace, classNames, false, false);
        }

        /// <summary>
        /// 在指定文件夹创建多个脚本，默认继承 MonoBehaviour。
        /// </summary>
        public static MonoScriptCreateResult Create(
            string folder,
            string defaultNamespace,
            IEnumerable<string> classNames,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            return CreateWithBase(
                folder,
                defaultNamespace,
                MonoScriptNameUtility.DefaultBaseClass,
                classNames,
                overwrite,
                createFolderIfMissing);
        }

        /// <summary>
        /// 在指定文件夹创建多个脚本，并指定默认基类。
        /// defaultBaseClass 传空字符串、"none" 或 "-" 表示不继承。
        /// </summary>
        public static MonoScriptCreateResult CreateWithBase(
            string folder,
            string defaultNamespace,
            string defaultBaseClass,
            params string[] classNames)
        {
            return CreateWithBase(folder, defaultNamespace, defaultBaseClass, classNames, false, false);
        }

        /// <summary>
        /// 在指定文件夹创建多个脚本，并指定默认基类。
        /// </summary>
        public static MonoScriptCreateResult CreateWithBase(
            string folder,
            string defaultNamespace,
            string defaultBaseClass,
            IEnumerable<string> classNames,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            MonoScriptCreateOptions options = BuildOptions(overwrite, createFolderIfMissing);
            options.DefaultBaseClass = defaultBaseClass;
            return MonoScriptCreator.Create(folder, defaultNamespace, ToSpecs(classNames), options);
        }

        /// <summary>
        /// 创建不继承任何基类的普通 C# 类。
        /// </summary>
        public static MonoScriptCreateResult CreatePlain(
            string folder,
            string defaultNamespace,
            params string[] classNames)
        {
            return CreatePlain(folder, defaultNamespace, classNames, false, false);
        }

        /// <summary>
        /// 创建不继承任何基类的普通 C# 类。
        /// </summary>
        public static MonoScriptCreateResult CreatePlain(
            string folder,
            string defaultNamespace,
            IEnumerable<string> classNames,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            return CreateWithBase(
                folder,
                defaultNamespace,
                string.Empty,
                classNames,
                overwrite,
                createFolderIfMissing);
        }

        /// <summary>
        /// 按指定类型批量创建；Class 使用默认基类，其他类型不继承。
        /// </summary>
        public static MonoScriptCreateResult CreateOfKind(
            string folder,
            string defaultNamespace,
            MonoScriptKind kind,
            params string[] classNames)
        {
            return CreateOfKind(folder, defaultNamespace, kind, classNames, false, false);
        }

        public static MonoScriptCreateResult CreateOfKind(
            string folder,
            string defaultNamespace,
            MonoScriptKind kind,
            IEnumerable<string> classNames,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            List<MonoScriptCreateSpec> specs = ToSpecs(classNames);
            foreach (MonoScriptCreateSpec spec in specs)
                spec.Kind = kind;
            return MonoScriptCreator.Create(folder, defaultNamespace, specs, BuildOptions(overwrite, createFolderIfMissing));
        }

        /// <summary>
        /// 按每条脚本各自的类型、名字、namespace 和基类创建。
        /// Spec.Namespace 为空时使用文件夹推断出的 namespace。
        /// Class 的 Spec.BaseClass 为 null 时继承 MonoBehaviour；其他类型默认不继承。
        /// Enum 的 Spec.BaseClass 可指定 byte 等底层整数类型。
        /// </summary>
        public static MonoScriptCreateResult Create(
            string folder,
            IEnumerable<MonoScriptCreateSpec> specs,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            string defaultNamespace = MonoScriptPathUtility.InferNamespace(folder);
            return MonoScriptCreator.Create(
                folder,
                defaultNamespace,
                AsList(specs),
                BuildOptions(overwrite, createFolderIfMissing));
        }

        /// <summary>
        /// 从多行 / 逗号分隔文本创建。每项可以是 ClassName、Namespace.ClassName，
        /// 或 ClassName : BaseClass。BaseClass 填 none / - 表示不继承。
        /// 支持前缀 class / interface / enum / struct，例如 enum State : byte。
        /// </summary>
        public static MonoScriptCreateResult CreateFromLines(
            string folder,
            string defaultNamespace,
            string lines,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            return CreateFromLines(
                folder,
                defaultNamespace,
                lines,
                MonoScriptNameUtility.DefaultBaseClass,
                overwrite,
                createFolderIfMissing);
        }

        /// <summary>
        /// 从多行文本创建，并指定未写 `: 基类` 的行使用的默认基类。
        /// </summary>
        public static MonoScriptCreateResult CreateFromLines(
            string folder,
            string defaultNamespace,
            string lines,
            string defaultBaseClass,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            MonoScriptCreateOptions options = BuildOptions(overwrite, createFolderIfMissing);
            options.DefaultBaseClass = defaultBaseClass;
            return MonoScriptCreator.Create(
                folder,
                defaultNamespace,
                MonoScriptNameUtility.ParseLines(lines),
                options);
        }

        /// <summary>
        /// 创建单个脚本，默认继承 MonoBehaviour。
        /// </summary>
        public static MonoScriptCreateResult CreateOne(
            string folder,
            string className,
            string ns = null,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            return CreateOne(folder, className, ns, MonoScriptNameUtility.DefaultBaseClass, overwrite, createFolderIfMissing);
        }

        /// <summary>
        /// 创建单个脚本，并指定基类。baseClass 传空字符串表示不继承。
        /// </summary>
        public static MonoScriptCreateResult CreateOne(
            string folder,
            string className,
            string ns,
            string baseClass,
            bool overwrite = false,
            bool createFolderIfMissing = false)
        {
            MonoScriptCreateOptions options = BuildOptions(overwrite, createFolderIfMissing);
            options.DefaultBaseClass = baseClass;
            return MonoScriptCreator.Create(
                folder,
                ns,
                new[] { new MonoScriptCreateSpec(className, ns, baseClass) },
                options);
        }

        /// <summary>
        /// 只预览将要生成的路径、namespace 和基类，不写文件。
        /// </summary>
        public static List<MonoScriptCreatePlan> Preview(
            string folder,
            string defaultNamespace,
            params string[] classNames)
        {
            return PreviewWithBase(folder, defaultNamespace, MonoScriptNameUtility.DefaultBaseClass, classNames);
        }

        public static List<MonoScriptCreatePlan> PreviewWithBase(
            string folder,
            string defaultNamespace,
            string defaultBaseClass,
            params string[] classNames)
        {
            var errors = new List<string>();
            return MonoScriptCreator.Plan(
                folder,
                defaultNamespace,
                defaultBaseClass,
                ToSpecs(classNames),
                errors);
        }

        /// <summary>
        /// 返回可读预览文本，方便 AI 直接打印。
        /// </summary>
        public static string PreviewText(
            string folder,
            string defaultNamespace,
            params string[] classNames)
        {
            return PreviewTextWithBase(folder, defaultNamespace, MonoScriptNameUtility.DefaultBaseClass, classNames);
        }

        public static string PreviewTextWithBase(
            string folder,
            string defaultNamespace,
            string defaultBaseClass,
            params string[] classNames)
        {
            var errors = new List<string>();
            List<MonoScriptCreatePlan> plans = MonoScriptCreator.Plan(
                folder,
                defaultNamespace,
                defaultBaseClass,
                ToSpecs(classNames),
                errors);

            var lines = new List<string>(plans.Count + errors.Count + 1);
            lines.Add($"目标文件夹：{MonoScriptPathUtility.NormalizeAssetPath(folder)}");
            foreach (MonoScriptCreatePlan plan in plans)
            {
                string ns = string.IsNullOrEmpty(plan.Namespace) ? "(全局命名空间)" : plan.Namespace;
                string baseClass = string.IsNullOrEmpty(plan.BaseClass) ? "不继承" : plan.BaseClass;
                string exists = plan.Exists ? " [已存在]" : string.Empty;
                lines.Add($"{plan.ClassName} : {baseClass}  |  {ns}  →  {plan.AssetPath}{exists}");
            }

            foreach (string error in errors)
                lines.Add("错误：" + error);

            if (plans.Count == 0 && errors.Count == 0)
                lines.Add("没有可创建的脚本。");

            return string.Join("\n", lines);
        }

        public static string GetSelectedFolder()
        {
            return MonoScriptPathUtility.GetSelectedFolder();
        }

        public static string InferNamespace(string folder)
        {
            return MonoScriptPathUtility.InferNamespace(folder);
        }

        public static bool IsValidClassName(string className)
        {
            return MonoScriptNameUtility.TryValidateClassName(className, out _);
        }

        public static bool IsValidNamespace(string ns)
        {
            return MonoScriptNameUtility.TryValidateNamespace(ns, out _);
        }

        public static bool IsValidBaseClass(string baseClass)
        {
            return MonoScriptNameUtility.TryValidateBaseClass(baseClass, out _);
        }

        public static string BuildContent(string className, string ns)
        {
            return BuildContent(className, ns, MonoScriptNameUtility.DefaultBaseClass);
        }

        public static string BuildContent(string className, string ns, string baseClass)
        {
            return BuildContent(className, ns, MonoScriptKind.Class, baseClass);
        }

        /// <summary>
        /// 构建指定类型的脚本内容。仅 Class 在 baseClass 为 null 时使用 MonoBehaviour。
        /// </summary>
        public static string BuildContent(string className, string ns, MonoScriptKind kind, string baseClass = null)
        {
            string resolved = MonoScriptNameUtility.ResolveBaseClass(baseClass, null, kind);
            return MonoScriptTemplate.Build(className, ns, resolved, kind);
        }

        private static MonoScriptCreateOptions BuildOptions(bool overwrite, bool createFolderIfMissing)
        {
            return new MonoScriptCreateOptions
            {
                Overwrite = overwrite,
                CreateFolderIfMissing = createFolderIfMissing,
                RefreshAssetDatabase = true,
                PingAndSelect = false
            };
        }

        private static List<MonoScriptCreateSpec> ToSpecs(IEnumerable<string> classNames)
        {
            var specs = new List<MonoScriptCreateSpec>();
            if (classNames == null)
                return specs;

            foreach (string name in classNames)
            {
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                MonoScriptNameUtility.SplitQualifiedName(name, out string ns, out string className);
                specs.Add(new MonoScriptCreateSpec(className, ns));
            }

            return specs;
        }

        private static List<MonoScriptCreateSpec> AsList(IEnumerable<MonoScriptCreateSpec> specs)
        {
            if (specs is List<MonoScriptCreateSpec> list)
                return list;

            var copy = new List<MonoScriptCreateSpec>();
            if (specs == null)
                return copy;

            copy.AddRange(specs);
            return copy;
        }
    }
}
