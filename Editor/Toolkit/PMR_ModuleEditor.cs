using System;
using System.Collections.Generic;
using PMR;
using UnityEditor;
using UnityEngine;

public abstract class PMR_ModuleEditor : EditorWindow
{
    private readonly List<IPMR_EditorTabComponent> tabComponents = new List<IPMR_EditorTabComponent>();
    private readonly PMR_ServiceContainer services = new PMR_ServiceContainer();
    private bool tabsConfigured;
    private int currentTab;
    private SerializedObject serializedTarget;

    protected UnityEngine.Object Target { get; private set; }
    protected SerializedObject SerializedTarget => serializedTarget;

    protected IReadOnlyList<IPMR_EditorTabComponent> TabComponents => tabComponents;
    protected PMR_ServiceContainer Services => services;

    protected virtual void ConfigureTabs(List<IPMR_EditorTabComponent> tabs) { }

    protected void SetTarget(UnityEngine.Object target)
    {
        Target = target;
        serializedTarget = target != null ? new SerializedObject(target) : null;
    }

    protected void SetTabComponents(params IPMR_EditorTabComponent[] components)
    {
        tabComponents.Clear();
        if (components == null) return;

        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] != null)
                tabComponents.Add(components[i]);
        }

        tabComponents.Sort(CompareTabs);
        tabsConfigured = true;
    }

    protected TTab CreateTab<TTab>() where TTab : class, IPMR_EditorTabComponent, new()
    {
        return new TTab();
    }

    protected virtual void ConfigureServices()
    {
        services.Clear();
        services.RegisterInstance(this);
        services.RegisterInstance(GetType(), this);
        services.RegisterInstance(Target);
        if (Target != null)
            services.RegisterInstance(Target.GetType(), Target);
        services.RegisterInstance(serializedTarget);
    }

    protected virtual void InjectTabs()
    {
        for (int i = 0; i < tabComponents.Count; i++)
            PMR_EditorReflectionInjector.Inject(services, tabComponents[i]);
    }

    protected void DrawModuleEditor()
    {
        if (Target == null)
        {
            EditorGUILayout.HelpBox("Target is missing.", MessageType.Info);
            return;
        }

        if (serializedTarget == null || serializedTarget.targetObject != Target)
            serializedTarget = new SerializedObject(Target);

        EnsureTabComponents();
        ConfigureServices();
        InjectTabs();

        serializedTarget.Update();
        DrawHeader();
        DrawTabs();
        serializedTarget.ApplyModifiedProperties();
    }

    protected virtual void DrawHeader()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        EditorGUILayout.LabelField(GetType().Name, EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        EditorGUI.BeginDisabledGroup(true);
        EditorGUILayout.ObjectField(Target, typeof(UnityEngine.Object), false, GUILayout.Width(180f));
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();
    }

    protected virtual void DrawTabs()
    {
        List<IPMR_EditorTabComponent> visibleTabs = GetVisibleTabs();
        if (visibleTabs.Count == 0)
        {
            DrawDefaultBody();
            return;
        }

        if (currentTab >= visibleTabs.Count) currentTab = 0;

        string[] labels = new string[visibleTabs.Count];
        for (int i = 0; i < visibleTabs.Count; i++)
            labels[i] = visibleTabs[i].DisplayName;

        currentTab = GUILayout.Toolbar(currentTab, labels);
        EditorGUILayout.Space(6);
        visibleTabs[currentTab].Draw(Target, serializedTarget);
    }

    protected virtual void DrawDefaultBody()
    {
        SerializedProperty iterator = serializedTarget.GetIterator();
        bool enterChildren = true;
        while (iterator.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (iterator.propertyPath == "m_Script") continue;
            EditorGUILayout.PropertyField(iterator, true);
        }
    }

    private List<IPMR_EditorTabComponent> GetVisibleTabs()
    {
        var result = new List<IPMR_EditorTabComponent>(tabComponents.Count);
        for (int i = 0; i < tabComponents.Count; i++)
        {
            IPMR_EditorTabComponent tab = tabComponents[i];
            if (tab != null && tab.IsVisible(Target))
                result.Add(tab);
        }

        result.Sort(CompareTabs);
        return result;
    }

    private static int CompareTabs(IPMR_EditorTabComponent left, IPMR_EditorTabComponent right)
    {
        int order = left.Order.CompareTo(right.Order);
        return order != 0 ? order : string.Compare(left.TabId, right.TabId, StringComparison.Ordinal);
    }

    private void EnsureTabComponents()
    {
        if (tabsConfigured) return;

        tabComponents.Clear();
        ConfigureTabs(tabComponents);

        tabComponents.RemoveAll(tab => tab == null);
        tabComponents.Sort(CompareTabs);
        tabsConfigured = true;
    }
}
