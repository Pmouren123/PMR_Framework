using UnityEditor;
using UnityEngine;

public static class PMR_UIFrameWorkPanelLocator
{
    public static bool JumpToPanel(string panelName, GameObject prefab)
    {
        GameObject sceneInstance = FindSceneInstance(panelName, prefab);
        if (sceneInstance != null)
        {
            Selection.activeGameObject = sceneInstance;
            EditorGUIUtility.PingObject(sceneInstance);
            SceneView.FrameLastActiveSceneView();
            return true;
        }

        if (prefab != null)
        {
            EditorUtility.FocusProjectWindow();
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            return true;
        }

        return false;
    }

    public static GameObject FindSceneInstance(string panelName, GameObject prefab)
    {
        PMR.PMR_BasePanel[] panels = Resources.FindObjectsOfTypeAll<PMR.PMR_BasePanel>();
        for (int i = 0; i < panels.Length; i++)
        {
            PMR.PMR_BasePanel panel = panels[i];
            if (panel == null || EditorUtility.IsPersistent(panel.gameObject))
            {
                continue;
            }

            if (!panel.gameObject.scene.IsValid())
            {
                continue;
            }

            if (string.Equals(panel.PanelName, panelName, System.StringComparison.Ordinal))
            {
                return panel.gameObject;
            }
        }

        if (prefab == null)
        {
            return null;
        }

        GameObject[] sceneObjects = Resources.FindObjectsOfTypeAll<GameObject>();
        for (int i = 0; i < sceneObjects.Length; i++)
        {
            GameObject sceneObject = sceneObjects[i];
            if (sceneObject == null || EditorUtility.IsPersistent(sceneObject))
            {
                continue;
            }

            if (!sceneObject.scene.IsValid())
            {
                continue;
            }

            GameObject sourcePrefab = PrefabUtility.GetCorrespondingObjectFromSource(sceneObject);
            if (sourcePrefab == prefab)
            {
                return sceneObject;
            }
        }

        return null;
    }
}
