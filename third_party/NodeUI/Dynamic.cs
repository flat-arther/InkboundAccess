#nullable disable warnings
using System;
using System.Collections.Generic;

namespace NodeUI
{
    /// <summary>A widget property that is either a fixed value or a getter resolved each time it is read.</summary>
    public readonly struct Dynamic<T> : IEquatable<Dynamic<T>>
    {
        private readonly T _value;
        private readonly Func<T> _getter;

        public Dynamic(T value)
        {
            _value = value;
            _getter = null;
            IsSet = true;
        }

        public Dynamic(Func<T> getter)
        {
            _value = default;
            _getter = getter;
            IsSet = getter != null;
        }

        public bool IsSet { get; }
        public bool IsGetter => _getter != null;

        public T Get(T fallback = default) => _getter != null ? _getter() : IsSet ? _value : fallback;

        public static implicit operator Dynamic<T>(T value) => new Dynamic<T>(value);
        public static implicit operator Dynamic<T>(Func<T> getter) => new Dynamic<T>(getter);

        public bool Equals(Dynamic<T> other) =>
            IsSet == other.IsSet && _getter == other._getter && EqualityComparer<T>.Default.Equals(_value, other._value);

        public override bool Equals(object obj) => obj is Dynamic<T> other && Equals(other);
        public override int GetHashCode() => _getter?.GetHashCode() ?? EqualityComparer<T>.Default.GetHashCode(_value);
        public static bool operator ==(Dynamic<T> a, Dynamic<T> b) => a.Equals(b);
        public static bool operator !=(Dynamic<T> a, Dynamic<T> b) => !a.Equals(b);
    }
}
