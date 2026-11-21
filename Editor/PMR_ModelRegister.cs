using System;
using System.Collections.Generic;
using System.Linq;
using PMR.Editor;
using PMR_Model;
using UnityEditor;
using UnityEngine;

public class PMR_ModelRegister : EditorWindow
{
    private readonly Dictionary<Type, MonoScript> scriptCache = new Dictionary<Type, MonoScript>();

    private readonly Dictionary<string, bool> expandedModels = new Dictionary<string, bool>();
    private Vector2 scrollPosition;
    private string searchFilter = string.Empty;
    private int scopeFilter;

    [MenuItem("PMR_Framework/Debug/Model Panel")]
    public static void Open()
    {
        var window = GetWindow<PMR_ModelRegister>("Model Panel");
        window.Show();
    }

    private void OnEnable()
    {
        minSize = new Vector2(560f, 360f);
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private void OnDisable()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        EditorApplication.delayCall += () =>
        {
            if (this == null) return;
            Repaint();
        };
    }

    private void OnGUI()
    {
        PMR_DebugPanelUtility.DrawHeader("Models", "Inspect ownership · expand a model to view its live data");
        DrawToolbar();

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));
        EditorGUILayout.BeginVertical(EditorStyles.inspectorDefaultMargins);

        string scope = ScopeFilterName();
        List<PMR_DebugModelItem> items = PMR_DebugInspector.CollectModels(
            scope, null, searchFilter, false, false, PMR_DebugInspector.MaxLimit);

        if (scopeFilter == PMR_DebugPanelUtility.ScopeTabEnabled)
        {
            items = items.Where(item => item.present && item.initialized).ToList();
            if (!Application.isPlaying)
                items.Clear();
        }

        bool drewAny = false;
        if (Application.isPlaying)
        {
            IEnumerable<PMR_DebugModelItem> runtimeItems = items.Where(item => item.present);
            drewAny |= DrawGroup("Global", runtimeItems.Where(item => item.scope == "global"));
            foreach (var group in runtimeItems
                         .Where(item => item.scope == "scene")
                         .GroupBy(item => PMR_DebugPanelUtility.NormalizeSceneName(item.sceneName))
                         .OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                drewAny |= DrawGroup("Scene / " + group.Key, group);
            }
        }
        else
        {
            EditorGUILayout.HelpBox(
                "Models are grouped by Global / Scene owner. Runtime instances are visible only in Play Mode.",
                MessageType.Info);
            drewAny |= DrawGroup("Global Definitions", items.Where(item => item.scope == "global"));
            drewAny |= DrawGroup("Scene Definitions", items.Where(item => item.scope == "scene"));
        }

        if (!drewAny)
        {
            if (scopeFilter == PMR_DebugPanelUtility.ScopeTabEnabled && !Application.isPlaying)
                EditorGUILayout.HelpBox("Enabled only shows initialized models in Play Mode.", MessageType.Info);
            else if (scopeFilter == PMR_DebugPanelUtility.ScopeTabEnabled)
                EditorGUILayout.HelpBox("No initialized models match the current filter.", MessageType.Info);
            else
                EditorGUILayout.HelpBox("No PMR_BaseModel types match the current filter.", MessageType.Info);
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (PMR_DebugPanelUtility.DrawSearchField(ref searchFilter))
            Repaint();

        GUILayout.FlexibleSpace();
        scopeFilter = GUILayout.Toolbar(
            scopeFilter, PMR_DebugPanelUtility.ScopeTabsWithEnabled, EditorStyles.toolbarButton, GUILayout.Width(280f));

        if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(60f)))
            Repaint();

        EditorGUILayout.EndHorizontal();
    }

    private bool DrawGroup(string title, IEnumerable<PMR_DebugModelItem> source)
    {
        List<PMR_DebugModelItem> models = source.OrderBy(item => item.fullName).ToList();
        if (models.Count == 0)
            return false;

        EditorGUILayout.Space(3f);
        PMR_DebugPanelUtility.DrawSection(title, models.Count + " models");

        for (int i = 0; i < models.Count; i++)
            DrawEntry(models[i]);

        return true;
    }

    private void DrawEntry(PMR_DebugModelItem item)
    {
        EditorGUILayout.BeginVertical(PMR_DebugPanelUtility.CardStyle);
        EditorGUILayout.BeginHorizontal();

        bool expanded = false;
        expandedModels.TryGetValue(item.id, out expanded);
        bool nextExpanded = EditorGUILayout.Foldout(expanded, item.typeName, true, EditorStyles.foldoutHeader);
        if (nextExpanded != expanded)
            expandedModels[item.id] = nextExpanded;

        EditorGUILayout.EndHorizontal();
        EditorGUILayout.Space(6f);
        EditorGUILayout.BeginHorizontal();
        PMR_DebugPanelUtility.DrawBadge(
            item.present ? (item.initialized ? "Initialized" : "Registered") : "Definition",
            item.present && item.initialized);
        PMR_DebugPanelUtility.DrawBadge($"Data: {item.dataCount}");
        GUILayout.FlexibleSpace();

        PMR_DebugPanelUtility.DrawScriptButton(FindModelType(item.fullName), scriptCache, "PMR Model Panel");

        EditorGUILayout.EndHorizontal();

        string runtimeScope = PMR_DebugPanelUtility.GetScopeLabel(item.scope == "scene", item.sceneName);
        GUILayout.Label(
            item.present
                ? $"Runtime: {runtimeScope} | Declared: {FormatDeclaredOwner(item.declaredOwner)}"
                : $"Declared: {FormatDeclaredOwner(item.declaredOwner)}",
            PMR_DebugPanelUtility.CaptionStyle);
        GUILayout.Label(item.fullName, PMR_DebugPanelUtility.CaptionStyle);

        if (nextExpanded)
            DrawDetails(item);

        EditorGUILayout.EndVertical();
    }

    private void DrawDetails(PMR_DebugModelItem summary)
    {
        if (!summary.present)
        {
            EditorGUILayout.LabelField("No live instance. Enter Play Mode and create the Model to inspect state.",
                EditorStyles.miniLabel);
            return;
        }

        List<PMR_DebugModelItem> detailed = PMR_DebugInspector.CollectModels(
            "all", summary.sceneName, null, true, true, PMR_DebugInspector.MaxLimit);
        PMR_DebugModelItem item = detailed.Find(candidate => candidate.id == summary.id);
        if (item == null)
        {
            EditorGUILayout.LabelField("Live state is unavailable.", EditorStyles.miniLabel);
            return;
        }

        EditorGUI.indentLevel++;
        DrawFieldGroup("Fields", item.fields);
        DrawFieldGroup("Data Store", item.data);
        EditorGUI.indentLevel--;
    }

    private static void DrawFieldGroup(string title, List<PMR_DebugFieldItem> fields)
    {
        EditorGUILayout.LabelField($"{title} ({(fields != null ? fields.Count : 0)})", EditorStyles.miniBoldLabel);
        if (fields == null || fields.Count == 0)
        {
            EditorGUILayout.LabelField("None", EditorStyles.miniLabel);
            return;
        }

        EditorGUI.indentLevel++;
        for (int i = 0; i < fields.Count; i++)
        {
            PMR_DebugFieldItem field = fields[i];
            GUILayout.Label($"{field.name} : {field.type} = {field.value}", EditorStyles.wordWrappedLabel);
        }

        EditorGUI.indentLevel--;
    }

    private string ScopeFilterName()
    {
        if (scopeFilter == PMR_DebugPanelUtility.ScopeTabGlobal)
            return "global";
        if (scopeFilter == PMR_DebugPanelUtility.ScopeTabScene)
            return "scene";
        return "all";
    }

    private static Type FindModelType(string fullName)
    {
        if (string.IsNullOrEmpty(fullName))
            return null;

        foreach (Type type in TypeCache.GetTypesDerivedFrom<PMR_BaseModel>())
        {
            if (type != null && type.FullName == fullName)
                return type;
        }

        return null;
    }

    private static string FormatDeclaredOwner(string declaredOwner)
    {
        if (string.IsNullOrEmpty(declaredOwner))
            return "Global";
        if (declaredOwner.StartsWith("scene:"))
        {
            string scene = declaredOwner.Substring("scene:".Length);
            return PMR_DebugPanelUtility.GetSceneScopeLabel(scene);
        }

        return "Global";
    }
}
