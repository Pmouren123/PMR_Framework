using System;
using System.Collections;
using System.Collections.Generic;
using PMR_System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR
{
    /// <summary>Owns PMR systems that belong to one scene without replacing the global framework entry.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-9000)]
    [AddComponentMenu("PMR_Framework/Scene Entry")]
    public sealed class PMR_SceneEntry : MonoBehaviour
    {
        [SerializeField] private bool initializeSystemsOnEnter = true;
        [SerializeField] private bool includeInactive = true;

        private readonly List<PMR_BaseSystem> ownedSystems = new List<PMR_BaseSystem>();
        private PMR_Framework framework;
        private PMR_SystemMgr systemManager;
        private bool entered;

        public event Action<PMR_SceneEntry> Entered;
        public event Action<PMR_SceneEntry> Exited;

        public Scene Scene => gameObject.scene;
        public bool IsEntered => entered;
        public IReadOnlyList<PMR_BaseSystem> Systems => ownedSystems;

        /// <summary>Checks whether a loaded scene opts into explicit PMR scene ownership.</summary>
        public static bool IsSceneManaged(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.name == "DontDestroyOnLoad") return false;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].GetComponentInChildren<PMR_SceneEntry>(true) != null)
                    return true;
            }

            return false;
        }

        private IEnumerator Start()
        {
#if UNITY_2023_1_OR_NEWER
            framework = FindAnyObjectByType<PMR_Framework>();
#else
            framework = FindObjectOfType<PMR_Framework>();
#endif
            if (framework == null)
            {
                Debug.LogWarning($"[PMR_SceneEntry] Scene '{gameObject.scene.name}' has no active PMR main entry. Nothing was created or registered.", this);
                yield break;
            }

            while (framework != null && !framework.IsInitialized)
                yield return null;

            if (framework != null) Enter();
        }

        public void Enter()
        {
            if (entered || !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;

            ownedSystems.Clear();
            CollectSceneSystems(gameObject.scene, ownedSystems);
            systemManager = framework != null ? framework.SystemMgr : null;
            if (systemManager == null)
            {
                Debug.LogWarning($"[PMR_SceneEntry] System manager is disabled; scene '{gameObject.scene.name}' was not registered.", this);
                return;
            }

            foreach (PMR_BaseSystem system in ownedSystems)
            {
                if (system == null) continue;
                systemManager.RegisterSystem(system, PMR_RegistrationScope.Scene, gameObject.scene.name);
                if (initializeSystemsOnEnter && !system.IsInitialized)
                    system.InitSystem(false);
            }

            entered = true;
            Entered?.Invoke(this);
        }

        public void Exit()
        {
            if (!entered && ownedSystems.Count == 0) return;

            Scene ownedScene = gameObject.scene;
            for (int index = ownedSystems.Count - 1; index >= 0; index--)
            {
                PMR_BaseSystem system = ownedSystems[index];
                if (system == null || system.gameObject.scene != ownedScene) continue;
                systemManager?.UnRegisterSystem(system);
            }

            ownedSystems.Clear();
            systemManager = null;
            entered = false;
            Exited?.Invoke(this);
        }

        private void OnDestroy()
        {
            Exit();
        }

        private void CollectSceneSystems(Scene scene, ICollection<PMR_BaseSystem> result)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                PMR_BaseSystem[] systems = root.GetComponentsInChildren<PMR_BaseSystem>(includeInactive);
                foreach (PMR_BaseSystem system in systems)
                    if (system != null && system.gameObject.scene == scene) result.Add(system);
            }
        }
    }
}
