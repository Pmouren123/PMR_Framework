using PMR_System;

namespace PMR
{
    public static class PMR_FrameworkEventCenter
    {
        public static readonly PMR_Event<ISystem> RegisterSystem = new PMR_Event<ISystem>();
        public static readonly PMR_Event<ISystem> UnregisterSystem = new PMR_Event<ISystem>();
        public static readonly PMR_Event<PMR_SceneRuntime> SceneRuntimeRegistered = new PMR_Event<PMR_SceneRuntime>();
        public static readonly PMR_Event<PMR_SceneRuntime> SceneRuntimeDestroying = new PMR_Event<PMR_SceneRuntime>();
    }
}
