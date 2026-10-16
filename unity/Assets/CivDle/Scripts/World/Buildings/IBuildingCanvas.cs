#nullable enable
using CivDle.Logic.Primitives;
using UnityEngine;

namespace CivDle.World.Buildings
{
    /// <summary>
    /// Kam kreslí <see cref="BuildingPainter"/> — jedna kresba budovy, dva
    /// příjemci: pohled ve scéně (<see cref="BuildingView"/>, díly jako
    /// <see cref="SpriteRenderer"/>) a upečený řádek budov
    /// (<see cref="BuildingRows"/>, síť).
    ///
    /// <para><b>Proč:</b> vzhled budovy smí mít jen jeden zdroj pravdy. Kdyby
    /// pohled a pečení kreslily každé samo, hotová budova by po dostavbě
    /// (přechod ze staveniště do upečeného řádku) poskočila.</para>
    ///
    /// <para>Barvy jsou s přímou alfou (<see cref="Color32"/>) jako u
    /// <see cref="SpriteRenderer.color"/> — oba příjemci tak dají bajt po bajtu
    /// tutéž barvu.</para>
    /// </summary>
    internal interface IBuildingCanvas
    {
        /// <summary>Sprite na obdélníku ve world pixelech (Y dolů).</summary>
        void Draw(BuildingPart part, Sprite sprite, RectI rect, Color32 color, bool flipX = false, bool flipY = false);
    }

    /// <summary>
    /// Díl budovy. Pohled podle něj volí renderer, pečení vrstvu (stíny pod
    /// budovami, tělo mezi budovami).
    /// </summary>
    internal enum BuildingPart
    {
        /// <summary>Odraz na hladině (vrstva stínů, pod vším).</summary>
        Reflection,

        /// <summary>Kontaktní stín u paty (vrstva stínů).</summary>
        Shadow,

        /// <summary>Stín druhého slunce (Xeno).</summary>
        SecondShadow,

        /// <summary>Rámeček budovy bez spritu.</summary>
        Frame,

        /// <summary>Tělo budovy.</summary>
        Body,

        /// <summary>Přístavek: komín, markýza, šňůra.</summary>
        Extra0,

        /// <summary>Druhý kus přístavku (prádlo).</summary>
        Extra1,

        /// <summary>Třetí kus přístavku (prádlo).</summary>
        Extra2,

        /// <summary>Sněhová čepice.</summary>
        SnowCap,

        /// <summary>Truhlík nebo šmouha podle prosperity.</summary>
        Ornament,
    }
}
