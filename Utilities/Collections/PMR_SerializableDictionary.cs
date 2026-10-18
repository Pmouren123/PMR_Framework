using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.Serialization;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// A dictionary that can be serialized by Unity, JsonUtility and the PMR storage providers.
    /// </summary>
    [Serializable]
    public class PMR_SerializableDictionary<TKey, TValue> : IDictionary<TKey, TValue>,
        ISerializationCallbackReceiver
    {
        [SerializeField] private List<TKey> keys = new List<TKey>();
        [SerializeField] private List<TValue> values = new List<TValue>();

        [NonSerialized] private Dictionary<TKey, TValue> dictionary;

        public PMR_SerializableDictionary()
        {
            dictionary = new Dictionary<TKey, TValue>();
        }

        public PMR_SerializableDictionary(IDictionary<TKey, TValue> source) : this()
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            foreach (KeyValuePair<TKey, TValue> pair in source)
                dictionary.Add(pair.Key, pair.Value);
        }

        public TValue this[TKey key]
        {
            get => Dictionary[key];
            set => Dictionary[key] = value;
        }

        public ICollection<TKey> Keys => Dictionary.Keys;
        public ICollection<TValue> Values => Dictionary.Values;
        public int Count => Dictionary.Count;
        public bool IsReadOnly => false;

        public void Add(TKey key, TValue value) => Dictionary.Add(key, value);

        public void Add(KeyValuePair<TKey, TValue> item) =>
            ((ICollection<KeyValuePair<TKey, TValue>>)Dictionary).Add(item);

        public bool ContainsKey(TKey key) => Dictionary.ContainsKey(key);

        public bool Remove(TKey key) => Dictionary.Remove(key);

        public bool TryGetValue(TKey key, out TValue value) => Dictionary.TryGetValue(key, out value);

        public void Clear() => Dictionary.Clear();

        public bool Contains(KeyValuePair<TKey, TValue> item) =>
            ((ICollection<KeyValuePair<TKey, TValue>>)Dictionary).Contains(item);

        public void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) =>
            ((ICollection<KeyValuePair<TKey, TValue>>)Dictionary).CopyTo(array, arrayIndex);

        public bool Remove(KeyValuePair<TKey, TValue> item) =>
            ((ICollection<KeyValuePair<TKey, TValue>>)Dictionary).Remove(item);

        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => Dictionary.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Creates an independent standard dictionary copy.</summary>
        public Dictionary<TKey, TValue> ToDictionary() => new Dictionary<TKey, TValue>(Dictionary);

        public void OnBeforeSerialize()
        {
            CopyDictionaryToSerializedLists();
        }

        public void OnAfterDeserialize()
        {
            RebuildDictionary();
        }

        [OnSerializing]
        private void OnSerializing(StreamingContext context)
        {
            CopyDictionaryToSerializedLists();
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            RebuildDictionary();
        }

        private Dictionary<TKey, TValue> Dictionary
        {
            get
            {
                if (dictionary == null)
                    RebuildDictionary();

                return dictionary;
            }
        }

        private void CopyDictionaryToSerializedLists()
        {
            if (keys == null) keys = new List<TKey>();
            if (values == null) values = new List<TValue>();

            keys.Clear();
            values.Clear();

            if (dictionary == null) return;

            foreach (KeyValuePair<TKey, TValue> pair in dictionary)
            {
                keys.Add(pair.Key);
                values.Add(pair.Value);
            }
        }

        private void RebuildDictionary()
        {
            dictionary = new Dictionary<TKey, TValue>();
            if (keys == null || values == null) return;

            int count = Math.Min(keys.Count, values.Count);
            for (int i = 0; i < count; i++)
            {
                TKey key = keys[i];
                if (ReferenceEquals(key, null)) continue;

                // Inspector data can contain duplicate keys. The last value is authoritative.
                dictionary[key] = values[i];
            }
        }
    }
}
