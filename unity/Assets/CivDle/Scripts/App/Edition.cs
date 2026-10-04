namespace CivDle.App
{
    /// <summary>
    /// Která edice hry je přeložená — plná, nebo demo.
    ///
    /// <para>Překladová konstanta <c>DEMO</c> (build skript ji předá přes
    /// <c>BuildPlayerOptions.extraScriptingDefines</c>), ne nastavení ani soubor
    /// v datech: omylem rozeslaná plná hra označená jako demo je průšvih
    /// a o edici proto nesmí rozhodovat nic, co jde na disku přejmenovat.
    /// Meze dema samotné jsou v datech (<c>GameContent.EnableDemoEdition</c>).
    /// Stejné pravidlo jako v MonoGame verzi (<c>src/CivDle/Edition.cs</c>).</para>
    /// </summary>
    public static class Edition
    {
        /// <summary>Běží demoverze?</summary>
        public static readonly bool IsDemo =
#if DEMO
            true;
#else
            false;
#endif

        /// <summary>Steam App ID edice (rozhodnutí Q10).</summary>
        public static uint SteamAppId => IsDemo ? 5262680u : 5045220u;
    }
}
