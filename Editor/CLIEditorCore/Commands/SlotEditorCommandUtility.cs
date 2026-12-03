using System;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using PMR_Model;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal static class SlotEditorCommandUtility
    {
        internal static void Resolve(string arguments, out string modelId, out PMR_BaseModel model, out string slot)
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Slot 命令需要进入 Play Mode，并使用已初始化的 Model。");
            string input = (arguments ?? string.Empty).Trim();
            if (input.StartsWith("<", StringComparison.Ordinal) && input.EndsWith(">", StringComparison.Ordinal))
                input = input.Substring(1, input.Length - 2);
            var parts = Regex.Matches(input, "\"[^\"]*\"|'[^']*'|[^\\s,，]+")
                .Cast<Match>().Select(match => match.Value.Trim('"', '\'')).ToArray();
            if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("参数为 <Model,Slot>，例如 DigSlot PlayerModel,BackpackSlot。名称包含空格时加引号。");

            string modelName = parts[0];
            var matches = PMR_DebugInspector.CollectModels("all", null, null, false, true, PMR_DebugInspector.MaxLimit)
                .Where(item => Matches(modelName, item.id, item.typeName, item.fullName, item.alias)).ToArray();
            if (matches.Length != 1)
                throw new ArgumentException(matches.Length == 0 ? "未找到 Model：" + modelName :
                    "Model 名称不唯一，请使用面板中的完整 ID（类型全名@Global 或 类型全名@Scene/key）。");
            modelId = matches[0].id;
            model = PMR_DebugInspector.FindLiveModel(modelId);
            if (model == null || !model.IsInitialized) throw new InvalidOperationException("目标 Model 未初始化或已释放。");
            slot = parts[1];
        }

        internal static Type ResolveSlotType(string name)
        {
            Type[] matches = TypeCache.GetTypesDerivedFrom<BaseSlot>()
                .Where(type => !type.IsAbstract && !type.ContainsGenericParameters &&
                    type.GetConstructor(Type.EmptyTypes) != null && Matches(name, type.Name, type.FullName)).ToArray();
            if (matches.Length != 1)
                throw new ArgumentException(matches.Length == 0 ? "未找到具有 public 无参构造的 Slot 类型：" + name :
                    "Slot 类型名称不唯一，请使用类型全名。");
            return matches[0];
        }

        internal static SlotPosition ResolvePosition(PMR_BaseModel model, string selector)
        {
            SlotPosition[] matches = model.Positions.Where(position => Matches(selector,
                "#" + position.Id, position.Id.ToString(), position.SlotType.Name, position.SlotType.FullName)).ToArray();
            if (matches.Length != 1)
                throw new ArgumentException(matches.Length == 0 ? "该 Model 中未找到 Slot：" + selector :
                    "存在多个同类型 Slot，请使用 Model 面板中的 #PositionId。");
            return matches[0];
        }

        internal static bool IsCurrent(string id, PMR_BaseModel model, int lifetime) =>
            Application.isPlaying && model.IsInitialized && model.SlotLifecycleVersion == lifetime &&
            ReferenceEquals(PMR_DebugInspector.FindLiveModel(id), model);

        internal static SlotPosition Dig(PMR_BaseModel model, Type type) =>
            Invoke(nameof(PMR_BaseModel.DigSlot), model, type, Array.Empty<object>());

        internal static SlotPosition Restore(PMR_BaseModel model, SlotPosition position, object state) =>
            Invoke("RestoreSlot", model, position.SlotType, new[] { (object)position, state });

        private static SlotPosition Invoke(string method, PMR_BaseModel model, Type type, object[] arguments)
        {
            try
            {
                return (SlotPosition)typeof(PMR_BaseModel).GetMethod(method,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .MakeGenericMethod(type).Invoke(model, arguments);
            }
            catch (TargetInvocationException error) when (error.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }

        private static bool Matches(string value, params string[] candidates) =>
            candidates.Any(candidate => !string.IsNullOrWhiteSpace(candidate) &&
                string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase));
    }
}
