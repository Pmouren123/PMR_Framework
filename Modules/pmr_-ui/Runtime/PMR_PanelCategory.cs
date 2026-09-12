using System;
using UnityEngine;

namespace PMR
{
    public enum PMR_PanelCategory
    {
        [InspectorName("全屏UI")]
        Fullscreen = 0,
        [InspectorName("弹窗UI")]
        Popup = 1,
        [InspectorName("悬浮窗")]
        Floating = 2,
    }

    public static class PMR_PanelCategoryUtil
    {
        public static string DisplayName(PMR_PanelCategory category)
        {
            switch (category)
            {
                case PMR_PanelCategory.Popup:
                    return "弹窗UI";
                case PMR_PanelCategory.Floating:
                    return "悬浮窗";
                default:
                    return "全屏UI";
            }
        }

        public static bool TryParse(string value, out PMR_PanelCategory category)
        {
            category = PMR_PanelCategory.Fullscreen;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            if (string.Equals(value, "全屏UI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Fullscreen", StringComparison.OrdinalIgnoreCase))
            {
                category = PMR_PanelCategory.Fullscreen;
                return true;
            }

            if (string.Equals(value, "弹窗UI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Popup", StringComparison.OrdinalIgnoreCase))
            {
                category = PMR_PanelCategory.Popup;
                return true;
            }

            if (string.Equals(value, "悬浮窗", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Floating", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Float", StringComparison.OrdinalIgnoreCase))
            {
                category = PMR_PanelCategory.Floating;
                return true;
            }

            return Enum.TryParse(value, true, out category) && Enum.IsDefined(typeof(PMR_PanelCategory), category);
        }
    }
}
