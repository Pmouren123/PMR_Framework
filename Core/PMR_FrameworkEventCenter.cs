using PMR_System;

namespace PMR
{
    public static class PMR_FrameworkEventCenter
    {
        public static readonly PMR_Event<ISystem> RegisterSystem = new PMR_Event<ISystem>();
        public static readonly PMR_Event<ISystem> UnregisterSystem = new PMR_Event<ISystem>();
    }
}
