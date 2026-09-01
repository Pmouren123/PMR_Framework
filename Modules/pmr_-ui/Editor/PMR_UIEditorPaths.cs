using UnityEditor;

internal static class PMR_UIEditorPaths
{
    public const string ToolRoot = "Assets/pmr_-framework/Modules/PMR_UI";
    public const string ProjectDataRoot = "Assets/PMRProjectSettings/UI";
    public const string DatabasePath = ProjectDataRoot + "/PMR_Panel.asset";
    public const string ViewerSettingsPath = ProjectDataRoot + "/PMR_UIPanelViewerSettings.asset";
    public const string LegacyDatabasePath = ToolRoot + "/Resources/PMR_Panel.asset";
    public const string LegacyViewerSettingsPath = ToolRoot + "/Resources/PMR_UIPanelViewerSettings.asset";
    public const string PrefabFolder = "Assets/Prefabs/PanelPrefabs";
    public const string GameObjectMenuRoot = "GameObject/PMR_Framework/UIPanel工具";
    public const string WindowMenuRoot = "PMR_Framework/UI";

    public static PMR_Panel FindPanelDatabase()
    {
        PMR_Panel database = AssetDatabase.LoadAssetAtPath<PMR_Panel>(DatabasePath);
        if (database != null)
            return database;

        database = AssetDatabase.LoadAssetAtPath<PMR_Panel>(LegacyDatabasePath);
        if (database != null)
            return database;

        string[] guids = AssetDatabase.FindAssets("t:PMR_Panel");
        return guids.Length == 0
            ? null
            : AssetDatabase.LoadAssetAtPath<PMR_Panel>(AssetDatabase.GUIDToAssetPath(guids[0]));
    }
}
