using System;

namespace PMR_CLI
{
    /// <summary>
    /// 标记方法为 CLI 测试用例, 可在 CLI 窗口通过 test run 执行
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class PMR_CLITestAttribute : Attribute
    {
        /// <summary>显示名称(可选, 默认用方法名)</summary>
        public string Name;

        /// <summary>分组名(可选, 用于 test list --group)</summary>
        public string Group;
    }
}
