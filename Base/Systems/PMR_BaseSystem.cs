using System;
using System.Collections.Generic;
using PMR;
using PMR_Command;
using PMR_System;
using UnityEngine;

public class PMR_BaseSystem : MonoBehaviour, ISystem
{
    private static readonly List<PMR_BaseSystem> initializingStack = new List<PMR_BaseSystem>();

    private readonly List<ICommand> commands = new List<ICommand>(4);
    private readonly Dictionary<Type, ICommand> commandsByExactType = new Dictionary<Type, ICommand>();
    private readonly Dictionary<Type, ICommand> commandQueryCache = new Dictionary<Type, ICommand>();

    [SerializeField] private int priority;

    public virtual int Priority => PMR_RuntimeRegistry.ResolveSystemPriority(this, priority);
    public bool IsInitialized { get; private set; }
    internal bool IsInitializing => isInitializing;
    private bool isInitializing;

    public IReadOnlyList<ICommand> Commands => commands;
    public int CommandCount => commands.Count;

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
            UnRegisterAllCommands();
            return;
        }

        PMR_SystemRegistrationInfo registration = manager.GetRegistration(this);
        OnUnregisterSystem(registration);

        manager.UnRegisterSystem(this);
        PMR_FrameworkEventCenter.UnregisterSystem.Invoke(this);
    }

    internal void CreateRegisteredCommands()
    {
        PMR_RuntimeRegistry.CreateRegisteredCommands(this);
    }

    internal bool ContainsCommandType(Type commandType)
    {
        return commandType != null && commandsByExactType.ContainsKey(commandType);
    }

    public void RegisterCommand(ICommand command)
    {
        if (command == null)
            return;

        Type exactType = command.GetType();
        if (commandsByExactType.TryGetValue(exactType, out ICommand existing))
        {
            if (ReferenceEquals(existing, command))
                return;

            Debug.LogError(
                $"[PMR_BaseSystem] Command '{exactType.Name}' is already registered on {GetType().Name}.",
                this);
            return;
        }

        if (command is BaseCommand owned &&
            owned.Owner != null &&
            !ReferenceEquals(owned.Owner, this))
        {
            Debug.LogError(
                $"[PMR_BaseSystem] Command '{exactType.Name}' is already registered on {owned.Owner.GetType().Name}.",
                this);
            return;
        }

        bool alreadyOwned = command is BaseCommand current && ReferenceEquals(current.Owner, this);
        commands.Add(command);
        commandsByExactType.Add(exactType, command);
        commandQueryCache.Clear();

        if (!alreadyOwned && command is BaseCommand registered)
            registered.NotifyRegistered(this);
    }

    public T RegisterCommand<T>() where T : BaseCommand, new()
    {
        if (TryGetCommand(out T existing))
            return existing;

        T command = new T();
        RegisterCommand(command);
        return TryGetCommand(out existing) ? existing : null;
    }

    public void UnRegisterCommand(ICommand command)
    {
        if (command == null || !commands.Remove(command))
            return;

        Type exactType = command.GetType();
        if (commandsByExactType.TryGetValue(exactType, out ICommand mapped) &&
            ReferenceEquals(mapped, command))
            commandsByExactType.Remove(exactType);

        commandQueryCache.Clear();

        if (command is BaseCommand baseCommand && ReferenceEquals(baseCommand.Owner, this))
            baseCommand.NotifyUnRegistered();
    }

    public void UnRegisterCommand<T>() where T : class, ICommand
    {
        if (TryGetCommand(out T command))
            UnRegisterCommand(command);
    }

    public bool HasCommand<T>() where T : class, ICommand
    {
        return TryGetCommand(out T _);
    }

    public bool HasCommand(ICommand command)
    {
        if (command == null)
            return false;

        return commandsByExactType.TryGetValue(command.GetType(), out ICommand mapped) &&
               ReferenceEquals(mapped, command);
    }

    public T GetCommand<T>() where T : class, ICommand
    {
        if (TryGetCommand(out T command))
            return command;

        Debug.LogWarning(
            $"[PMR_BaseSystem] Command '{typeof(T).Name}' is not registered on {GetType().Name}.",
            this);
        return null;
    }

    public bool TryGetCommand<T>(out T command) where T : class, ICommand
    {
        Type queryType = typeof(T);
        if (commandQueryCache.TryGetValue(queryType, out ICommand cached))
        {
            if (cached is T typed &&
                commandsByExactType.TryGetValue(cached.GetType(), out ICommand mapped) &&
                ReferenceEquals(mapped, cached))
            {
                command = typed;
                return true;
            }

            commandQueryCache.Remove(queryType);
        }

        if (commandsByExactType.TryGetValue(queryType, out ICommand exact) && exact is T exactTyped)
        {
            commandQueryCache[queryType] = exact;
            command = exactTyped;
            return true;
        }

        for (int i = 0; i < commands.Count; i++)
        {
            if (commands[i] is T match)
            {
                commandQueryCache[queryType] = commands[i];
                command = match;
                return true;
            }
        }

        command = null;
        return false;
    }

    public void ExecuteCommand<T>() where T : class, ICommand
    {
        T command = GetCommand<T>();
        command?.Execute();
    }

    public void ExecuteCommand<TCommand, TParameter>(TParameter parameter)
        where TCommand : class, ICommand<TParameter>
    {
        TCommand command = GetCommand<TCommand>();
        command?.Execute(parameter);
    }

    public void UndoCommand<T>() where T : class, ICommand
    {
        T command = GetCommand<T>();
        command?.Undo();
    }

    internal void NotifyRegistered(PMR_SystemRegistrationInfo registration)
    {
        CreateRegisteredCommands();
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

            CreateRegisteredCommands();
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
        if (IsInitialized)
        {
            OnDisposeSystem();
            IsInitialized = false;
        }

        UnRegisterAllCommands();
    }

    protected virtual void OnRegisterSystem(PMR_SystemRegistrationInfo registration) { }
    protected virtual void OnInitSystem() { }
    protected virtual void OnDisposeSystem() { }
    protected virtual void OnUnregisterSystem(PMR_SystemRegistrationInfo registration) { }
    protected virtual void OnSceneRuntimeDestroying() { }

    private void UnRegisterAllCommands()
    {
        for (int i = commands.Count - 1; i >= 0; i--)
            UnRegisterCommand(commands[i]);
    }

    internal void NotifySceneRuntimeDestroying()
    {
        OnSceneRuntimeDestroying();
    }

    protected virtual void Awake()
    {
        if (PMR_RuntimeRegistry.IsCreatingSystem ||
            !PMR_RuntimeRegistry.TryGetSystemRegistration(GetType(), out var registration))
            return;

        if (registration.Scope == PMR_RegistrationScope.Global)
        {
            PMR_Framework.RegisterSystem(FrameworkType.Main, this);
            return;
        }

        string sceneKey = registration.SceneKey;
        if (string.IsNullOrEmpty(sceneKey))
            sceneKey = PMR_SceneRuntime.FindSceneFramework(gameObject.scene)?.FrameworkKey;
        if (!string.IsNullOrEmpty(sceneKey))
            PMR_Framework.RegisterSystem(FrameworkType.Scene, sceneKey, this);
    }

    protected virtual void OnDestroy()
    {
        UnRegisterSystem();
    }
}
