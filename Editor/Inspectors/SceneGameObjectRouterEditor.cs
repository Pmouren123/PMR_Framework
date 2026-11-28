using System;
using System.Collections.Generic;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
[CustomEditor(typeof(SceneGameObjectRouter))]
public sealed class SceneGameObjectRouterEditor : UnityEditor.Editor
{
    private string dropWarning;

    [MenuItem("CONTEXT/ScenesFramework/PMR/Add GameObject Router")]
    private static void AddRouter(MenuCommand command)
    {
        var panel = command.context as ScenesFramework;
        if (panel != null && !panel.HasRouter)
            Undo.AddComponent<SceneGameObjectRouter>(panel.gameObject);
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var router = (SceneGameObjectRouter)target;
        SerializedProperty routes = serializedObject.FindProperty("routes");

        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

        EditorGUILayout.HelpBox("拖入同场景物体，自动生成 FrameworkKey/根物体/子层级 路由。Router 自动注册到自身所在场景的场景框架，无框架时不注册；每个场景框架只接受一个 Router。可编辑路由为自定义别名，支持未激活物体。路由区分大小写，重复路由不会返回物体。", MessageType.Info);
        if (router.Owner == null)
            EditorGUILayout.HelpBox("未注册：本场景缺少场景框架，或第一个场景框架已拥有其他 Router。不会跨场景注册。", MessageType.Warning);
        DrawDropArea(router, routes);

        if (!string.IsNullOrEmpty(dropWarning))
            EditorGUILayout.HelpBox(dropWarning, MessageType.Warning);

        for (int entryIndex = 0; entryIndex < routes.arraySize; entryIndex++)
        {
            SerializedProperty entry = routes.GetArrayElementAtIndex(entryIndex);
            SerializedProperty route = entry.FindPropertyRelative("route");
            SerializedProperty entryTarget = entry.FindPropertyRelative("target");
            bool remove;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.PropertyField(route, new GUIContent("Router"));
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var selected = EditorGUILayout.ObjectField("物体", entryTarget.objectReferenceValue, typeof(GameObject), !EditorUtility.IsPersistent(router)) as GameObject;
                    if (EditorGUI.EndChangeCheck())
                    {
                        if (selected == null || router.Contains(selected))
                            entryTarget.objectReferenceValue = selected;
                        else
                            dropWarning = "只能引用 Router 自身所在场景的物体。";
                    }

                    using (new EditorGUI.DisabledScope(!router.Contains(entryTarget.objectReferenceValue as GameObject)))
                    {
                        if (GUILayout.Button("自动路径", GUILayout.Width(68f)))
                            route.stringValue = router.GetAutomaticRoute(entryTarget.objectReferenceValue as GameObject);
                    }

                    remove = GUILayout.Button("移除", GUILayout.Width(44f));
                }
            }

            if (remove)
            {
                routes.DeleteArrayElementAtIndex(entryIndex);
                entryIndex--;
            }
        }

        if (GUILayout.Button("添加自定义 Router"))
            AddEntry(routes, string.Empty, null);

        DrawValidation(router, routes);
        serializedObject.ApplyModifiedProperties();
    }

    private void DrawDropArea(SceneGameObjectRouter router, SerializedProperty routes)
    {
        Rect area = GUILayoutUtility.GetRect(0f, 64f, GUILayout.ExpandWidth(true));
        GUI.Box(area, "识别区：拖入 GameObject / Component（支持多选）", EditorStyles.helpBox);
        Event current = Event.current;
        if (!area.Contains(current.mousePosition) || (current.type != EventType.DragUpdated && current.type != EventType.DragPerform))
            return;

        bool hasValidTarget = false;
        foreach (UnityEngine.Object dragged in DragAndDrop.objectReferences)
        {
            if (router.Contains(ToGameObject(dragged)))
                hasValidTarget = true;
        }

        DragAndDrop.visualMode = hasValidTarget ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
        if (current.type == EventType.DragPerform)
        {
            DragAndDrop.AcceptDrag();
            dropWarning = null;
            foreach (UnityEngine.Object dragged in DragAndDrop.objectReferences)
            {
                GameObject dropped = ToGameObject(dragged);
                if (!router.Contains(dropped))
                {
                    dropWarning = "已忽略不属于 Router 所在场景的物体。";
                    continue;
                }

                bool alreadyRegistered = false;
                bool routeConflict = false;
                string automaticRoute = router.GetAutomaticRoute(dropped);
                for (int entryIndex = 0; entryIndex < routes.arraySize; entryIndex++)
                {
                    SerializedProperty entry = routes.GetArrayElementAtIndex(entryIndex);
                    alreadyRegistered |= entry.FindPropertyRelative("target").objectReferenceValue == dropped;
                    routeConflict |= string.Equals(entry.FindPropertyRelative("route").stringValue, automaticRoute, StringComparison.Ordinal);
                }

                if (alreadyRegistered)
                    continue;
                if (routeConflict)
                {
                    dropWarning = "自动路径冲突：" + automaticRoute + "。请添加自定义 Router 区分同名物体。";
                    continue;
                }

                AddEntry(routes, automaticRoute, dropped);
            }
        }

        current.Use();
    }

    private static void AddEntry(SerializedProperty routes, string route, GameObject target)
    {
        int entryIndex = routes.arraySize;
        routes.InsertArrayElementAtIndex(entryIndex);
        SerializedProperty entry = routes.GetArrayElementAtIndex(entryIndex);
        entry.FindPropertyRelative("route").stringValue = route;
        entry.FindPropertyRelative("target").objectReferenceValue = target;
    }

    private static GameObject ToGameObject(UnityEngine.Object target)
    {
        if (target is GameObject gameObject)
            return gameObject;
        return target is Component component ? component.gameObject : null;
    }

    private static void DrawValidation(SceneGameObjectRouter router, SerializedProperty routes)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (int entryIndex = 0; entryIndex < routes.arraySize; entryIndex++)
        {
            SerializedProperty entry = routes.GetArrayElementAtIndex(entryIndex);
            string route = entry.FindPropertyRelative("route").stringValue;
            var entryTarget = entry.FindPropertyRelative("target").objectReferenceValue as GameObject;
            string problem = null;
            if (string.IsNullOrWhiteSpace(route))
                problem = "Router 不能为空。";
            else if (!keys.Add(route))
                problem = "Router 重复：" + route;
            else if (!router.Contains(entryTarget))
                problem = "物体丢失或不属于 Router 所在场景：" + route;

            if (problem != null)
                EditorGUILayout.HelpBox("第 " + (entryIndex + 1) + " 项：" + problem, MessageType.Warning);
        }
    }
}

}
