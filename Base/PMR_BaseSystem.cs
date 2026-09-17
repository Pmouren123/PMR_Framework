using System;
using PMR;
using PMR_System;
using UnityEngine;

public class PMR_BaseSystem : MonoBehaviour, ISystem
{
    [SerializeField] private int priority;

    public virtual int Priority => PMR_RuntimeRegistry.ResolveSystemPriority(this, priority);
    public bool IsInitialized { get; private set; }

    public void RegisterSystem()
    {
        PMR_Framework.RegisterSystem(FrameworkType.Main, this);
    }

    public void UnRegisterSystem()
    {
        PMR_Framework framework = PMR_Framework.Instance;
        PMR_SystemMgr manager = framework != null ? framework.SystemMgr : null;

        if (manager == null || !manager.IsRegistered(this))
        {
            framework?.CancelPendingSystemRegistration(this);
            return;
        }

        PMR_SystemRegistrationInfo registration = manager.GetRegistration(this);
        OnUnregisterSystem(registration);

        manager.UnRegisterSystem(this);
        PMR_FrameworkEventCenter.UnregisterSystem.Invoke(this);
    }

    internal void NotifyRegistered(PMR_SystemRegistrationInfo registration)
    {
        PMR_FrameworkEventCenter.RegisterSystem.Invoke(this);
        OnRegisterSystem(registration);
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
        RegisterSystemAttribute attribute = Attribute.GetCustomAttribute(
            GetType(), typeof(RegisterSystemAttribute), true) as RegisterSystemAttribute;
        if (attribute != null)
            PMR_Framework.RegisterSystem(attribute.FrameworkType, attribute.SceneKey, this);
    }

    protected virtual void OnDestroy()
    {
        UnRegisterSystem();
    }
}
