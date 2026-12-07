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
        private readonly object slotOwner = new object();
        private Dictionary<SlotPosition, BaseSlot> slots;
        private List<SlotPosition> positions;
        private IReadOnlyList<SlotPosition> positionView;
        private Dictionary<Type, Stack<BaseSlot>> reusableSlots;
        private bool isFillingSlots;
        private bool isInitializing;
        private bool isDisposing;
        private bool disposeRequested;
        private bool needsDisposal;

        public bool IsInitialized { get; private set; }
        internal bool IsInitializing => isInitializing;
        internal int SlotLifecycleVersion { get; private set; }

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
                    SlotLifecycleVersion++;
                    PMR_SlotInitialization.Initialize(this);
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
                var errors = new PMR_LifecycleErrors();
                if (shouldDispose)
                    errors.Capture(OnDisposeModel, GetType().FullName + ".OnDisposeModel");
                errors.Capture(FillAllSlots, GetType().FullName + " Slot cleanup");
                errors.ThrowIfAny(GetType().FullName + " disposal failed");
            }
            finally
            {
                dataStore.Clear();
                reusableSlots?.Clear();
                isDisposing = false;
            }
        }

        /// <summary>由框架同步初始化；失败时会调用 OnDisposeModel 释放本次已申请的资源。</summary>
        protected virtual void OnInitModel() { }
        /// <summary>释放 Model 资源，包括部分初始化失败时的资源。</summary>
        /// <remarks>实现应允许字段尚未赋值；无论钩子是否抛异常，框架都会清空 Data，释放不自动重试。</remarks>
        protected virtual void OnDisposeModel() { }

        /// <summary>Optional Slot occupancies. Ordinary Models need not use Slots.</summary>
        public IReadOnlyList<SlotPosition> Positions => positionView ?? Array.Empty<SlotPosition>();
        public int SlotCount => slots?.Count ?? 0;
        /// <summary>Changes only when the occupancy list changes, never when Slot data changes.</summary>
        public int SlotRevision { get; private set; }

        /// <summary>Dig a Slot without type registration. Only the handle escapes; successful fills allow reuse.</summary>
        public SlotPosition<TSlot> DigSlot<TSlot>() where TSlot : BaseSlot, new()
            => (SlotPosition<TSlot>)DigSlotCore(typeof(TSlot), () => new TSlot(),
                new SlotPosition<TSlot>(slotOwner, this), null, false);

        // Undo restores the original logical occupancy so Model fields keep their existing handle.
        // Ordinary digs always allocate a new Position and cannot revive a filled handle.
        internal SlotPosition RestoreSlot<TSlot>(SlotPosition position, object state) where TSlot : BaseSlot, new()
        {
            if (position == null || !position.BelongsTo(slotOwner) || position.IsValid || position.SlotType != typeof(TSlot))
                throw new ArgumentException("Only an invalid Position of the original Model and Slot type can be restored.", nameof(position));
            return DigSlotCore(typeof(TSlot), () => new TSlot(), position, state, true);
        }

        private SlotPosition DigSlotCore(Type type, Func<BaseSlot> create, SlotPosition position, object state, bool restore)
        {
            if ((!IsInitialized && !isInitializing) || isDisposing || isFillingSlots)
                throw new InvalidOperationException("Slots can be dug only during Model initialization or its active lifetime.");

            if (slots == null)
            {
                slots = new Dictionary<SlotPosition, BaseSlot>();
                positions = new List<SlotPosition>();
                positionView = positions.AsReadOnly();
                reusableSlots = new Dictionary<Type, Stack<BaseSlot>>();
            }

            BaseSlot slot = reusableSlots.TryGetValue(type, out Stack<BaseSlot> pool) && pool.Count > 0
                ? pool.Pop() : create();
            position.Restore();
            slots.Add(position, slot);
            positions.Add(position);
            SlotRevision++;
            try
            {
                slot.Dig(position);
                if (restore)
                {
                    if (!position.IsValid) throw new InvalidOperationException("Slot occupancy ended during OnDig.");
                    slot.RestoreUndoState(state);
                }
            }
            catch (Exception error)
            {
                var errors = new PMR_LifecycleErrors();
                errors.Capture(() => FillSlot(position), type.FullName + " failed dig cleanup");
                errors.Rethrow(error, type.FullName + " dig and cleanup failed");
                throw;
            }
            // A callback may have filled this occupancy during OnDig.
            if (!position.IsValid)
                throw new InvalidOperationException("Slot occupancy ended during OnDig.");
            return position;
        }

        public BaseSlot GetSlot(SlotPosition position) => GetSlot<BaseSlot>(position);

        public TSlot GetSlot<TSlot>(SlotPosition position) where TSlot : BaseSlot
        {
            if (position == null) throw new ArgumentNullException(nameof(position));
            if (!position.BelongsTo(slotOwner))
                throw new ArgumentException("SlotPosition belongs to a different Model.", nameof(position));
            if (!TryGetSlot(position, out BaseSlot slot))
                throw new InvalidOperationException("SlotPosition is no longer valid.");
            if (!(slot is TSlot typed))
                throw new InvalidCastException("SlotPosition does not reference " + typeof(TSlot).FullName + ".");
            return typed;
        }

        public bool TryGetSlot<TSlot>(SlotPosition position, out TSlot slot) where TSlot : BaseSlot
        {
            slot = null;
            if (position == null || !position.IsValid || !position.BelongsTo(slotOwner) || slots == null ||
                !slots.TryGetValue(position, out BaseSlot value) || !(value is TSlot typed)) return false;
            slot = typed;
            return true;
        }

        /// <summary>Fill this occupancy. Stale/repeated fills are harmless; foreign handles are rejected.</summary>
        public bool FillSlot(SlotPosition position)
        {
            if (position == null) return false;
            if (!position.BelongsTo(slotOwner))
                throw new ArgumentException("SlotPosition belongs to a different Model.", nameof(position));
            if (!TryGetSlot(position, out BaseSlot slot)) return false;
            position.Invalidate();
            slots.Remove(position);
            positions.Remove(position);
            SlotRevision++;
            // On failure the Position stays invalid and the instance is not reused or automatically retried.
            slot.Fill();
            RecycleSlot(slot);
            return true;
        }

        /// <summary>Invalidate the whole snapshot before callbacks; finish other releases before reporting errors.</summary>
        public void FillAllSlots()
        {
            if (isFillingSlots || SlotCount == 0) return;
            isFillingSlots = true;
            try
            {
                var snapshot = new List<KeyValuePair<SlotPosition, BaseSlot>>(slots);
                foreach (var pair in snapshot) pair.Key.Invalidate();
                slots.Clear();
                positions.Clear();
                SlotRevision++;
                var errors = new PMR_LifecycleErrors();
                foreach (var pair in snapshot)
                    errors.Capture(() => { pair.Value.Fill(); RecycleSlot(pair.Value); },
                        GetType().FullName + " fill " + pair.Key);
                errors.ThrowIfAny(GetType().FullName + " Slot cleanup failed");
            }
            finally { isFillingSlots = false; }
        }

        private void RecycleSlot(BaseSlot slot)
        {
            if (isDisposing || slot.IsDigging || slot.IsLoading || !slot.CanReuse || (!IsInitialized && !isInitializing)) return;
            Type type = slot.GetType();
            if (!reusableSlots.TryGetValue(type, out Stack<BaseSlot> pool))
            {
                pool = new Stack<BaseSlot>();
                reusableSlots.Add(type, pool);
            }
            pool.Push(slot);
        }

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
