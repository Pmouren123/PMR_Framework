using System;
using System.Collections.Generic;
using PMR;
using PMR_System;
using UnityEngine;

public class PMR_BaseSystem : MonoBehaviour, ISystem
{
    private static readonly List<PMR_BaseSystem> initializingStack = new List<PMR_BaseSystem>();

    [SerializeField] private int priority;

    public virtual int Priority => PMR_RuntimeRegistry.ResolveSystemPriority(this, priority);
    public bool IsInitialized { get; private set; }
    internal bool IsInitializing => isInitializing;
    private bool isInitializing;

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

        if (isInitializing)
        {
            Debug.LogWarning(
                "[PMR_BaseSystem] Circular System initialization: " +
                FormatInitializingCycle(this) +
                ". Returning the in-progress instance.",
                this);
            return;
        }

        isInitializing = true;
        initializingStack.Add(this);
        try
        {
            if (dontDestroyOnLoad && transform.parent == null)
                DontDestroyOnLoad(gameObject);

            OnInitSystem();
            IsInitialized = true;
        }
        finally
        {
            isInitializing = false;
            int last = initializingStack.Count - 1;
            if (last >= 0 && ReferenceEquals(initializingStack[last], this))
                initializingStack.RemoveAt(last);
            else
                initializingStack.Remove(this);
        }
    }

    internal static string FormatInitializingCycle(PMR_BaseSystem closing)
    {
        string cycle = string.Empty;
        for (int i = 0; i < initializingStack.Count; i++)
        {
            if (cycle.Length > 0)
                cycle += " -> ";
            PMR_BaseSystem system = initializingStack[i];
            cycle += system != null ? system.GetType().Name : "null";
        }

        cycle += " -> ";
        cycle += closing != null ? closing.GetType().Name : "null";
        return cycle;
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
