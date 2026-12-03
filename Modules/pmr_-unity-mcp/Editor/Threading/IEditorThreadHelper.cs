// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace PMR.UnityMCP.Editor.Threading
{
    internal interface IEditorThreadHelper : IDisposable
    {
        bool IsMainThread { get; }
        Task ExecuteOnEditorThreadAsync(Action action, CancellationToken cancellationToken = default);
        Task<T> ExecuteOnEditorThreadAsync<T>(Func<T> func, CancellationToken cancellationToken = default);
        Task<T> ExecuteAsyncOnEditorThreadAsync<T>(Func<Task<T>> asyncFunc, CancellationToken cancellationToken = default);
    }
}
