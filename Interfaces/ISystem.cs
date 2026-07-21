namespace PMR_System
{
    public interface ISystem
    {
        int Priority { get; }
        bool IsInitialized { get; }
        void RegisterSystem();
        void UnRegisterSystem();
        void InitSystem(bool dontDestroyOnLoad = true);
        void DisposeSystem();
    }
}
