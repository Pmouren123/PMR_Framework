using System;

namespace PMR
{
    /// <summary>AOP切面标记: 标记方法/类用于日志追踪</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public class LogCallAttribute : Attribute { }

    /// <summary>AOP切面标记: 标记方法/类用于性能追踪</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public class ProfileCallAttribute : Attribute { }
}
