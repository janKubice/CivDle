#nullable enable
using System;
using System.Collections.Generic;

namespace CivDle.World.Meshes
{
    /// <summary>
    /// Porovnávač vytvořený jednou, pro řazení seznamů za snímek.
    ///
    /// <para><b>Proč:</b> v Mono (Unity) <c>List&lt;T&gt;.Sort(Comparison&lt;T&gt;)</c>
    /// obaluje delegát při každém volání novým porovnávačem — malá alokace
    /// za každé řazení, která se za snímek sčítá. <c>Sort(IComparer&lt;T&gt;)</c>
    /// s tímhle obalem nealokuje.</para>
    /// </summary>
    public sealed class ReusableComparer<T> : IComparer<T>
    {
        private readonly Comparison<T> _comparison;

        public ReusableComparer(Comparison<T> comparison) => _comparison = comparison;

        /// <inheritdoc />
        public int Compare(T x, T y) => _comparison(x, y);
    }
}
