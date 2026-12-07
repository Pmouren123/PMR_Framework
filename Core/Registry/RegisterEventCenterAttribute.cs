using System;

namespace PMR
{
    /// <summary>Automatically creates one event center per matching framework owner.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class RegisterEventCenterAttribute : Attribute
    {
        public RegisterEventCenterAttribute(FrameworkType frameworkType = FrameworkType.Main, string sceneKey = null)
        {
            FrameworkType = frameworkType;
            SceneKey = sceneKey?.Trim() ?? string.Empty;
        }

        public FrameworkType FrameworkType { get; }
        public string SceneKey { get; }
    }
}
