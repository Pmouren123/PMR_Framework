using PMR;
using UnityEditor;
using UnityEngine;

public static class PMR_FrameworkMenu
{
    private const string MenuRoot = "GameObject/PMR_Framework/";

    [MenuItem(MenuRoot + "创建框架入口", false, -200)]
    private static void CreateFrameworkEntrance()
    {
        // 查找已存在的Framework实例
        PMR_Framework existing = Object.FindObjectOfType<PMR_Framework>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            Debug.Log("[PMR_Framework] 场景中已存在框架入口。");
            return;
        }

        GameObject go = new GameObject("PMR_Framework");
        var framework = go.AddComponent<PMR_Framework>();

        // 尝试自动挂 Setting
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

        Undo.RegisterCreatedObjectUndo(go, "Create PMR_Framework Entrance");
        Selection.activeGameObject = go;
    }
}
