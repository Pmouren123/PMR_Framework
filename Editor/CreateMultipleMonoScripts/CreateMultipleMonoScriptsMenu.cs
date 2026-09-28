using UnityEditor;

namespace Tools.Editor
{
    public static class CreateMultipleMonoScriptsMenu
    {
        public const string MenuPath = "Assets/Create/创建多个C#脚本";
        public const int MenuPriority = -10000;

        [MenuItem(MenuPath, false, MenuPriority)]
        private static void OpenFromProject()
        {
            CreateMultipleMonoScriptsWindow.Open(MonoScriptPathUtility.GetSelectedFolder());
        }
    }
}
