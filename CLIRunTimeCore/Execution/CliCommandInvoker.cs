using System;
#if UNITY_EDITOR || !ENABLE_IL2CPP
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using PMR_Command;
#endif

namespace PMR
{
    internal sealed class CliCommandInvoker : ICliCommandInvoker
    {
#if UNITY_EDITOR || !ENABLE_IL2CPP
        private static object Parse(string value, Type type)
        {
            if (type == typeof(string)) return value;
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("缺少命令参数。");
            if (type.IsEnum) return Enum.Parse(type, value, true);
            if (!type.IsPrimitive && type != typeof(decimal)) throw new ArgumentException("CLI 不支持此参数类型，请实现 ICliArgumentCommand：" + type.Name);
            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }
#endif

        public void Execute(CliCommandInfo info, string arguments)
        {
            // A direct business exception is already the original exception. Only reflection
            // calls below add TargetInvocationException wrappers that need unwrapping.
            if (CliAotProcessor.TryExecute(info, arguments)) return;
#if UNITY_EDITOR || !ENABLE_IL2CPP
            try { ExecuteCore(info, arguments); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            }
#endif
        }

#if UNITY_EDITOR || !ENABLE_IL2CPP
        private static void ExecuteCore(CliCommandInfo info, string arguments)
        {
            Type type = info.CommandType;
            Type contract = type.GetInterfaces().FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ICommand<>));
            if (contract != null)
            {
                Type argument = contract.GetGenericArguments()[0];
                contract.GetMethod("Execute", new[] { argument }).Invoke(info.Command, new[] { Parse(arguments, argument) });
                return;
            }
            var fields = new List<FieldInfo>();
            for (Type current = type; current != null; current = current.BaseType)
                fields.AddRange(current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(field => field.IsDefined(typeof(CommandParameterAttribute), true)));
            if (fields.Count == 1 && !fields[0].IsInitOnly) fields[0].SetValue(info.Command, Parse(arguments, fields[0].FieldType));
            else if (fields.Count > 0 || arguments.Length > 0) throw new ArgumentException("参数不匹配。");
            info.Command.Execute();
        }
#endif

    }
}
