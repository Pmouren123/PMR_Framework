namespace PMR.Editor
{
    /// <summary>Compatibility entry for the merged module editor.</summary>
    public static class PMR_ModuleConfigModifierWindow
    {
        public static PMR_ModuleEditorWindow OpenWindow()
        {
            return PMR_ModuleEditorWindow.OpenWindow();
        }

        public static void OpenWorkspace(string workspacePath, string configPath = null)
        {
            PMR_ModuleEditorWindow.OpenWorkspace(workspacePath, configPath);
        }
    }
}
