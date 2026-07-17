namespace PMR
{
    /// <summary>面板层级, 控制渲染顺序和模态行为</summary>
    public enum PMR_PanelLayer
    {
        /// <summary>普通面板, 默认层级</summary>
        Normal = 0,
        /// <summary>弹窗面板, 自动显示遮罩</summary>
        Popup = 10,
        /// <summary>顶层面板, 遮罩之上</summary>
        TopMost = 20,
    }
}
