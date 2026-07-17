using System;

namespace PMR
{
    /// <summary>Client 调用 → Host 执行</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class PMR_ServerRpcAttribute : Attribute { }

    /// <summary>Host 调用 → 所有 Client 执行</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class PMR_ClientRpcAttribute : Attribute { }

    /// <summary>Host 调用 → 指定 Client 执行</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class PMR_TargetRpcAttribute : Attribute { }
}
