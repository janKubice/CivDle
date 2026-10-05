#nullable enable
using UnityEngine;

namespace CivDle.World
{
    /// <summary>
    /// Uvolnění objektů Unity, které vznikly za běhu (textury, sprity,
    /// GameObjecty pohledů).
    ///
    /// <para><c>Destroy</c> za hry, <c>DestroyImmediate</c> mimo ni — EditMode
    /// testy a nástroje editoru běží bez herní smyčky a odložené zničení by se
    /// nikdy neprovedlo.</para>
    /// </summary>
    public static class UnityObjects
    {
        public static void Release(Object? target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(target);
            }
            else
            {
                Object.DestroyImmediate(target);
            }
        }
    }
}
