using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;

namespace Tools.Editor
{
    public static class MonoScriptCreator
    {
        public static List<MonoScriptCreatePlan> Plan(
            string folder,
            string defaultNamespace,
            IReadOnlyList<MonoScriptCreateSpec> specs,
            List<string> errors)
        {
            return Plan(folder, defaultNamespace, null, specs, errors);
        }

        public static List<MonoScriptCreatePlan> Plan(
            string folder,
            string defaultNamespace,
            string defaultBaseClass,
            IReadOnlyList<MonoScriptCreateSpec> specs,
            List<string> errors)
        {
            folder = MonoScriptPathUtility.NormalizeAssetPath(folder);
            if (errors == null)
                errors = new List<string>();
            else
                errors.Clear();

            var plans = new List<MonoScriptCreatePlan>();
            if (specs == null)
                return plans;

            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < specs.Count; i++)
            {
                MonoScriptCreateSpec spec = specs[i];
                if (spec == null)
                    continue;

                string rawName = spec.ClassName == null ? string.Empty : spec.ClassName.Trim();
                if (string.IsNullOrEmpty(rawName))
                    continue;

                MonoScriptNameUtility.SplitQualifiedName(rawName, out string nameNs, out string className);
                string ns = MonoScriptNameUtility.ResolveNamespace(spec.Namespace, nameNs, defaultNamespace);
                string baseClass = MonoScriptNameUtility.ResolveBaseClass(spec.BaseClass, defaultBaseClass, spec.Kind);
                baseClass = MonoScriptNameUtility.ExpandClassName(baseClass, className, spec.Kind);
                string rowLabel = $"第 {i + 1} 项";

                if (!MonoScriptNameUtility.TryValidateClassName(className, out string nameError))
                {
                    errors.Add($"{rowLabel}：{nameError}");
                    continue;
                }

                if (!MonoScriptNameUtility.TryValidateNamespace(ns, out string nsError))
                {
                    errors.Add($"{rowLabel}：{nsError}");
                    continue;
                }

                if (!MonoScriptNameUtility.TryValidateBaseClass(baseClass, spec.Kind, out string baseError))
                {
                    errors.Add($"{rowLabel}：{baseError}");
                    continue;
                }

                string simpleBaseName = MonoScriptNameUtility.GetOutermostSimpleName(baseClass);
                if (!string.IsNullOrEmpty(simpleBaseName)
                    && string.Equals(simpleBaseName, className, StringComparison.Ordinal))
                {
                    errors.Add($"{rowLabel}：不能继承自身 “{className}”。");
                    continue;
                }

                if (!usedNames.Add(className))
                {
                    errors.Add($"{rowLabel}：脚本名 “{className}” 重复。");
                    continue;
                }

                string assetPath = $"{folder}/{className}.cs";
                if (!usedPaths.Add(assetPath))
                {
                    errors.Add($"{rowLabel}：目标文件重复：{assetPath}");
                    continue;
                }

                string fullPath = MonoScriptPathUtility.GetFullPath(assetPath);
                plans.Add(new MonoScriptCreatePlan
                {
                    Kind = spec.Kind,
                    ClassName = className,
                    Namespace = ns,
                    BaseClass = baseClass,
                    AssetPath = assetPath,
                    FullPath = fullPath,
                    Exists = File.Exists(fullPath)
                });
            }

            return plans;
        }

        public static MonoScriptCreateResult Create(
            string folder,
            string defaultNamespace,
            IReadOnlyList<MonoScriptCreateSpec> specs,
            MonoScriptCreateOptions options = null)
        {
            options = options ?? new MonoScriptCreateOptions();
            folder = MonoScriptPathUtility.NormalizeAssetPath(folder);

            if (options.CreateFolderIfMissing)
            {
                if (!MonoScriptPathUtility.TryEnsureFolder(folder, out string folderError))
                    return MonoScriptCreateResult.Fail(folderError);
            }
            else if (!AssetDatabase.IsValidFolder(folder))
            {
                return MonoScriptCreateResult.Fail($"目标文件夹不存在：{folder}");
            }

            var errors = new List<string>();
            List<MonoScriptCreatePlan> plans = Plan(
                folder,
                defaultNamespace,
                options.DefaultBaseClass,
                specs,
                errors);
            if (plans.Count == 0)
            {
                var empty = new MonoScriptCreateResult
                {
                    Succeeded = false,
                    Message = errors.Count > 0 ? string.Join("\n", errors) : "没有可创建的脚本。"
                };
                empty.Errors.AddRange(errors);
                return empty;
            }

            var toCreate = new List<MonoScriptCreatePlan>();
            var result = new MonoScriptCreateResult();
            result.Errors.AddRange(errors);

            foreach (MonoScriptCreatePlan plan in plans)
            {
                if (plan.Exists && !options.Overwrite)
                    result.SkippedPaths.Add(plan.AssetPath);
                else
                    toCreate.Add(plan);
            }

            if (toCreate.Count == 0)
            {
                result.Succeeded = false;
                result.Message = "没有可创建的新脚本，目标文件均已存在。";
                return result;
            }

            try
            {
                AssetDatabase.StartAssetEditing();
                Encoding encoding = new UTF8Encoding(true);
                foreach (MonoScriptCreatePlan plan in toCreate)
                {
                    string directory = Path.GetDirectoryName(plan.FullPath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                        Directory.CreateDirectory(directory);

                    File.WriteAllText(
                        plan.FullPath,
                        MonoScriptTemplate.Build(plan.ClassName, plan.Namespace, plan.BaseClass, plan.Kind),
                        encoding);
                    result.CreatedPaths.Add(plan.AssetPath);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                if (options.RefreshAssetDatabase)
                    AssetDatabase.Refresh();
            }

            if (options.PingAndSelect)
                PingCreated(result.CreatedPaths);

            result.Succeeded = result.CreatedPaths.Count > 0;
            result.Message =
                $"创建成功 {result.CreatedPaths.Count} 个" +
                (result.SkippedPaths.Count > 0 ? $"，跳过 {result.SkippedPaths.Count} 个已存在文件" : string.Empty) +
                (result.Errors.Count > 0 ? $"，{result.Errors.Count} 项未通过校验" : string.Empty) +
                "。";
            return result;
        }

        private static void PingCreated(List<string> createdPaths)
        {
            if (createdPaths == null || createdPaths.Count == 0)
                return;

            var selected = new List<UnityEngine.Object>(createdPaths.Count);
            foreach (string path in createdPaths)
            {
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
                if (asset != null)
                    selected.Add(asset);
            }

            if (selected.Count == 0)
                return;

            Selection.objects = selected.ToArray();
            EditorGUIUtility.PingObject(selected[0]);
        }
    }
}
