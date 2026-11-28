using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PMR;
using PMR_Command;
using PMR_System;
using UnityEngine;

[RequireComponent(typeof(PMR_SystemLifecycleBridge))]
public class PMR_BaseSystem : MonoBehaviour, ISystem, IPMR_SystemLifecycle
{
    private static readonly List<PMR_BaseSystem> initializingStack = new List<PMR_BaseSystem>();

    private readonly List<ICommand> commands = new List<ICommand>(4);
    private readonly Dictionary<Type, ICommand> commandsByExactType = new Dictionary<Type, ICommand>();
    private readonly Dictionary<Type, ICommand> commandQueryCache = new Dictionary<Type, ICommand>();

    private readonly CommandHistory<ICommand> commandHistory = new CommandHistory<ICommand>();
    private bool commandExecuting;
    public int CommandUndoCount => commandHistory.Count;
    public bool IsCommandBusy => commandExecuting || commandHistory.IsUndoing;

    [SerializeField] private int priority;

    public virtual int Priority => PMR_RuntimeRegistry.ResolveSystemPriority(this, priority);
    public bool IsInitialized { get; private set; }
    internal bool IsInitializing => isInitializing;
    private bool isInitializing;
    private bool isDisposing;
    private bool disposeRequested;
    private bool needsDisposal;
    private PMR_Framework runtimeOwner;
    private PMR_SystemRegistrationInfo runtimeRegistration;

    public IReadOnlyList<ICommand> Commands => commands;
    public int CommandCount => commands.Count;

    /// <summary>只查询当前 System 注册框架下的 System，不初始化或创建实例。</summary>
    /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
    /// <returns>同归属内匹配的实例；当前 System 尚未绑定框架、框架已销毁或目标不存在时返回 null。</returns>
    /// <remarks>
    /// 查询范围取自当前 System 注册时绑定的归属：Global System 只查 Global，
    /// Scene System 只查其绑定的场景 FrameworkKey，不回退到 Global 或其他场景。
    /// 不根据目标类型的注册特性自动选择归属，也不根据 Unity 当前活动场景选择归属。
    /// 跨归属依赖应显式通过 MainFrameWork 或指定的 ScenesFramework 实例查询。
    /// </remarks>
    protected T GetLocalSystem<T>() where T : class, ISystem
    {
        return runtimeOwner != null
            ? runtimeOwner.SystemMgr.GetSystem<T>(runtimeRegistration.Scope, runtimeRegistration.SceneName)
            : null;
    }

    /// <summary>只查询当前 System 注册框架下的 Model，不初始化或创建实例。</summary>
    /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
    /// <returns>同归属内匹配的实例；当前 System 尚未绑定框架、框架已销毁或该归属内不存在目标时返回 null。</returns>
    /// <remarks>
    /// <para>
    /// 查询范围由当前 System 注册时绑定的归属决定，而不是由 Model 类型的注册特性推断：
    /// Global System 只查 Global Model；Scene System 只查其绑定的场景 FrameworkKey 下的 Model。
    /// 即使同类型 Model 已注册到其他归属，这里也不会跨域回退。
    /// </para>
    /// <para>
    /// 场景 System 依赖全局 Model 时，请显式调用 MainFrameWork.GetModel；
    /// 查询指定场景的 Model 时，请调用该 ScenesFramework 实例的 GetModel。
    /// 必需依赖应显式检查 null，避免用默认业务值掩盖归属不匹配或注册缺失。
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var local = GetLocalModel&lt;PlayerModel&gt;(); // 与当前 System 同归属
    /// var global = MainFrameWork.GetModel&lt;PlayerModel&gt;(); // 明确查询 Global
    /// var scene = sceneFramework.GetModel&lt;PlayerModel&gt;(); // 明确查询指定场景
    /// </code>
    /// </example>
    protected T GetLocalModel<T>() where T : class
    {
        return runtimeOwner != null
            ? runtimeOwner.ModelMgr.GetModel<T>(runtimeRegistration.Scope, runtimeRegistration.SceneName)
            : null;
    }

    internal void BindRuntimeOwner(PMR_Framework owner, PMR_SystemRegistrationInfo registration)
    {
        runtimeOwner = owner;
        runtimeRegistration = registration;
    }

    public void RegisterSystem()
    {
        PMR_Framework.RegisterSystem(FrameworkType.Main, this);
    }

    public void UnRegisterSystem()
    {
        PMR_Framework framework = runtimeOwner != null ? runtimeOwner : PMR_Framework.Instance;
        PMR_SystemMgr manager = framework != null ? framework.SystemMgr : null;

        if (manager == null || !manager.IsRegistered(this))
        {
            framework?.CancelPendingSystemRegistration(this);
            UnRegisterAllCommands();
            return;
        }

        manager.UnRegisterSystem(this);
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
        if (command == null || isDisposing)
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
        var command = GetCommand<T>();
        if (command != null) ExecuteHosted(command, command.Execute);
    }

    public void ExecuteCommand<TCommand, TParameter>(TParameter parameter)
        where TCommand : class, ICommand<TParameter>
    {
        var command = GetCommand<TCommand>();
        if (command != null) ExecuteHosted(command, () => command.Execute(parameter));
    }

    public Task ExecuteCommandAsync<T>() where T : class, ICommand
    {
        var command = GetCommand<T>();
        return command == null ? Task.CompletedTask : ExecuteHostedAsync(command, command.Execute);
    }

    public Task ExecuteCommandAsync<TCommand, TParameter>(TParameter parameter)
        where TCommand : class, ICommand<TParameter>
    {
        var command = GetCommand<TCommand>();
        return command == null ? Task.CompletedTask : ExecuteHostedAsync(command, () => command.Execute(parameter));
    }

    private void ExecuteHosted(ICommand command, Action invoke)
    {
        if (IsCommandBusy) throw new CommandBusyException();
        commandExecuting = true;
        int version = commandHistory.Version;
        try
        {
            using var execution = CommandExecutor.Execute(command, invoke);
            if (version == commandHistory.Version) commandHistory.Record(execution, command);
        }
        finally { commandExecuting = false; }
    }

    private async Task ExecuteHostedAsync(ICommand command, Action invoke)
    {
        if (IsCommandBusy) throw new CommandBusyException();
        commandExecuting = true;
        int version = commandHistory.Version;
        try
        {
            using var execution = await CommandExecutor.ExecuteAsync(command, invoke);
            if (version == commandHistory.Version) commandHistory.Record(execution, command);
        }
        finally { commandExecuting = false; }
    }

    public CommandUndoResult UndoCommand()
    {
        if (IsCommandBusy) throw new CommandBusyException();
        return commandHistory.TryUndo();
    }

    // A typed call can only undo the latest operation; it never skips another Command.
    public CommandUndoResult UndoCommand<T>() where T : class, ICommand
    {
        if (IsCommandBusy) throw new CommandBusyException();
        if (commandHistory.Latest != null && !(commandHistory.Latest.Command is T))
            return CommandUndoResult.Rejected;
        return commandHistory.TryUndo();
    }

    internal void NotifyRegistered(PMR_SystemRegistrationInfo registration)
    {
        var bridge = GetComponent<PMR_SystemLifecycleBridge>();
        if (bridge == null) bridge = gameObject.AddComponent<PMR_SystemLifecycleBridge>();
        bridge.Track(this);
        CreateRegisteredCommands();
        PMR_FrameworkEventCenter.RegisterSystem.Invoke(this);
        OnRegisterSystem(registration);
    }

    void IPMR_SystemLifecycle.InitSystem(bool dontDestroyOnLoad)
    {
        if (IsInitialized || isDisposing) return;

        if (isInitializing)
        {
            Debug.LogWarning(
                "[PMR_BaseSystem] Circular System initialization: " +
                FormatInitializingCycle(this) +
                ". Returning the in-progress instance.",
                this);
            return;
        }

        try
        {
            isInitializing = true;
            initializingStack.Add(this);
            try
            {
                needsDisposal = true;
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
        catch (Exception error)
        {
            disposeRequested = false;
            var errors = new PMR_LifecycleErrors();
            errors.Capture(() => ((IPMR_SystemLifecycle)this).DisposeSystem(), GetType().FullName + " initialization rollback");
            errors.Rethrow(error, GetType().FullName + " initialization and rollback failed");
            throw;
        }
        if (disposeRequested)
        {
            disposeRequested = false;
            ((IPMR_SystemLifecycle)this).DisposeSystem();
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

    void IPMR_SystemLifecycle.DisposeSystem()
    {
        if (isInitializing)
        {
            disposeRequested = true;
            return;
        }
        if (isDisposing) return;
        isDisposing = true;
        bool shouldDispose = needsDisposal;
        needsDisposal = false;
        IsInitialized = false;
        try
        {
            var errors = new PMR_LifecycleErrors();
            if (shouldDispose) errors.Capture(OnDisposeSystem, GetType().FullName + ".OnDisposeSystem");
            errors.Capture(UnRegisterAllCommands, GetType().FullName + " Command cleanup");
            errors.ThrowIfAny(GetType().FullName + " System disposal failed");
        }
        finally { isDisposing = false; }
    }

    protected virtual void OnRegisterSystem(PMR_SystemRegistrationInfo registration) { }
    /// <summary>由框架执行同步初始化；异常会触发 OnDisposeSystem 清理本次部分初始化的资源。</summary>
    protected virtual void OnInitSystem() { }
    /// <summary>释放本 System 的资源，包括初始化中途失败时已申请的资源。</summary>
    /// <remarks>实现应允许字段尚未赋值。无论钩子是否抛异常，框架都会继续清理 Command；释放不自动重试。</remarks>
    protected virtual void OnDisposeSystem() { }
    protected virtual void OnUnregisterSystem(PMR_SystemRegistrationInfo registration) { }
    protected virtual void OnSceneRuntimeDestroying() { }

    internal void NotifyUnregistering(PMR_SystemRegistrationInfo registration)
    {
        OnUnregisterSystem(registration);
    }

    private void UnRegisterAllCommands()
    {
        commandHistory.Clear();
        var errors = new PMR_LifecycleErrors();
        var snapshot = new List<ICommand>(commands);
        for (int i = snapshot.Count - 1; i >= 0; i--)
        {
            ICommand command = snapshot[i];
            errors.Capture(() => UnRegisterCommand(command), GetType().FullName + " unregister Command " + command.GetType().FullName);
        }
        errors.ThrowIfAny(GetType().FullName + " Command cleanup failed");
    }

    internal void NotifySceneRuntimeDestroying()
    {
        OnSceneRuntimeDestroying();
    }

}
