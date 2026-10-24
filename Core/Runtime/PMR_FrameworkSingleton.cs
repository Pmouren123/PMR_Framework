using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR
{
    internal static class PMR_FrameworkSingletonRuntime
    {
        private static readonly List<Action> Resetters = new List<Action>();

        internal static void Register(Action reset)
        {
            if (reset != null && !Resetters.Contains(reset))
                Resetters.Add(reset);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetAll()
        {
            for (int index = 0; index < Resetters.Count; index++)
                Resetters[index]();
        }
    }

    /// <summary>
    /// Singleton base dedicated to the global PMR framework.
    /// The framework is always persistent and only the first instance is kept.
    /// </summary>
    public abstract class PMR_FrameworkSingleton<T> : MonoBehaviour
        where T : PMR_FrameworkSingleton<T>
    {
        private static T instance;
        private static bool isShuttingDown;

        static PMR_FrameworkSingleton()
        {
            PMR_FrameworkSingletonRuntime.Register(ResetStatics);
        }

        private static void ResetStatics()
        {
            instance = null;
            isShuttingDown = false;
        }

        public static bool TryGetExistingInstance(out T value)
        {
            value = instance;
            return !isShuttingDown && value != null;
        }

        protected virtual void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning(
                    $"[{typeof(T).Name}] Duplicate instance ignored. Keeping '{Describe(instance.gameObject)}'; destroying '{Describe(gameObject)}'.",
                    this);
                Destroy(gameObject);
                return;
            }

            isShuttingDown = false;
            instance = (T)this;
            DontDestroyOnLoad(gameObject);
        }

        protected virtual void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
                isShuttingDown = true;
            }
        }

        protected virtual void OnApplicationQuit()
        {
            isShuttingDown = true;
        }

        private static string Describe(GameObject target)
        {
            Scene scene = target.scene;
            string scenePath = string.IsNullOrEmpty(scene.path) ? "<runtime/unsaved>" : scene.path;
            return $"Scene='{scene.name}', Path='{scenePath}', GameObject='{target.name}'";
        }
    }
}
