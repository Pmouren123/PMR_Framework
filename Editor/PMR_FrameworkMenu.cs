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
        PMR_MainEntry existing = Object.FindAnyObjectByType<PMR_MainEntry>();
#else
        PMR_MainEntry existing = Object.FindObjectOfType<PMR_MainEntry>();
#endif
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            return;
        }

        GameObject go = new GameObject("PMR_MainEntry");
        var framework = Undo.AddComponent<PMR_Framework>(go);
        Undo.AddComponent<PMR_MainEntry>(go);
        AssignDefaultSetting(framework);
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
        PMR_Framework existing = Object.FindAnyObjectByType<PMR_Framework>();
#else
        PMR_Framework existing = Object.FindObjectOfType<PMR_Framework>();
#endif
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            Debug.Log("[PMR_Framework] 场景中已存在框架入口。");
            return;
        }

        GameObject go = new GameObject("PMR_Framework");
        var framework = go.AddComponent<PMR_Framework>();

        AssignDefaultSetting(framework);

        Undo.RegisterCreatedObjectUndo(go, "Create PMR_Framework Entrance");
        Selection.activeGameObject = go;
    }

    private static void AssignDefaultSetting(PMR_Framework framework)
    {
        string[] guids = AssetDatabase.FindAssets("t:PMR_Setting");
        if (guids.Length > 0)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            var setting = AssetDatabase.LoadAssetAtPath<PMR_Setting>(path);
            if (setting != null)
            {
                var serializedFramework = new SerializedObject(framework);
                serializedFramework.FindProperty("setting").objectReferenceValue = setting;
                serializedFramework.ApplyModifiedPropertiesWithoutUndo();
            }
        }

    }

    #region 网络组件

    [MenuItem(NetMenu + "添加 NetworkIdentity", false, 0)]
    private static void AddNetworkIdentity()
    {
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent<PMR_NetworkIdentity>() == null)
                Undo.AddComponent<PMR_NetworkIdentity>(go);
        }
    }

    [MenuItem(NetMenu + "添加 NetworkIdentity", true)]
    private static bool ValidateNetMenu()
    {
        return Selection.activeGameObject != null;
    }

    #endregion
}
