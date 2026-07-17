using System;
using System.Collections;
using System.Collections.Generic;
using PMR;

/// <summary>网络同步列表, 配合 [PMR_SyncVar] 使用, 增删改自动推送到所有客户端</summary>
[Serializable]
public class SyncList<T> : IList<T>, ISyncCollection
{
    private readonly List<T> items = new List<T>();

    #region IList<T>

    public T this[int index]
    {
        get => items[index];
        set
        {
            var old = items[index];
            items[index] = value;
            MarkDirty();
            OnSet?.Invoke(index, old, value);
        }
    }

    public int Count => items.Count;
    public bool IsReadOnly => false;

    public void Add(T item)
    {
        items.Add(item);
        MarkDirty();
        OnInsert?.Invoke(items.Count - 1, item);
    }

    public void Insert(int index, T item)
    {
        items.Insert(index, item);
        MarkDirty();
        OnInsert?.Invoke(index, item);
    }

    public bool Remove(T item)
    {
        int idx = items.IndexOf(item);
        if (idx < 0) return false;
        RemoveAt(idx);
        return true;
    }

    public void RemoveAt(int index)
    {
        var item = items[index];
        items.RemoveAt(index);
        MarkDirty();
        OnRemove?.Invoke(index, item);
    }

    public void Clear()
    {
        items.Clear();
        MarkDirty();
        OnClear?.Invoke();
    }

    public bool Contains(T item) => items.Contains(item);
    public int IndexOf(T item) => items.IndexOf(item);
    public void CopyTo(T[] array, int arrayIndex) => items.CopyTo(array, arrayIndex);
    public IEnumerator<T> GetEnumerator() => items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

    #endregion

    #region ISyncCollection

    private bool _isDirty;

    bool ISyncCollection.IsDirty => _isDirty;

    void ISyncCollection.ClearDirty() => _isDirty = false;

    void ISyncCollection.Serialize(PMR_BinaryWriter writer)
    {
        writer.WriteUShort((ushort)items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var w = PMR_BinaryWriter.Get();
            PMR_NetSerializer.Write(items[i], w);
            var data = w.ToArray();
            PMR_BinaryWriter.Return(w);
            writer.WriteUShort((ushort)data.Length);
            writer.WriteRaw(data);
        }
    }

    void ISyncCollection.Deserialize(PMR_BinaryReader reader)
    {
        items.Clear();
        int count = reader.ReadUShort();
        for (int i = 0; i < count; i++)
        {
            int len = reader.ReadUShort();
            var data = reader.ReadRaw(len);
            var subReader = new PMR_BinaryReader(data);
            var item = (T)PMR_NetSerializer.Read(typeof(T), subReader);
            items.Add(item);
        }
    }

    #endregion

    #region 事件

    /// <summary>元素新增 (索引, 值)</summary>
    public event Action<int, T> OnInsert;

    /// <summary>元素移除 (索引, 值)</summary>
    public event Action<int, T> OnRemove;

    /// <summary>清空</summary>
    public event Action OnClear;

    /// <summary>元素替换 (索引, 旧值, 新值)</summary>
    public event Action<int, T, T> OnSet;

    /// <summary>任意变化</summary>
    public event Action OnDirty;

    #endregion

    private void MarkDirty()
    {
        _isDirty = true;
        OnDirty?.Invoke();
    }
}
