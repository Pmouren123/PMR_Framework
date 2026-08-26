using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public enum PMR_InspectorSectionLevel
    {
        Primary,
        Secondary,
        Tertiary
    }

    public struct PMR_InspectorTab
    {
        public PMR_InspectorTab(string text, bool enabled = true)
            : this(new GUIContent(text), enabled) { }

        public PMR_InspectorTab(GUIContent content, bool enabled = true)
        {
            Content = content ?? GUIContent.none;
            Enabled = enabled;
        }

        public GUIContent Content { get; }
        public bool Enabled { get; }
    }

    /// <summary>Reusable native IMGUI controls for PMR inspectors and editor windows.</summary>
    public static class PMR_InspectorGUI
    {
        private const float TabHeight = 23f;
        private const float SectionHeight = 22f;

        private static GUIStyle activeBreadcrumbStyle;
        private static GUIStyle sectionStyle;

        /// <summary>Draws an Inspector toolbar tab strip and returns the selected tab.</summary>
        public static int TabBar(int selectedIndex, params string[] labels)
        {
            if (labels == null) return -1;

            var tabs = new PMR_InspectorTab[labels.Length];
            for (int i = 0; i < labels.Length; i++)
                tabs[i] = new PMR_InspectorTab(labels[i]);

            return TabBar(selectedIndex, tabs);
        }

        /// <summary>Draws an Inspector toolbar tab strip with per-tab enabled state.</summary>
        public static int TabBar(int selectedIndex, IReadOnlyList<PMR_InspectorTab> tabs)
        {
            if (tabs == null || tabs.Count == 0) return -1;

            Rect rect = EditorGUILayout.GetControlRect(false, TabHeight);
            return TabBar(rect, selectedIndex, tabs);
        }

        /// <summary>Rect-based tab strip for PropertyDrawer and manual IMGUI layouts.</summary>
        public static int TabBar(Rect rect, int selectedIndex, IReadOnlyList<PMR_InspectorTab> tabs)
        {
            if (tabs == null || tabs.Count == 0) return -1;

            selectedIndex = ClampToEnabledTab(selectedIndex, tabs);
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);
            float tabWidth = rect.width / tabs.Count;
            for (int i = 0; i < tabs.Count; i++)
            {
                PMR_InspectorTab tab = tabs[i];
                var tabRect = new Rect(rect.x + tabWidth * i, rect.y, tabWidth, rect.height);
                using (new EditorGUI.DisabledScope(!tab.Enabled))
                {
                    bool selected = GUI.Toggle(
                        tabRect,
                        selectedIndex == i,
                        tab.Content,
                        EditorStyles.toolbarButton);

                    if (selected && tab.Enabled)
                        selectedIndex = i;
                }
            }

            return selectedIndex;
        }

        /// <summary>Draws and writes a tab selection stored in an integer or enum property.</summary>
        public static int TabBar(SerializedProperty selectedProperty, IReadOnlyList<PMR_InspectorTab> tabs)
        {
            if (selectedProperty == null) throw new ArgumentNullException(nameof(selectedProperty));

            bool isEnum = selectedProperty.propertyType == SerializedPropertyType.Enum;
            if (!isEnum && selectedProperty.propertyType != SerializedPropertyType.Integer)
                throw new ArgumentException("Tab selection must be an integer or enum property.", nameof(selectedProperty));

            int current = isEnum ? selectedProperty.enumValueIndex : selectedProperty.intValue;
            int selected = TabBar(current, tabs);

            if (selected >= 0)
            {
                if (isEnum) selectedProperty.enumValueIndex = selected;
                else selectedProperty.intValue = selected;
            }
            return selected;
        }

        /// <summary>Rect-based serialized selection overload for PropertyDrawer implementations.</summary>
        public static int TabBar(
            Rect rect,
            SerializedProperty selectedProperty,
            IReadOnlyList<PMR_InspectorTab> tabs)
        {
            if (selectedProperty == null) throw new ArgumentNullException(nameof(selectedProperty));

            bool isEnum = selectedProperty.propertyType == SerializedPropertyType.Enum;
            if (!isEnum && selectedProperty.propertyType != SerializedPropertyType.Integer)
                throw new ArgumentException("Tab selection must be an integer or enum property.", nameof(selectedProperty));

            int current = isEnum ? selectedProperty.enumValueIndex : selectedProperty.intValue;
            int selected = TabBar(rect, current, tabs);
            if (selected >= 0)
            {
                if (isEnum) selectedProperty.enumValueIndex = selected;
                else selectedProperty.intValue = selected;
            }

            return selected;
        }

        /// <summary>Draws a foldout section header with three visual hierarchy levels.</summary>
        public static bool SectionBar(
            bool expanded,
            string title,
            PMR_InspectorSectionLevel level = PMR_InspectorSectionLevel.Primary,
            string status = null)
        {
            return SectionBar(expanded, new GUIContent(title), level, status);
        }

        /// <summary>Draws a foldout section header with an optional right-aligned status.</summary>
        public static bool SectionBar(
            bool expanded,
            GUIContent title,
            PMR_InspectorSectionLevel level = PMR_InspectorSectionLevel.Primary,
            string status = null)
        {
            Rect rect = EditorGUILayout.GetControlRect(false, SectionHeight);
            return SectionBar(rect, expanded, title, level, status);
        }

        public static bool SectionBar(
            Rect rect,
            bool expanded,
            GUIContent title,
            PMR_InspectorSectionLevel level = PMR_InspectorSectionLevel.Primary,
            string status = null)
        {
            EnsureStyles();

            float indent = (int)level * 12f;
            Rect backgroundRect = new Rect(rect.x + indent, rect.y, Mathf.Max(0f, rect.width - indent), rect.height);
            EditorGUI.DrawRect(backgroundRect, GetSectionBackground(level));
            EditorGUI.DrawRect(new Rect(backgroundRect.x, backgroundRect.y, 3f, backgroundRect.height), GetSectionAccent(level));

            float statusWidth = string.IsNullOrEmpty(status)
                ? 0f
                : Mathf.Min(160f, EditorStyles.miniLabel.CalcSize(new GUIContent(status)).x + 8f);
            Rect foldoutRect = new Rect(
                backgroundRect.x + 7f,
                backgroundRect.y,
                Mathf.Max(0f, backgroundRect.width - statusWidth - 12f),
                backgroundRect.height);
            expanded = EditorGUI.Foldout(foldoutRect, expanded, title, true, sectionStyle);

            if (statusWidth > 0f)
            {
                Rect statusRect = new Rect(
                    backgroundRect.xMax - statusWidth - 5f,
                    backgroundRect.y,
                    statusWidth,
                    backgroundRect.height);
                EditorGUI.LabelField(statusRect, status, EditorStyles.centeredGreyMiniLabel);
            }

            return expanded;
        }

        /// <summary>Draws a clickable hierarchy breadcrumb and returns the clicked level.</summary>
        public static int BreadcrumbBar(int currentLevel, params string[] levels)
        {
            if (levels == null) return -1;

            var contents = new GUIContent[levels.Length];
            for (int i = 0; i < levels.Length; i++) contents[i] = new GUIContent(levels[i]);
            return BreadcrumbBar(currentLevel, contents);
        }

        public static int BreadcrumbBar(int currentLevel, IReadOnlyList<GUIContent> levels)
        {
            if (levels == null || levels.Count == 0) return -1;

            EnsureStyles();
            currentLevel = Mathf.Clamp(currentLevel, 0, levels.Count - 1);
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar, GUILayout.Height(TabHeight));

            for (int i = 0; i < levels.Count; i++)
            {
                if (i > 0)
                    GUILayout.Label(">", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(10f));

                GUIStyle style = i == currentLevel ? activeBreadcrumbStyle : EditorStyles.toolbarButton;
                if (GUILayout.Button(levels[i], style, GUILayout.Height(TabHeight)))
                    currentLevel = i;
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            return currentLevel;
        }

        private static int ClampToEnabledTab(int selectedIndex, IReadOnlyList<PMR_InspectorTab> tabs)
        {
            if (selectedIndex >= 0 && selectedIndex < tabs.Count && tabs[selectedIndex].Enabled)
                return selectedIndex;

            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].Enabled) return i;

            return Mathf.Clamp(selectedIndex, 0, tabs.Count - 1);
        }

        private static void EnsureStyles()
        {
            if (sectionStyle == null)
            {
                sectionStyle = new GUIStyle(EditorStyles.foldout)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    fixedHeight = SectionHeight
                };
            }

            if (activeBreadcrumbStyle == null)
            {
                activeBreadcrumbStyle = new GUIStyle(EditorStyles.toolbarButton)
                {
                    fontStyle = FontStyle.Bold
                };
            }
        }

        private static Color GetSectionBackground(PMR_InspectorSectionLevel level)
        {
            if (EditorGUIUtility.isProSkin)
            {
                return level switch
                {
                    PMR_InspectorSectionLevel.Primary => new Color(0.22f, 0.23f, 0.25f, 1f),
                    PMR_InspectorSectionLevel.Secondary => new Color(0.19f, 0.21f, 0.22f, 1f),
                    _ => new Color(0.17f, 0.18f, 0.19f, 1f)
                };
            }

            return level switch
            {
                PMR_InspectorSectionLevel.Primary => new Color(0.80f, 0.82f, 0.85f, 1f),
                PMR_InspectorSectionLevel.Secondary => new Color(0.86f, 0.87f, 0.89f, 1f),
                _ => new Color(0.91f, 0.91f, 0.92f, 1f)
            };
        }

        private static Color GetSectionAccent(PMR_InspectorSectionLevel level)
        {
            return level switch
            {
                PMR_InspectorSectionLevel.Primary => new Color(0.20f, 0.63f, 0.92f, 1f),
                PMR_InspectorSectionLevel.Secondary => new Color(0.30f, 0.72f, 0.48f, 1f),
                _ => new Color(0.92f, 0.61f, 0.24f, 1f)
            };
        }
    }
}
