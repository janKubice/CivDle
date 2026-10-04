using System.Collections;

#if NETSTANDARD2_1
namespace System.Collections.Generic
{
    /// <summary>
    /// Množina jen pro čtení — v .NET 5+ je v knihovně, v .NET Standard 2.1
    /// (Unity) ne. Polyfill má stejný tvar jako originál, takže kód jádra
    /// používá jedno jméno pro oba cíle.
    /// </summary>
    public interface IReadOnlySet<T> : IReadOnlyCollection<T>
    {
        bool Contains(T item);

        bool IsProperSubsetOf(IEnumerable<T> other);

        bool IsProperSupersetOf(IEnumerable<T> other);

        bool IsSubsetOf(IEnumerable<T> other);

        bool IsSupersetOf(IEnumerable<T> other);

        bool Overlaps(IEnumerable<T> other);

        bool SetEquals(IEnumerable<T> other);
    }
}
#endif

namespace CivDle.Core
{
    /// <summary>
    /// Převod <see cref="HashSet{T}"/> na <see cref="IReadOnlySet{T}"/> pro oba cíle jádra.
    ///
    /// <para>V .NET 8 <c>HashSet</c> rozhraní implementuje sám, takže se vrací
    /// tentýž objekt. V .NET Standard 2.1 (Unity) ho neimplementuje a vrací se
    /// tenký obal, který jen přeposílá dotazy — zápis přes něj nejde.</para>
    /// </summary>
    public static class ReadOnlySetExtensions
    {
        /// <summary>Množina vystavená jen pro čtení.</summary>
        public static IReadOnlySet<T> AsReadOnlySet<T>(this HashSet<T> set) =>
#if NETSTANDARD2_1
            new ReadOnlyHashSet<T>(set);
#else
            set;
#endif

#if NETSTANDARD2_1
        private sealed class ReadOnlyHashSet<T> : IReadOnlySet<T>
        {
            private readonly HashSet<T> _set;

            public ReadOnlyHashSet(HashSet<T> set) => _set = set;

            public int Count => _set.Count;

            public bool Contains(T item) => _set.Contains(item);

            public bool IsProperSubsetOf(IEnumerable<T> other) => _set.IsProperSubsetOf(other);

            public bool IsProperSupersetOf(IEnumerable<T> other) => _set.IsProperSupersetOf(other);

            public bool IsSubsetOf(IEnumerable<T> other) => _set.IsSubsetOf(other);

            public bool IsSupersetOf(IEnumerable<T> other) => _set.IsSupersetOf(other);

            public bool Overlaps(IEnumerable<T> other) => _set.Overlaps(other);

            public bool SetEquals(IEnumerable<T> other) => _set.SetEquals(other);

            public IEnumerator<T> GetEnumerator() => _set.GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => _set.GetEnumerator();
        }
#endif
    }
}
