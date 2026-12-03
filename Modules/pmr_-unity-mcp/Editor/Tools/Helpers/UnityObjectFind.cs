// Copyright (C) PMR. Licensed under MIT.

using UnityEngine;

namespace PMR.UnityMCP.Editor.Tools.Helpers
{
    /// <summary>
    /// Scene object lookup that compiles on Unity 2022.3 and Unity 6.
    /// Unity 2022.3 requires FindObjectsSortMode on FindObjectsByType;
    /// Unity 6.4+ removed that argument.
    /// </summary>
    internal static class UnityObjectFind
    {
        public static T Any<T>(bool includeInactive = false) where T : Object
        {
#if UNITY_6000_4_OR_NEWER
            return Object.FindAnyObjectByType<T>(
                includeInactive ? FindObjectsInactive.Include : FindObjectsInactive.Exclude);
#else
            return includeInactive
                ? Object.FindAnyObjectByType<T>(FindObjectsInactive.Include)
                : Object.FindAnyObjectByType<T>();
#endif
        }

        public static T[] ByType<T>(bool includeInactive = false) where T : Object
        {
#if UNITY_6000_4_OR_NEWER
            return includeInactive
                ? Object.FindObjectsByType<T>(FindObjectsInactive.Include)
                : Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);
#else
            return includeInactive
                ? Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                : Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#endif
        }
    }
}
