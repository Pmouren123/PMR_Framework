using UnityEngine;

namespace PMR.Editor
{
    /// <summary>Keep the original consumer-facing type while the framework owns BaseDataWindow.</summary>
    public abstract class ModuleDataWindow<T> : ModuleWindow<T> where T : ScriptableObject
    {
    }
}
