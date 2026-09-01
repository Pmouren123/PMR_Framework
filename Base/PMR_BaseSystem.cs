using PMR;
using PMR_System;
using UnityEngine;

public class PMR_BaseSystem : MonoBehaviour, ISystem
{
    [SerializeField] private int priority;

    public int Priority => PMR_RuntimeRegistry.ResolveSystemPriority(this, priority);
    public bool IsInitialized { get; private set; }

    public void RegisterSystem()
    {
        PMR_SystemRegistrationInfo registration = ResolveRegistration();
        PMR_SystemMgr manager = ResolveManager(registration);

        if (manager == null) return;

        manager.RegisterSystem(this, registration.Scope, registration.SceneName);
        PMR_ServiceContainer services = ResolveServices(registration);
        PMR_RuntimeRegistry.ApplySystemBinding(services, this);
        services?.Inject(this);

        PMR_FrameworkEventCenter.RegisterSystem.Invoke(this);
        OnRegisterSystem(registration);
    }

    public void UnRegisterSystem()
    {
        PMR_SystemRegistrationInfo registration = ResolveRegistration();
        PMR_SystemMgr manager = ResolveManager(registration);

        if (manager == null || !manager.IsRegistered(this)) return;

        registration = manager.GetRegistration(this);
        OnUnregisterSystem(registration);

        manager.UnRegisterSystem(this);
        PMR_FrameworkEventCenter.UnregisterSystem.Invoke(this);
    }

    public void InitSystem(bool dontDestroyOnLoad = true)
    {
        if (IsInitialized) return;

        if (dontDestroyOnLoad && transform.parent == null)
            DontDestroyOnLoad(gameObject);

        OnInitSystem();
        IsInitialized = true;
    }

    public void DisposeSystem()
    {
        if (!IsInitialized) return;

        OnDisposeSystem();
        IsInitialized = false;
    }

    protected virtual void OnRegisterSystem(PMR_SystemRegistrationInfo registration) { }
    protected virtual void OnInitSystem() { }
    protected virtual void OnDisposeSystem() { }
    protected virtual void OnUnregisterSystem(PMR_SystemRegistrationInfo registration) { }
    protected virtual void OnSceneRuntimeDestroying() { }

    internal void NotifySceneRuntimeDestroying()
    {
        OnSceneRuntimeDestroying();
    }

    protected virtual void Awake()
    {
        RegisterSystem();
    }

    protected virtual void OnDestroy()
    {
        UnRegisterSystem();
    }

    private PMR_SystemRegistrationInfo ResolveRegistration()
    {
        bool hasDefaults = PMR_RuntimeRegistry.TryGetSystemDefaults(
            this, out PMR_RegistrationScope registeredScope, out _);
        if (hasDefaults && registeredScope == PMR_RegistrationScope.Global)
        {
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        if (PMR_RuntimeContext.CurrentScope == PMR_RegistrationScope.Scene)
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, PMR_RuntimeContext.CurrentSceneName);

        if (hasDefaults && registeredScope == PMR_RegistrationScope.Scene && gameObject.scene.IsValid())
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, gameObject.scene.name);

        if (PMR_SceneRuntime.IsSceneManaged(gameObject.scene))
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, gameObject.scene.name);

        return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
    }

    private PMR_SystemMgr ResolveManager(PMR_SystemRegistrationInfo registration)
    {
        PMR_ServiceContainer services = ResolveServices(registration);
        if (services != null && services.TryResolve(out PMR_SystemMgr manager))
            return manager;

        return TryGetFramework(out PMR_Framework framework) ? framework.SystemMgr : null;
    }

    private PMR_ServiceContainer ResolveServices(PMR_SystemRegistrationInfo registration)
    {
        if (PMR_RuntimeContext.CurrentServices != null)
            return PMR_RuntimeContext.CurrentServices;

        if (registration.Scope == PMR_RegistrationScope.Scene)
        {
            PMR_SceneRuntime runtime = PMR_SceneRuntime.GetRuntime(gameObject.scene);
            if (runtime != null) return runtime.Services;
        }

        return TryGetFramework(out PMR_Framework framework) ? framework.Services : null;
    }

    private static bool TryGetFramework(out PMR_Framework framework)
    {
        return PMR_Framework.TryGetExistingInstance(out framework) && framework != null;
    }
}
