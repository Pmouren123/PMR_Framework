using System;
using System.Collections.Generic;
using System.Reflection;
using PMR;
using UnityEditor;
using UnityEngine;

public static class PMR_FrameworkMenu
{
    private const string MenuRoot = "GameObject/PMR_Framework/";
    private const string NetMenu = MenuRoot + "Network/";

    [MenuItem(MenuRoot + "MainFrameWork", false, -202)]
    private static void CreateMainFramework()
    {
#if UNITY_2023_1_OR_NEWER
        PMR_Framework existing = UnityEngine.Object.FindAnyObjectByType<PMR_Framework>();
#else
        PMR_Framework existing = UnityEngine.Object.FindObjectOfType<PMR_Framework>();
#endif
        if (existing != null)
        {
            Select(existing.gameObject);
            return;
        }

        GameObject go = new GameObject("MainFrameWork");
        Undo.AddComponent<MainFrameWork>(go);
        Undo.RegisterCreatedObjectUndo(go, "Create MainFrameWork");
        Selection.activeGameObject = go;
    }

    [MenuItem(MenuRoot + "ScenesFramework", false, -201)]
    private static void CreateScenesFramework()
    {
        GameObject go = new GameObject("ScenesFramework");
        Undo.AddComponent<ScenesFramework>(go);
        Undo.RegisterCreatedObjectUndo(go, "Create ScenesFramework");
        Selection.activeGameObject = go;
    }

    #region Network components

    [MenuItem(NetMenu + "Add NetworkIdentity", false, 0)]
    private static void AddNetworkIdentity()
    {
        Type identityType = FindType("PMR_NetworkIdentity");
        if (identityType == null)
        {
            Debug.LogWarning("[PMR_Framework] LocalNet module is not installed.");
            return;
        }

        foreach (GameObject go in Selection.gameObjects)
        {
            if (go.GetComponent(identityType) == null)
                Undo.AddComponent(go, identityType);
        }
    }

    [MenuItem(NetMenu + "Add NetworkIdentity", true)]
    private static bool ValidateNetMenu()
    {
        return Selection.activeGameObject != null;
    }

    #endregion

    private static void Select(GameObject target)
    {
        Selection.activeGameObject = target;
        EditorGUIUtility.PingObject(target);
    }

    private static Type FindType(string typeName)
    {
        IReadOnlyList<Assembly> assemblies = PMR_DebugPanelUtility.GetLoadedAssemblies();
        for (int i = 0; i < assemblies.Count; i++)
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
