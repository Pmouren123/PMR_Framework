using System;

namespace PMR
{
    /// <summary>Client 调用 → Host 执行</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class PMR_ServerRpcAttribute : Attribute
    {
        public bool RequireOwnership { get; set; } = true;
    }

    /// <summary>Host 调用 → 所有 Client 执行</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class PMR_ClientRpcAttribute : Attribute { }

    /// <summary>Host 调用 → 指定 Client 执行</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class PMR_TargetRpcAttribute : Attribute { }

    public readonly struct PMR_RpcParams
    {
        public PMR_RpcParams(string senderToken, bool isHost)
        {
            SenderToken = senderToken ?? string.Empty;
            IsHost = isHost;
        }

        public string SenderToken { get; }
        public bool IsHost { get; }
    }
}
