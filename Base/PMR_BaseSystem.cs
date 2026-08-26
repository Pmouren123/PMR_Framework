using PMR;
using PMR_System;
using UnityEngine;

public class PMR_BaseSystem : MonoBehaviour, ISystem
{
    [SerializeField] private int priority;

    public int Priority => priority;

    public bool IsInitialized { get; private set; }

    public void RegisterSystem()
    {
        PMR_SystemMgr manager = PMR_SystemMgr.Instance;
        if (PMR_SceneEntry.IsSceneManaged(gameObject.scene))
            manager.RegisterSystem(this, PMR_RegistrationScope.Scene, gameObject.scene.name);
        else
            manager.RegisterSystem(this);
        PMR_FrameworkEventCenter.RegisterSystem.Invoke(this);
    }

    public void UnRegisterSystem()
    {
        PMR_SystemMgr.Instance.UnRegisterSystem(this);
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

    protected virtual void OnInitSystem() { }
    protected virtual void OnDisposeSystem() { }

    protected virtual void Awake()
    {
        RegisterSystem();
    }

    protected virtual void OnDestroy()
    {
        UnRegisterSystem();
    }
}
