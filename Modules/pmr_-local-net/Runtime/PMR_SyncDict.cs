using System;
using System.Collections;
using System.Collections.Generic;
using PMR;

/// <summary>网络同步字典, 配合 [PMR_SyncVar] 使用, 增删改自动推送到所有客户端</summary>
[Serializable]
public class SyncDict<TK, TV> : IDictionary<TK, TV>, ISyncCollection
{
    private readonly Dictionary<TK, TV> dict = new Dictionary<TK, TV>();

    #region IDictionary<TK, TV>

    public TV this[TK key]
    {
        get => dict[key];
        set
        {
            bool exists = dict.TryGetValue(key, out var oldVal);
            dict[key] = value;
            MarkDirty();
            if (exists)
                OnSet?.Invoke(key, oldVal, value);
            else
                OnAdd?.Invoke(key, value);
        }
    }

    public ICollection<TK> Keys => dict.Keys;
    public ICollection<TV> Values => dict.Values;
    public int Count => dict.Count;
    public bool IsReadOnly => false;

    public void Add(TK key, TV value)
    {
        dict.Add(key, value);
        MarkDirty();
        OnAdd?.Invoke(key, value);
    }

    public void Add(KeyValuePair<TK, TV> item) => Add(item.Key, item.Value);

    public bool Remove(TK key)
    {
        if (!dict.TryGetValue(key, out var val)) return false;
        dict.Remove(key);
        MarkDirty();
        OnRemove?.Invoke(key, val);
        return true;
    }

    public bool Remove(KeyValuePair<TK, TV> item)
    {
        if (((ICollection<KeyValuePair<TK, TV>>)dict).Remove(item))
        {
            MarkDirty();
            OnRemove?.Invoke(item.Key, item.Value);
            return true;
        }
        return false;
    }

    public void Clear()
    {
        dict.Clear();
        MarkDirty();
        OnClear?.Invoke();
    }

    public bool ContainsKey(TK key) => dict.ContainsKey(key);
    public bool Contains(KeyValuePair<TK, TV> item) => ((ICollection<KeyValuePair<TK, TV>>)dict).Contains(item);
    public bool TryGetValue(TK key, out TV value) => dict.TryGetValue(key, out value);
    public void CopyTo(KeyValuePair<TK, TV>[] array, int arrayIndex) => ((ICollection<KeyValuePair<TK, TV>>)dict).CopyTo(array, arrayIndex);
    public IEnumerator<KeyValuePair<TK, TV>> GetEnumerator() => dict.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => dict.GetEnumerator();

    #endregion

    #region ISyncCollection

    private bool _isDirty;

    bool ISyncCollection.IsDirty => _isDirty;

    void ISyncCollection.ClearDirty() => _isDirty = false;

    void ISyncCollection.Serialize(PMR_BinaryWriter writer)
    {
        writer.WriteUShort((ushort)dict.Count);
        foreach (var kv in dict)
        {
            // Key
            var kw = PMR_BinaryWriter.Get();
            PMR_NetSerializer.Write(kv.Key, kw);
            var kdata = kw.ToArray();
            PMR_BinaryWriter.Return(kw);
            writer.WriteUShort((ushort)kdata.Length);
            writer.WriteRaw(kdata);

            // Value
            var vw = PMR_BinaryWriter.Get();
            PMR_NetSerializer.Write(kv.Value, vw);
            var vdata = vw.ToArray();
            PMR_BinaryWriter.Return(vw);
            writer.WriteUShort((ushort)vdata.Length);
            writer.WriteRaw(vdata);
        }
    }

    void ISyncCollection.Deserialize(PMR_BinaryReader reader)
    {
        dict.Clear();
        int count = reader.ReadUShort();
        for (int i = 0; i < count; i++)
        {
            int klen = reader.ReadUShort();
            var kdata = reader.ReadRaw(klen);
            var kr = new PMR_BinaryReader(kdata);
            var key = (TK)PMR_NetSerializer.Read(typeof(TK), kr);

            int vlen = reader.ReadUShort();
            var vdata = reader.ReadRaw(vlen);
            var vr = new PMR_BinaryReader(vdata);
            var val = (TV)PMR_NetSerializer.Read(typeof(TV), vr);

            dict[key] = val;
        }
    }

    #endregion

    #region 事件

    /// <summary>新增 (键, 值)</summary>
    public event Action<TK, TV> OnAdd;

    /// <summary>移除 (键, 值)</summary>
    public event Action<TK, TV> OnRemove;

    /// <summary>替换 (键, 旧值, 新值)</summary>
    public event Action<TK, TV, TV> OnSet;

    /// <summary>清空</summary>
    public event Action OnClear;

    /// <summary>任意变化</summary>
    public event Action OnDirty;

    #endregion

    private void MarkDirty()
    {
        _isDirty = true;
        OnDirty?.Invoke();
    }
}
