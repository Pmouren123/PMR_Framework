using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>Factory helpers for serializable tuples with inferred generic types.</summary>
    public static class PMR_SerializableTuple
    {
        public static PMR_SerializableTuple<T1, T2> Create<T1, T2>(T1 item1, T2 item2) =>
            new PMR_SerializableTuple<T1, T2>(item1, item2);

        public static PMR_SerializableTuple<T1, T2, T3> Create<T1, T2, T3>(T1 item1, T2 item2, T3 item3) =>
            new PMR_SerializableTuple<T1, T2, T3>(item1, item2, item3);

        public static PMR_SerializableTuple<T1, T2, T3, T4> Create<T1, T2, T3, T4>(
            T1 item1, T2 item2, T3 item3, T4 item4) =>
            new PMR_SerializableTuple<T1, T2, T3, T4>(item1, item2, item3, item4);
    }

    [Serializable]
    public class PMR_SerializableTuple<T1, T2> : IEquatable<PMR_SerializableTuple<T1, T2>>
    {
        [SerializeField] private T1 item1;
        [SerializeField] private T2 item2;

        public PMR_SerializableTuple() { }

        public PMR_SerializableTuple(T1 item1, T2 item2)
        {
            this.item1 = item1;
            this.item2 = item2;
        }

        public T1 Item1 { get => item1; set => item1 = value; }
        public T2 Item2 { get => item2; set => item2 = value; }

        public void Deconstruct(out T1 first, out T2 second)
        {
            first = item1;
            second = item2;
        }

        public bool Equals(PMR_SerializableTuple<T1, T2> other) =>
            other != null &&
            EqualityComparer<T1>.Default.Equals(item1, other.item1) &&
            EqualityComparer<T2>.Default.Equals(item2, other.item2);

        public override bool Equals(object obj) => Equals(obj as PMR_SerializableTuple<T1, T2>);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + EqualityComparer<T1>.Default.GetHashCode(item1);
                hash = hash * 31 + EqualityComparer<T2>.Default.GetHashCode(item2);
                return hash;
            }
        }

        public override string ToString() => $"({item1}, {item2})";

        public static implicit operator PMR_SerializableTuple<T1, T2>((T1, T2) value) =>
            new PMR_SerializableTuple<T1, T2>(value.Item1, value.Item2);

        public static implicit operator (T1, T2)(PMR_SerializableTuple<T1, T2> value) =>
            value == null ? default : (value.item1, value.item2);
    }

    [Serializable]
    public class PMR_SerializableTuple<T1, T2, T3> : IEquatable<PMR_SerializableTuple<T1, T2, T3>>
    {
        [SerializeField] private T1 item1;
        [SerializeField] private T2 item2;
        [SerializeField] private T3 item3;

        public PMR_SerializableTuple() { }

        public PMR_SerializableTuple(T1 item1, T2 item2, T3 item3)
        {
            this.item1 = item1;
            this.item2 = item2;
            this.item3 = item3;
        }

        public T1 Item1 { get => item1; set => item1 = value; }
        public T2 Item2 { get => item2; set => item2 = value; }
        public T3 Item3 { get => item3; set => item3 = value; }

        public void Deconstruct(out T1 first, out T2 second, out T3 third)
        {
            first = item1;
            second = item2;
            third = item3;
        }

        public bool Equals(PMR_SerializableTuple<T1, T2, T3> other) =>
            other != null &&
            EqualityComparer<T1>.Default.Equals(item1, other.item1) &&
            EqualityComparer<T2>.Default.Equals(item2, other.item2) &&
            EqualityComparer<T3>.Default.Equals(item3, other.item3);

        public override bool Equals(object obj) => Equals(obj as PMR_SerializableTuple<T1, T2, T3>);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + EqualityComparer<T1>.Default.GetHashCode(item1);
                hash = hash * 31 + EqualityComparer<T2>.Default.GetHashCode(item2);
                hash = hash * 31 + EqualityComparer<T3>.Default.GetHashCode(item3);
                return hash;
            }
        }

        public override string ToString() => $"({item1}, {item2}, {item3})";

        public static implicit operator PMR_SerializableTuple<T1, T2, T3>((T1, T2, T3) value) =>
            new PMR_SerializableTuple<T1, T2, T3>(value.Item1, value.Item2, value.Item3);

        public static implicit operator (T1, T2, T3)(PMR_SerializableTuple<T1, T2, T3> value) =>
            value == null ? default : (value.item1, value.item2, value.item3);
    }

    [Serializable]
    public class PMR_SerializableTuple<T1, T2, T3, T4> : IEquatable<PMR_SerializableTuple<T1, T2, T3, T4>>
    {
        [SerializeField] private T1 item1;
        [SerializeField] private T2 item2;
        [SerializeField] private T3 item3;
        [SerializeField] private T4 item4;

        public PMR_SerializableTuple() { }

        public PMR_SerializableTuple(T1 item1, T2 item2, T3 item3, T4 item4)
        {
            this.item1 = item1;
            this.item2 = item2;
            this.item3 = item3;
            this.item4 = item4;
        }

        public T1 Item1 { get => item1; set => item1 = value; }
        public T2 Item2 { get => item2; set => item2 = value; }
        public T3 Item3 { get => item3; set => item3 = value; }
        public T4 Item4 { get => item4; set => item4 = value; }

        public void Deconstruct(out T1 first, out T2 second, out T3 third, out T4 fourth)
        {
            first = item1;
            second = item2;
            third = item3;
            fourth = item4;
        }

        public bool Equals(PMR_SerializableTuple<T1, T2, T3, T4> other) =>
            other != null &&
            EqualityComparer<T1>.Default.Equals(item1, other.item1) &&
            EqualityComparer<T2>.Default.Equals(item2, other.item2) &&
            EqualityComparer<T3>.Default.Equals(item3, other.item3) &&
            EqualityComparer<T4>.Default.Equals(item4, other.item4);

        public override bool Equals(object obj) => Equals(obj as PMR_SerializableTuple<T1, T2, T3, T4>);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + EqualityComparer<T1>.Default.GetHashCode(item1);
                hash = hash * 31 + EqualityComparer<T2>.Default.GetHashCode(item2);
                hash = hash * 31 + EqualityComparer<T3>.Default.GetHashCode(item3);
                hash = hash * 31 + EqualityComparer<T4>.Default.GetHashCode(item4);
                return hash;
            }
        }

        public override string ToString() => $"({item1}, {item2}, {item3}, {item4})";

        public static implicit operator PMR_SerializableTuple<T1, T2, T3, T4>((T1, T2, T3, T4) value) =>
            new PMR_SerializableTuple<T1, T2, T3, T4>(value.Item1, value.Item2, value.Item3, value.Item4);

        public static implicit operator (T1, T2, T3, T4)(PMR_SerializableTuple<T1, T2, T3, T4> value) =>
            value == null ? default : (value.item1, value.item2, value.item3, value.item4);
    }
}
