using UnityEditor;
using UnityEngine;

public static class PMR_UIFrameWorkPanelLocator
{
    public static bool JumpToPanel(string panelId, GameObject prefab)
    {
        GameObject sceneInstance = FindSceneInstance(panelId, prefab);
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

    public static GameObject FindSceneInstance(string panelId, GameObject prefab)
    {
        PMR_UIPanel[] panelMarkers = Resources.FindObjectsOfTypeAll<PMR_UIPanel>();
        for (int i = 0; i < panelMarkers.Length; i++)
        {
            PMR_UIPanel marker = panelMarkers[i];
            if (marker == null || EditorUtility.IsPersistent(marker.gameObject))
            {
                continue;
            }

            if (!marker.gameObject.scene.IsValid())
            {
                continue;
            }

            if (string.Equals(marker.PanelId, panelId, System.StringComparison.Ordinal))
            {
                return marker.gameObject;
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
