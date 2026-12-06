namespace CivDle.Core.Config;

/// <summary>Režim okna hry.</summary>
public enum WindowMode
{
    /// <summary>Klasické okno s rámečkem.</summary>
    Windowed,

    /// <summary>Celá obrazovka bez přepnutí režimu monitoru (borderless).</summary>
    Borderless,

    /// <summary>Exkluzivní celá obrazovka.</summary>
    Fullscreen,
}

/// <summary>
/// Uživatelská nastavení hry (jazyk + grafika). Neměnný record — změna vytvoří
/// kopii přes <c>with</c>; ukládá <see cref="SettingsStore"/>.
/// </summary>
public sealed record GameSettings
{
    /// <summary>
    /// ID jazyka z <c>data/lang</c>; neznámé spadne na první dostupný. Při prvním
    /// spuštění ho hra vybere podle systému (<see cref="LanguagePicker"/>);
    /// tahle výchozí hodnota platí jen pro rozbitý soubor nastavení.
    /// </summary>
    public string Language { get; init; } = LanguagePicker.Fallback;

    /// <summary>Šířka okna/rozlišení v pixelech.</summary>
    public int ResolutionWidth { get; init; } = 1280;

    /// <summary>Výška okna/rozlišení v pixelech.</summary>
    public int ResolutionHeight { get; init; } = 720;

    /// <summary>Režim okna.</summary>
    public WindowMode WindowMode { get; init; } = WindowMode.Windowed;

    /// <summary>Vertikální synchronizace.</summary>
    public bool VSync { get; init; } = true;

    /// <summary>Hlasitost zvuků 0–1 (0 = ticho).</summary>
    public float MasterVolume { get; init; } = 0.7f;

    /// <summary>
    /// Hlasitost hudby 0–1, násobí se celkovou hlasitostí. Zvlášť, protože
    /// hudbu chce každý jinak hlasitou než zvuky města (a někdo vůbec).
    /// </summary>
    public float MusicVolume { get; init; } = 0.6f;

    /// <summary>Hlasitost hudby oříznutá do 0–1 (ochrana proti ručně upravenému souboru).</summary>
    public float SafeMusicVolume => Math.Clamp(MusicVolume, 0f, 1f);

    /// <summary>
    /// Zvětšení uživatelského rozhraní (1.0 = výchozí). HUD hry je hustý a na
    /// velkém rozlišení drobný — bez tohohle je pro slabozraké nečitelný.
    /// </summary>
    public float UiScale { get; init; } = 1.0f;

    /// <summary>
    /// Omezit pohyb: vypne poletující čísla, částice a chvění obrazu. Pro hráče
    /// citlivé na pohyb (vestibulární potíže) i pro ty, komu efekty překáží ve čtení.
    /// </summary>
    public bool ReduceMotion { get; init; }

    /// <summary>
    /// Nespoléhat jen na barvu: k zelené/červené ceně přidá i značku, takže
    /// „mám / nemám" pozná i hráč s poruchou barvocitu.
    /// </summary>
    public bool ColorCues { get; init; }

    /// <summary>
    /// Jak dlouho při oddalování vydrží detaily (LOD). Stroje se liší řádově,
    /// takže volbu má mít hráč, ne jedna konstanta v kódu.
    /// </summary>
    public DetailQuality Detail { get; init; } = DetailQuality.Balanced;

    /// <summary>
    /// V jakém rozlišení se ukládají fotky a renderuje video. Nezávisí na
    /// velikosti okna — hrát se dá v okně a fotit ve 4K.
    /// </summary>
    public CaptureResolution CaptureResolution { get; init; } = CaptureResolution.Qhd1440;

    /// <summary>
    /// Kreslit na fotce dole proužek se jménem města a čísly?
    ///
    /// <para>Na sdílení je proužek to hlavní — dá obrázku smysl i pro toho, kdo
    /// hru nezná. Do traileru a na store stránku se ale nehodí: tam má být
    /// vidět hra, ne cedule s čísly.</para>
    /// </summary>
    public bool CaptureStrip { get; init; } = true;

    /// <summary>
    /// Fotit s tilt-shiftem — rozostřeným okrajem, po kterém město vypadá jako
    /// model na stole?
    ///
    /// <para>Výchozí je vypnuto: je to výrazný zásah do obrázku a kdo chce
    /// ukázat, co postavil, chce většinou vidět celé město ostře. Zapíná se
    /// na jedno kliknutí, když jde o hezkou fotku, ne o důkaz.</para>
    /// </summary>
    public bool CaptureTiltShift { get; init; }

    /// <summary>
    /// Kreslit pod budovami stín?
    ///
    /// <para>Stín dává scéně hloubku, ale je to výrazný zásah do vzhledu
    /// a ne každému sedí. Vypnutí je legitimní volba, ne degradace — proto
    /// v nastavení a ne schované za stupněm detailu.</para>
    /// </summary>
    public bool Shadows { get; init; } = true;

    /// <summary>Povolený rozsah zvětšení UI (mimo něj by se rozbilo rozvržení).</summary>
    public const float MinUiScale = 0.8f;

    /// <summary>Povolený rozsah zvětšení UI.</summary>
    public const float MaxUiScale = 1.6f;

    /// <summary>Zvětšení UI oříznuté do povoleného rozsahu (ochrana proti ručně upravenému souboru).</summary>
    public float SafeUiScale => Math.Clamp(UiScale, MinUiScale, MaxUiScale);

    /// <summary>
    /// Zvětšení UI pro dané okno: hráčovo nastavení × přizpůsobení výšce okna.
    ///
    /// <para>HUD je navržený na monitor s 1080 řádky. V nižším okně se úměrně
    /// zmenší (nejvýš na <see cref="MinScreenFit"/>), aby se panely vešly vedle
    /// sebe. Dřív se pod 900 px naopak o čtvrtinu zvětšoval (kvůli Steam Decku)
    /// a na notebooku s 1366×768 pak HUD zabral půl obrazovky a panely ležely
    /// přes sebe i přes lištu nástrojů.</para>
    ///
    /// <para>Hráčovo vlastní nastavení se tím <b>násobí</b>, ne přebíjí: kdo
    /// chce větší písmo, zvětší si UI v Nastavení (až na 160 %).</para>
    /// </summary>
    /// <param name="windowHeight">Výška okna v pixelech.</param>
    public float UiScaleFor(int windowHeight) => SafeUiScale * ScreenFit(windowHeight);

    /// <summary>Nejmenší přizpůsobení výšce okna — pod ním by písmo HUDu nešlo číst.</summary>
    public const float MinScreenFit = 0.8f;

    /// <summary>Výška okna, od které se UI nezmenšuje (monitor 1080 i s rámečkem okna).</summary>
    public const int FullSizeHeight = 1000;

    /// <summary>
    /// Přizpůsobení výšce okna: od <see cref="FullSizeHeight"/> výš 1, níž
    /// úměrně menší, nejméně <see cref="MinScreenFit"/>.
    /// </summary>
    public static float ScreenFit(int windowHeight) =>
        Math.Clamp(windowHeight / (float)FullSizeHeight, MinScreenFit, 1f);
}
