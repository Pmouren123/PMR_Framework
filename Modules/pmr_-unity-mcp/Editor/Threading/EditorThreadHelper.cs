// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using PMR.UnityMCP.Editor.Services;

namespace PMR.UnityMCP.Editor.Threading
{
    internal class EditorThreadHelper : IEditorThreadHelper
    {
        private readonly ConcurrentQueue<WorkItem> _syncQueue = new ConcurrentQueue<WorkItem>();
        // Resource operations enter as request closures; resolve Unity objects only when dequeued on the editor thread.
        // Hold the exclusive slot through the full asynchronous resource operation, including any awaits.
        private readonly ConcurrentQueue<WorkItem> _asyncQueue = new ConcurrentQueue<WorkItem>();
        private readonly object _lifecycleGate = new object();
        private readonly HashSet<WorkItem> _pending = new HashSet<WorkItem>();
        private readonly int _mainThreadId;
        private readonly SynchronizationContext _unityContext;
        private int _pumping;
        private int _activeAsync;
        private int _pumpScheduled;
        private volatile bool _disposed;

        public bool IsMainThread => Thread.CurrentThread.ManagedThreadId == _mainThreadId;

        public EditorThreadHelper(IEditorStateService editorStateService)
        {
            _mainThreadId = Thread.CurrentThread.ManagedThreadId;
            _unityContext = SynchronizationContext.Current;
            EditorApplication.update += OnEditorUpdate;
        }

        public Task ExecuteOnEditorThreadAsync(Action action, CancellationToken cancellationToken = default)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            return Submit(() => { action(); return Task.FromResult(true); }, false, cancellationToken);
        }

        public Task<T> ExecuteOnEditorThreadAsync<T>(Func<T> func, CancellationToken cancellationToken = default)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));
            return Submit(() => Task.FromResult(func()), false, cancellationToken);
        }

        public Task<T> ExecuteAsyncOnEditorThreadAsync<T>(Func<Task<T>> asyncFunc, CancellationToken cancellationToken = default)
        {
            if (asyncFunc == null) throw new ArgumentNullException(nameof(asyncFunc));
            return Submit(asyncFunc, true, cancellationToken);
        }

        private Task<T> Submit<T>(Func<Task<T>> func, bool asynchronous, CancellationToken cancellationToken)
        {
            var item = new WorkItem<T>(func);
            bool runInline;
            lock (_lifecycleGate)
            {
                if (_disposed)
                {
                    item.Cancel();
                    return item.Completion;
                }
                _pending.Add(item);
                var registration = cancellationToken.Register(item.Cancel);
                item.Completion.ContinueWith(_ =>
                {
                    registration.Dispose();
                    lock (_lifecycleGate) _pending.Remove(item);
                }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                // Nested calls from an already-running editor operation must stay inline.
                runInline = IsMainThread;
                if (!runInline)
                    (asynchronous ? _asyncQueue : _syncQueue).Enqueue(item);
                else if (!item.TryStart())
                    return item.Completion;
            }
            if (runInline) _ = item.RunAsync();
            else ScheduleImmediatePump();
            return item.Completion;
        }

        private void OnEditorUpdate()
        {
            if (_disposed || Volatile.Read(ref _pumping) != 0) return;
            ProcessSyncQueue(4, 8);
            TrySchedulePump();
        }

        private void ScheduleImmediatePump()
        {
            if (_disposed) return;
            if (!IsMainThread)
            {
                _unityContext?.Post(_ => ScheduleImmediatePump(), null);
                return;
            }
            EditorApplication.QueuePlayerLoopUpdate();
            Pump();
        }

        private void TrySchedulePump()
        {
            if (_disposed) return;
            if (!IsMainThread)
            {
                _unityContext?.Post(_ => TrySchedulePump(), null);
                return;
            }
            if (Volatile.Read(ref _pumping) != 0) return;
            // Synchronous queries remain serviceable while an asynchronous edit awaits.
            if (_syncQueue.IsEmpty && (_asyncQueue.IsEmpty || Volatile.Read(ref _activeAsync) != 0)) return;
            if (Interlocked.Exchange(ref _pumpScheduled, 1) == 1) return;
            EditorApplication.delayCall += Pump;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private void Pump()
        {
            Interlocked.Exchange(ref _pumpScheduled, 0);
            if (_disposed || Interlocked.Exchange(ref _pumping, 1) == 1) return;
            try
            {
                ProcessSyncQueue(4, 8);
                TryStartNextAsync();
            }
            finally
            {
                Interlocked.Exchange(ref _pumping, 0);
                TrySchedulePump();
            }
        }

        private bool TryStart(WorkItem item)
        {
            lock (_lifecycleGate) return !_disposed && item.TryStart();
        }

        private void ProcessSyncQueue(int maxPerPump, int maxMilliseconds)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(1, maxMilliseconds));
            for (var count = 0; !_disposed && count < maxPerPump && DateTime.UtcNow < deadline &&
                 _syncQueue.TryDequeue(out var item); count++)
            {
                if (TryStart(item)) _ = item.RunAsync();
            }
        }

        private void TryStartNextAsync()
        {
            if (_disposed || Volatile.Read(ref _activeAsync) != 0) return;
            // Bound cancellation cleanup too, so abandoned requests cannot freeze a frame.
            for (var count = 0; count < 16 && _asyncQueue.TryDequeue(out var item); count++)
            {
                if (!TryStart(item)) continue;
                Interlocked.Increment(ref _activeAsync);
                item.RunAsync().ContinueWith(_ =>
                {
                    // Canceling a caller does not release this lane until its operation ends.
                    Interlocked.Decrement(ref _activeAsync);
                    TrySchedulePump();
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                return;
            }
        }

        public void Dispose()
        {
            lock (_lifecycleGate)
            {
                if (_disposed) return;
                _disposed = true;
                // Includes continuations still waiting in the old Unity domain.
                foreach (var item in _pending) item.Cancel();
                _pending.Clear();
                while (_syncQueue.TryDequeue(out _)) { }
                while (_asyncQueue.TryDequeue(out _)) { }
            }
            if (IsMainThread) Unsubscribe();
            else _unityContext?.Post(_ => Unsubscribe(), null);
        }

        private void Unsubscribe()
        {
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.delayCall -= Pump;
        }

        private abstract class WorkItem
        {
            // Starting and queued cancellation have one atomic winner.
            private int _state; // 0 = queued, 1 = running, 2 = completed, 3 = canceled
            public bool TryStart() => Interlocked.CompareExchange(ref _state, 1, 0) == 0;
            protected bool TryComplete() => Interlocked.CompareExchange(ref _state, 2, 1) == 1;
            public void Cancel()
            {
                while (true)
                {
                    var state = Volatile.Read(ref _state);
                    if (state >= 2) return;
                    if (Interlocked.CompareExchange(ref _state, 3, state) != state) continue;
                    SetCanceled();
                    return;
                }
            }
            protected abstract void SetCanceled();
            public abstract Task RunAsync();
        }

        private sealed class WorkItem<T> : WorkItem
        {
            private readonly Func<Task<T>> _func;
            private readonly TaskCompletionSource<T> _completion =
                new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            public WorkItem(Func<Task<T>> func) { _func = func; }
            public Task<T> Completion => _completion.Task;
            protected override void SetCanceled() => _completion.TrySetCanceled();
            public override async Task RunAsync()
            {
                try
                {
                    var result = await _func().ConfigureAwait(true);
                    if (TryComplete()) _completion.TrySetResult(result);
                }
                catch (OperationCanceledException) { Cancel(); }
                catch (Exception ex)
                {
                    if (TryComplete()) _completion.TrySetException(ex);
                }
            }
        }
    }
}
