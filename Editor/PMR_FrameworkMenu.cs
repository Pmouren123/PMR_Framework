using PMR;
using UnityEditor;
using UnityEngine;

public static class PMR_FrameworkMenu
{
    private const string MenuRoot = "GameObject/PMR_Framework/";

    [MenuItem(MenuRoot + "MainFrameWork", false, -202)]
    private static void CreateMainFramework()
    {
#if UNITY_2023_1_OR_NEWER
        PMR_Framework existing = Object.FindAnyObjectByType<PMR_Framework>();
#else
        PMR_Framework existing = Object.FindObjectOfType<PMR_Framework>();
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

    private static void Select(GameObject target)
    {
        Selection.activeGameObject = target;
        EditorGUIUtility.PingObject(target);
    }
}
