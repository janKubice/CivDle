namespace CivDle.World.Overlays
{
    /// <summary>
    /// Které překryvy světa hráč zapnul a jak daleko je jejich prolnutí.
    ///
    /// <para>Stav, ne logika: nastavuje ho ovládání (F3 — klávesy, nabídka
    /// Pohled, nástroj stavby), čte ho <see cref="OverlaySync"/>. Prolnutí se
    /// posouvá tady (<see cref="Advance"/>), aby se překryvy objevovaly
    /// a mizely plynule jako v MonoGame verzi.</para>
    /// </summary>
    public sealed class WorldOverlays
    {
        /// <summary>Jak rychle se překryv rozsvítí nebo zhasne (za sekundu).</summary>
        private const float FadeSpeed = 5f;

        /// <summary>Mlha války nad neprozkoumaným; ve fotorežimu se vypíná (na snímek patří svět, ne tma).</summary>
        public bool FogOfWar { get; set; } = true;

        /// <summary>
        /// Plochy a obrysy čtvrtí; ve fotorežimu a ve filmu se vypínají — je to
        /// informace pro hraní, na snímku z nich byly obdélníky přes vodu i domy.
        /// </summary>
        public bool Districts { get; set; } = true;

        /// <summary>Překryv úzkých hrdel (co stojí a proč).</summary>
        public bool Bottlenecks { get; set; }

        /// <summary>Překryv sítě; −1 = vypnuto, jinak index sítě (0 = proud).</summary>
        public int Network { get; set; } = -1;

        /// <summary>Dosah podmořské sítě (zapíná stavba v podmoří).</summary>
        public bool Subsea { get; set; }

        /// <summary>Tažená zóna (náhled nástroje); typ −1 = žádná.</summary>
        public int ZonePreviewType { get; set; } = -1;

        /// <summary>Obdélník tažené zóny v dlaždicích.</summary>
        public (int X, int Y, int Width, int Height) ZonePreview { get; set; }

        /// <summary>Prolnutí překryvu sítě 0–1.</summary>
        public float NetworkFade { get; private set; }

        /// <summary>Prolnutí podmoří 0–1.</summary>
        public float SubseaFade { get; private set; }

        /// <summary>Síť, která se právě kreslí (drží se i při zhasínání).</summary>
        public int ShownNetwork { get; private set; }

        /// <summary>Posune prolnutí o <paramref name="deltaTime"/>.</summary>
        public void Advance(float deltaTime)
        {
            if (Network >= 0)
            {
                ShownNetwork = Network;
            }

            NetworkFade = Step(NetworkFade, Network >= 0, deltaTime);
            SubseaFade = Step(SubseaFade, Subsea, deltaTime);
        }

        private static float Step(float value, bool on, float deltaTime)
        {
            float target = on ? 1f : 0f;
            float step = FadeSpeed * deltaTime;
            return value < target ? System.Math.Min(target, value + step) : System.Math.Max(target, value - step);
        }
    }
}
