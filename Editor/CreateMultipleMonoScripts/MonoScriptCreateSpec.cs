using System;
using System.Collections.Generic;

namespace Tools.Editor
{
    public enum MonoScriptKind
    {
        Class = 0,
        Interface = 1,
        Enum = 2,
        Struct = 3
    }

    [Serializable]
    public sealed class MonoScriptCreateSpec
    {
        public string ClassName;
        public string Namespace;
        public MonoScriptKind Kind;
        /// <summary>
        /// Class 的 null 表示使用默认基类；其他类型的 null 表示不继承。
        /// 空字符串或 none/- 表示不继承；Enum 可填写 byte、int 等底层整数类型。
        /// </summary>
        public string BaseClass;

        public MonoScriptCreateSpec()
        {
        }

        public MonoScriptCreateSpec(string className, string ns = null, string baseClass = null)
            : this(className, ns, baseClass, MonoScriptKind.Class)
        {
        }

        public MonoScriptCreateSpec(string className, string ns, string baseClass, MonoScriptKind kind)
        {
            ClassName = className;
            Namespace = ns;
            BaseClass = baseClass;
            Kind = kind;
        }
    }

    public sealed class MonoScriptCreatePlan
    {
        public MonoScriptKind Kind;
        public string ClassName;
        public string Namespace;
        public string BaseClass;
        public string AssetPath;
        public string FullPath;
        public bool Exists;
    }

    public sealed class MonoScriptCreateOptions
    {
        /// <summary>
        /// 仅作用于 Class。null 表示 MonoBehaviour；空字符串表示不继承。
        /// </summary>
        public string DefaultBaseClass;
        public bool Overwrite;
        public bool CreateFolderIfMissing;
        public bool RefreshAssetDatabase = true;
        public bool PingAndSelect;
    }

    public sealed class MonoScriptCreateResult
    {
        public bool Succeeded;
        public string Message;
        public readonly List<string> CreatedPaths = new List<string>();
        public readonly List<string> SkippedPaths = new List<string>();
        public readonly List<string> Errors = new List<string>();

        public static MonoScriptCreateResult Fail(string message)
        {
            var result = new MonoScriptCreateResult
            {
                Succeeded = false,
                Message = message
            };
            result.Errors.Add(message);
            return result;
        }

        public override string ToString()
        {
            if (Succeeded)
            {
                return string.IsNullOrEmpty(Message)
                    ? $"创建成功 {CreatedPaths.Count} 个，跳过 {SkippedPaths.Count} 个。"
                    : Message;
            }

            return string.IsNullOrEmpty(Message)
                ? string.Join("\n", Errors)
                : Message;
        }
    }
}
