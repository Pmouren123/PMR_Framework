using UnityEngine;

namespace PMR
{
    /// <summary>Owns PMR systems and models that belong to the containing scene.</summary>
    [AddComponentMenu("PMR_Framework/ScenesFramework")]
    public sealed class ScenesFramework : PMR_SceneRuntime
    {
        public new static ScenesFramework Current => PMR_SceneRuntime.Current as ScenesFramework;
    }
}
