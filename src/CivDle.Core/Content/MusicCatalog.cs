using System.Text.Json;

namespace CivDle.Core.Content;

/// <summary>
/// Skladba z <c>data/music.json</c>.
/// </summary>
/// <param name="Id">Stabilní ID skladby.</param>
/// <param name="File">Cesta k souboru OGG vůči složce dat (<c>music/menu.ogg</c>).</param>
/// <param name="Plays">Kdy hraje: <see cref="MusicCatalog.MenuContext"/>, <see cref="MusicCatalog.GalaxyContext"/> nebo ID světa.</param>
public sealed record MusicTrackDef(string Id, string File, string Plays);

/// <summary>
/// Hudba hry z <c>data/music.json</c>: která skladba hraje v menu, na mapě
/// galaxie a na kterém světě, jak hlasitě a jak dlouhé ticho je mezi
/// opakováními.
///
/// <para><b>Proč data:</b> skladby jsou obsah (CLAUDE.md: obsah do dat) - nový
/// svět dostane hudbu záznamem v JSON a souborem, ne změnou kódu. Kód přehrávače
/// řeší jen „jak" (prolínání, ticho, hlasitost).</para>
///
/// <para><b>Proč ticho mezi opakováními:</b> idle hra běží hodiny a tříminutová
/// skladba pořád dokola by omrzela; chvíle jen se zvuky města ji nechá
/// vydechnout.</para>
///
/// <para>Bez souboru <c>music.json</c> hra běží potichu (<see cref="Empty"/>),
/// stejně jako u ostatních volitelných dat. Chybný soubor naopak spadne hned
/// při startu (fail-fast): neznámý svět, chybějící OGG, nesmyslná čísla.</para>
/// </summary>
public sealed class MusicCatalog
{
    /// <summary>Kontext hlavního menu.</summary>
    public const string MenuContext = "menu";

    /// <summary>Kontext mapy galaxie.</summary>
    public const string GalaxyContext = "galaxy";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public MusicCatalog(
        IReadOnlyList<MusicTrackDef> tracks, double volume, double fadeSeconds,
        double silenceMinSeconds, double silenceMaxSeconds)
    {
        Tracks = tracks;
        Volume = volume;
        FadeSeconds = fadeSeconds;
        SilenceMinSeconds = silenceMinSeconds;
        SilenceMaxSeconds = silenceMaxSeconds;
    }

    /// <summary>Žádná hudba (chybí <c>music.json</c>).</summary>
    public static MusicCatalog Empty { get; } = new(Array.Empty<MusicTrackDef>(), 0, 1, 0, 0);

    /// <summary>Skladby v pořadí ze souboru.</summary>
    public IReadOnlyList<MusicTrackDef> Tracks { get; }

    /// <summary>Hlasitost hudby 0–1 před hráčovým nastavením (hudba má být pod zvuky města, ne přes ně).</summary>
    public double Volume { get; }

    /// <summary>Jak dlouho se skladby prolínají při změně kontextu (s).</summary>
    public double FadeSeconds { get; }

    /// <summary>Nejkratší ticho mezi opakováními (s).</summary>
    public double SilenceMinSeconds { get; }

    /// <summary>Nejdelší ticho mezi opakováními (s).</summary>
    public double SilenceMaxSeconds { get; }

    /// <summary>
    /// Skladba pro kontext. Svět bez vlastní skladby hraje hudbu Domoviny
    /// (nový svět v datech tak nezůstane potichu); neznámý kontext = ticho.
    /// </summary>
    public MusicTrackDef? TrackFor(string context)
    {
        for (int i = 0; i < Tracks.Count; i++)
        {
            if (Tracks[i].Plays == context)
            {
                return Tracks[i];
            }
        }

        if (context is MenuContext or GalaxyContext)
        {
            return null;
        }

        for (int i = 0; i < Tracks.Count; i++)
        {
            if (Tracks[i].Plays == WorldScope.HomeId)
            {
                return Tracks[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Načte <c>music.json</c> ze složky dat a ověří ho proti známým světům.
    /// </summary>
    /// <param name="dataDirectory">Složka dat (obsahuje <c>music.json</c> a soubory skladeb).</param>
    /// <param name="worldIds">ID světů, pro které smí skladba hrát (Domovina a kolonie).</param>
    /// <exception cref="ContentLoadException">Chyba v datech - se srozumitelnou hláškou.</exception>
    public static MusicCatalog Load(string dataDirectory, IEnumerable<string> worldIds)
    {
        string path = Path.Combine(dataDirectory, "music.json");
        if (!System.IO.File.Exists(path))
        {
            return Empty;
        }

        MusicDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<MusicDto>(System.IO.File.ReadAllText(path), JsonOptions);
        }
        catch (JsonException e)
        {
            throw new ContentLoadException(path, $"neplatný JSON ({e.Message}).");
        }

        if (dto == null)
        {
            throw new ContentLoadException(path, "soubor je prázdný.");
        }

        if (dto.SchemaVersion != ContentLoader.SupportedSchemaVersion)
        {
            throw new ContentLoadException(path, $"nepodporovaná verze schématu {dto.SchemaVersion}.");
        }

        if (dto.Volume is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'volume' musí být 0–1, je {dto.Volume}.");
        }

        if (dto.FadeSeconds is <= 0 or > 30)
        {
            throw new ContentLoadException(path, $"'fadeSeconds' musí být nad 0 a nejvýš 30, je {dto.FadeSeconds}.");
        }

        double[] silence = dto.SilenceSeconds ?? new[] { 0.0, 0.0 };
        if (silence.Length != 2 || silence[0] < 0 || silence[1] < silence[0] || silence[1] > 600)
        {
            throw new ContentLoadException(path, "'silenceSeconds' musí být [nejkratší, nejdelší] v rozsahu 0–600 s.");
        }

        var contexts = new HashSet<string>(worldIds) { MenuContext, GalaxyContext, WorldScope.HomeId };
        var ids = new HashSet<string>();
        var plays = new HashSet<string>();
        var tracks = new List<MusicTrackDef>();
        foreach (var track in dto.Tracks ?? new List<TrackDto>())
        {
            if (string.IsNullOrWhiteSpace(track.Id))
            {
                throw new ContentLoadException(path, "skladba bez 'id'.");
            }

            if (!ids.Add(track.Id))
            {
                throw new ContentLoadException(path, $"skladba '{track.Id}' je tu dvakrát.");
            }

            if (string.IsNullOrWhiteSpace(track.Plays) || !contexts.Contains(track.Plays))
            {
                throw new ContentLoadException(path,
                    $"skladba '{track.Id}' má neznámé 'plays' '{track.Plays}' - povolené: {string.Join(", ", contexts.OrderBy(c => c, StringComparer.Ordinal))}.");
            }

            if (!plays.Add(track.Plays))
            {
                throw new ContentLoadException(path, $"pro '{track.Plays}' jsou dvě skladby - hraje jen jedna.");
            }

            if (string.IsNullOrWhiteSpace(track.File) || Path.IsPathRooted(track.File) || track.File.Contains(".."))
            {
                throw new ContentLoadException(path, $"skladba '{track.Id}': 'file' musí být cesta uvnitř složky dat.");
            }

            if (!System.IO.File.Exists(Path.Combine(dataDirectory, track.File)))
            {
                throw new ContentLoadException(path, $"skladba '{track.Id}': soubor '{track.File}' neexistuje.");
            }

            tracks.Add(new MusicTrackDef(track.Id, track.File.Replace('\\', '/'), track.Plays));
        }

        return new MusicCatalog(tracks, dto.Volume, dto.FadeSeconds, silence[0], silence[1]);
    }

    private sealed class MusicDto
    {
        public int SchemaVersion { get; set; }

        public double Volume { get; set; } = 0.5;

        public double FadeSeconds { get; set; } = 3;

        public double[]? SilenceSeconds { get; set; }

        public List<TrackDto>? Tracks { get; set; }
    }

    private sealed class TrackDto
    {
        public string? Id { get; set; }

        public string? File { get; set; }

        public string? Plays { get; set; }
    }
}
