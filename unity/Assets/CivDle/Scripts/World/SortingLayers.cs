namespace CivDle.World
{
    /// <summary>
    /// Jména vrstev řazení světa zdola nahoru (docs/unity/02-architektura.md §7.4).
    /// Pořadí v projektu drží <c>ProjectSetup.SortingLayers</c>; tady jsou
    /// jen jména, ať se nepíšou řetězcem na deseti místech.
    /// </summary>
    public static class SortingLayers
    {
        /// <summary>Terén, porost, zpevněná zem, stopa sítí.</summary>
        public const string Ground = "Ground";

        /// <summary>Zóny, podmoří, sítě, tvář čtvrtí, landmarky, hranice cizích měst.</summary>
        public const string GroundOverlay = "GroundOverlay";

        /// <summary>Stezky, stromy a kameny, nálezy, zvláštní místa, silnice, provoz.</summary>
        public const string Roads = "Roads";

        /// <summary>Stíny a odrazy pod objekty.</summary>
        public const string Shadows = "Shadows";

        /// <summary>Budovy, chodci, fauna — řazené podle Y.</summary>
        public const string Objects = "Objects";

        /// <summary>Ptáci, letadla, balony.</summary>
        public const string Air = "Air";

        /// <summary>Mraky, déšť, stíny mraků.</summary>
        public const string Weather = "Weather";

        /// <summary>Znečištění, hrdla, mlha války — informace přes město.</summary>
        public const string Overlay = "Overlay";

        /// <summary>Emisivní okna a lampy.</summary>
        public const string Lights = "Lights";

        /// <summary>Popisky, duchové nástrojů, ukazatel průvodce.</summary>
        public const string WorldUI = "WorldUI";
    }
}
