using System;
using PMR;
using System.Collections.Generic;
using UnityEngine;

namespace PMR_Model
{
    public abstract class PMR_BaseModel : IModel, IPMR_ModelLifecycle
    {
        private static readonly List<PMR_BaseModel> initializingStack = new List<PMR_BaseModel>();

        private readonly Dictionary<string, object> dataStore = new Dictionary<string, object>();
        private bool isInitializing;
        private bool isDisposing;
        private bool disposeRequested;
        private bool needsDisposal;

        public bool IsInitialized { get; private set; }
        internal bool IsInitializing => isInitializing;

        void IPMR_ModelLifecycle.InitModel()
        {
            if (IsInitialized || isDisposing) return;

            if (isInitializing)
            {
                Debug.LogWarning(
                    "[PMR_BaseModel] Circular Model initialization: " +
                    FormatInitializingCycle(this) +
                    ". Returning the in-progress instance.");
                return;
            }

            try
            {
                isInitializing = true;
                initializingStack.Add(this);
                try
                {
                    needsDisposal = true;
                    OnInitModel();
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
                errors.Capture(() => ((IPMR_ModelLifecycle)this).DisposeModel(), GetType().FullName + " initialization rollback");
                errors.Rethrow(error, GetType().FullName + " initialization and rollback failed");
                throw;
            }
            if (disposeRequested)
            {
                disposeRequested = false;
                ((IPMR_ModelLifecycle)this).DisposeModel();
            }
        }

        internal static string FormatInitializingCycle(PMR_BaseModel closing)
        {
            string cycle = string.Empty;
            for (int i = 0; i < initializingStack.Count; i++)
            {
                if (cycle.Length > 0)
                    cycle += " -> ";
                PMR_BaseModel model = initializingStack[i];
                cycle += model != null ? model.GetType().Name : "null";
            }

            cycle += " -> ";
            cycle += closing != null ? closing.GetType().Name : "null";
            return cycle;
        }

        void IPMR_ModelLifecycle.DisposeModel()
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
                if (shouldDispose) OnDisposeModel();
            }
            finally
            {
                dataStore.Clear();
                isDisposing = false;
            }
        }

        /// <summary>由框架同步初始化；失败时会调用 OnDisposeModel 释放本次已申请的资源。</summary>
        protected virtual void OnInitModel() { }
        /// <summary>释放 Model 资源，包括部分初始化失败时的资源。</summary>
        /// <remarks>实现应允许字段尚未赋值；无论钩子是否抛异常，框架都会清空 Data，释放不自动重试。</remarks>
        protected virtual void OnDisposeModel() { }

        public int DataCount => dataStore.Count;

        public Dictionary<string, object>.KeyCollection DataKeys => dataStore.Keys;

        public void Set<T>(string key, T value)
        {
            if (string.IsNullOrEmpty(key)) return;
            dataStore[key] = value;
        }

        public T Get<T>(string key, T defaultValue = default)
        {
            if (TryGet(key, out T value)) return value;
            return defaultValue;
        }

        public bool TryGet<T>(string key, out T value)
        {
            if (dataStore.TryGetValue(key, out object obj) && obj is T typed)
            {
                value = typed;
                return true;
            }

            value = default;
            return false;
        }

        public bool Remove(string key)
        {
            return dataStore.Remove(key);
        }

        public bool Has(string key)
        {
            return dataStore.ContainsKey(key);
        }

        public void ClearData()
        {
            dataStore.Clear();
        }
    }
}
