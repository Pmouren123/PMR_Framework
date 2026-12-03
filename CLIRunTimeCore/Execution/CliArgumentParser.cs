using System;

namespace PMR
{
    /// <summary>Small shared guards used by compiler-generated CLI invokers.</summary>
    public static class CliArgumentParser
    {
        public static string Require(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("缺少命令参数。");
            return value;
        }

        public static T Unsupported<T>() => throw new ArgumentException(
            "CLI 不支持此参数类型，请实现 ICliArgumentCommand：" + typeof(T).Name);
    }
}
