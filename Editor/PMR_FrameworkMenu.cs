using System;
using System.Reflection;
using PMR;
using UnityEditor;
using UnityEngine;

public static class PMR_FrameworkMenu
{
    private const string MenuRoot = "GameObject/PMR_Framework/";
    private const string NetMenu = MenuRoot + "网络组件/";

    [MenuItem(MenuRoot + "创建主入口（兼容模式）", false, -202)]
    private static void CreateMainEntry()
    {
#if UNITY_2023_1_OR_NEWER
        PMR_MainEntry existing = UnityEngine.Object.FindAnyObjectByType<PMR_MainEntry>();
#else
        PMR_MainEntry existing = UnityEngine.Object.FindObjectOfType<PMR_MainEntry>();
#endif
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            return;
        }

        GameObject go = new GameObject("PMR_MainEntry");
        Undo.AddComponent<PMR_Framework>(go);
        Undo.AddComponent<PMR_MainEntry>(go);
        Undo.RegisterCreatedObjectUndo(go, "Create PMR Main Entry");
        Selection.activeGameObject = go;
    }

    [MenuItem(MenuRoot + "创建场景入口", false, -201)]
    private static void CreateSceneEntry()
    {
        GameObject go = new GameObject("PMR_SceneEntry");
        Undo.AddComponent<PMR_SceneEntry>(go);
        Undo.RegisterCreatedObjectUndo(go, "Create PMR Scene Entry");
        Selection.activeGameObject = go;
    }

    [MenuItem(MenuRoot + "创建框架入口", false, -200)]
    private static void CreateFrameworkEntrance()
    {
#if UNITY_2023_1_OR_NEWER
        PMR_Framework existing = UnityEngine.Object.FindAnyObjectByType<PMR_Framework>();
#else
        PMR_Framework existing = UnityEngine.Object.FindObjectOfType<PMR_Framework>();
#endif
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            Debug.Log("[PMR_Framework] 场景中已存在框架入口。");
            return;
        }

        GameObject go = new GameObject("PMR_Framework");
        go.AddComponent<PMR_Framework>();

        Undo.RegisterCreatedObjectUndo(go, "Create PMR_Framework Entrance");
        Selection.activeGameObject = go;
    }

    #region 网络组件

    [MenuItem(NetMenu + "添加 NetworkIdentity", false, 0)]
    private static void AddNetworkIdentity()
    {
        Type identityType = FindType("PMR_NetworkIdentity");
        if (identityType == null)
        {
            Debug.LogWarning("[PMR_Framework] LocalNet module is not installed.");
            return;
        }

        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent(identityType) == null)
                Undo.AddComponent(go, identityType);
        }
    }

    [MenuItem(NetMenu + "添加 NetworkIdentity", true)]
    private static bool ValidateNetMenu()
    {
        return Selection.activeGameObject != null;
    }

    #endregion

    private static Type FindType(string typeName)
    {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Type type = assemblies[i].GetType(typeName);
            if (type != null) return type;

            Type[] types;
            try
            {
                types = assemblies[i].GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types;
            }

            if (types == null) continue;
            for (int j = 0; j < types.Length; j++)
            {
                if (types[j] != null && types[j].Name == typeName)
                    return types[j];
            }
        }

        return null;
    }
}
