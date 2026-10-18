using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>Owns PMR systems and models that belong to the containing scene.</summary>
    [AddComponentMenu("PMR_Framework/ScenesFramework")]
    public sealed class ScenesFramework : PMR_SceneRuntime
    {
        public new static ScenesFramework Current
        {
            get
            {
                IReadOnlyList<ScenesFramework> frameworks = GetSceneFrameworks();
                return frameworks.Count > 0 ? frameworks[0] : null;
            }
        }

        public static IReadOnlyList<ScenesFramework> GetSceneFrameworks()
        {
            var frameworks = new List<ScenesFramework>();
            foreach (PMR_SceneRuntime runtime in GetSceneRuntimes())
            {
                if (runtime is ScenesFramework sceneFramework)
                    frameworks.Add(sceneFramework);
            }
            return frameworks.AsReadOnly();
        }
    }
}
