namespace PMR_System
{
    public interface ISystem
    {
        int Priority { get; }
        bool IsInitialized { get; }
        void RegisterSystem();
        void UnRegisterSystem();
    }

    internal interface IPMR_SystemLifecycle
    {
        void InitSystem(bool dontDestroyOnLoad);
        void DisposeSystem();
    }
}
