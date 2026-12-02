using UnityEngine;

namespace PMR.Editor
{
    /// <summary>Compatibility entry for module data editors backed by BaseDataWindow.</summary>
    public abstract class ModuleWindow<T> : BaseDataWindow<T> where T : ScriptableObject
    {

    }
}
