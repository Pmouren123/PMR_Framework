namespace PMR
{
    /// <summary>Compile-time environment, independent of editable build policy.</summary>
    public static class PMR_Environment
    {
        // In the Editor these symbols describe the active Player target, not the Editor host OS.
#if UNITY_ANDROID
        public const PMR_BuildPlatform Target = PMR_BuildPlatform.Android;
#elif UNITY_IOS
        public const PMR_BuildPlatform Target = PMR_BuildPlatform.IOS;
#elif UNITY_STANDALONE_WIN
        public const PMR_BuildPlatform Target = PMR_BuildPlatform.Windows;
#elif UNITY_STANDALONE_OSX
        public const PMR_BuildPlatform Target = PMR_BuildPlatform.MacOS;
#elif UNITY_WEBGL
        public const PMR_BuildPlatform Target = PMR_BuildPlatform.WebGL;
#else
        public const PMR_BuildPlatform Target = PMR_BuildPlatform.Unknown;
#endif

#if UNITY_EDITOR
        public const bool IsEditor = true;
#else
        public const bool IsEditor = false;
#endif

#if ENABLE_IL2CPP && !UNITY_EDITOR
        public const bool IsIl2Cpp = true;
#else
        public const bool IsIl2Cpp = false;
#endif

        // Unity 6.6 deprecates DEVELOPMENT_BUILD as a managed compilation selector.
        public static bool IsDevelopmentBuild => UnityEngine.Debug.isDebugBuild;
    }
}
