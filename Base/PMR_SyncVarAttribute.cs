using System;

namespace PMR
{
    /// <summary>标记字段为网络同步变量, Host 端值变化时自动推送到所有 Client</summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
    public class PMR_SyncVarAttribute : Attribute
    {
        /// <summary>值变化时调用的方法名(无参或接收新旧值)</summary>
        public string Hook { get; }

        public PMR_SyncVarAttribute() { }

        /// <param name="hook">值变化时调用的方法名</param>
        public PMR_SyncVarAttribute(string hook)
        {
            Hook = hook;
        }
    }
}
