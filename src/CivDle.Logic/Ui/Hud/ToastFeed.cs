using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui.Hud;

/// <summary>Jedna vyskakovací zpráva: text, barva pruhu a jak dlouho už visí.</summary>
public sealed class Toast
{
    internal Toast(string text, Rgba accent)
    {
        Text = text;
        Accent = accent;
    }

    public string Text { get; }

    public Rgba Accent { get; }

    /// <summary>Stáří v sekundách.</summary>
    public float Age { get; internal set; }

    /// <summary>Krytí 0–1 (náběh a doznění).</summary>
    public float Alpha => ToastFeed.Fade(Age);
}

/// <summary>
/// Vyskakovací zprávy (toasty) — splněný úkol, achievement, sloučený blok,
/// plný sklad. Logika MonoGame <c>ToastRenderer</c> bez kreslení: krátký
/// život, náběh a doznění, nejnovější nahoře.
///
/// <para>Seznam stojí u pravého okraje pod panelem stavu světa, ne uprostřed:
/// guvernér zprávy vyrábí pořád a sloupec cedulí přes město překážel. Víc než
/// <see cref="MaxVisible"/> najednou se neukazuje — dávka z rychlé automatiky
/// by zaplnila celou výšku obrazovky.</para>
/// </summary>
public sealed class ToastFeed
{
    /// <summary>Jak dlouho zpráva visí (s).</summary>
    public const float LifeSeconds = 4.5f;

    /// <summary>Náběh (s).</summary>
    public const float FadeInSeconds = 0.25f;

    /// <summary>Doznění (s).</summary>
    public const float FadeOutSeconds = 0.7f;

    /// <summary>Kolik zpráv se nanejvýš ukazuje naráz; zbytek dožije neviditelně.</summary>
    public const int MaxVisible = 6;

    private readonly List<Toast> _toasts = new();

    /// <summary>Zprávy od nejnovější.</summary>
    public IReadOnlyList<Toast> All => _toasts;

    /// <summary>Kolik zpráv je teď vidět.</summary>
    public int VisibleCount => Math.Min(_toasts.Count, MaxVisible);

    /// <summary>Změnil se seznam od posledního dotazu? (UI pak přeskládá řádky.)</summary>
    public int Revision { get; private set; }

    /// <summary>Přidá zprávu navrch.</summary>
    public void Add(string text, Rgba accent)
    {
        _toasts.Insert(0, new Toast(text, accent));
        Revision++;
    }

    /// <summary>Zahodí všechny zprávy (focení do obchodu).</summary>
    public void Clear()
    {
        if (_toasts.Count > 0)
        {
            _toasts.Clear();
            Revision++;
        }
    }

    /// <summary>Posune stáří; prošlé zprávy odejdou.</summary>
    public void Update(float deltaTime)
    {
        bool removed = false;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            var toast = _toasts[i];
            toast.Age += deltaTime;
            if (toast.Age >= LifeSeconds)
            {
                _toasts.RemoveAt(i);
                removed = true;
            }
        }

        if (removed)
        {
            Revision++;
        }
    }

    /// <summary>Krytí podle stáří.</summary>
    public static float Fade(float age)
    {
        if (age < FadeInSeconds)
        {
            return age / FadeInSeconds;
        }

        float remaining = LifeSeconds - age;
        return remaining < FadeOutSeconds ? Math.Max(0f, remaining / FadeOutSeconds) : 1f;
    }
}

/// <summary>
/// Velký nápis přes horní část obrazovky pro okamžiky, které si hráč má
/// zapamatovat („Tohle bude tvoje město", „Město teď pracuje samo", oslava
/// milníku). Logika MonoGame <c>MomentBanner</c>: pomalý nájezd zdola,
/// sám zmizí, hru nezastaví a na klik nečeká.
/// </summary>
public sealed class MomentBanner
{
    /// <summary>Náběh (s).</summary>
    public const float FadeInSeconds = 0.6f;

    /// <summary>Doznění (s).</summary>
    public const float FadeOutSeconds = 1.0f;

    /// <summary>O kolik pixelů nápis při náběhu vyjede zdola.</summary>
    public const float RisePixels = 14f;

    private float _age;
    private float _life;

    public string Title { get; private set; } = string.Empty;

    public string Subtitle { get; private set; } = string.Empty;

    public Rgba Accent { get; private set; }

    /// <summary>Kolikrát se nápis vyměnil (UI přepíše texty jen při změně).</summary>
    public int Revision { get; private set; }

    /// <summary>Právě se něco ukazuje? Další okamžik počká, ať se nepřekřikují.</summary>
    public bool IsShowing => _age < _life;

    /// <summary>Krytí 0–1.</summary>
    public float Alpha =>
        !IsShowing ? 0f
        : _age < FadeInSeconds ? _age / FadeInSeconds
        : _age > _life - FadeOutSeconds ? Math.Max(0f, (_life - _age) / FadeOutSeconds)
        : 1f;

    /// <summary>Posun dolů při náběhu (px), 0 po dojetí.</summary>
    public float Rise => (1f - Math.Min(1f, _age / FadeInSeconds)) * RisePixels;

    /// <summary>Ukáže nápis; předchozí nahradí.</summary>
    public void Show(string title, string subtitle, Rgba accent, float seconds)
    {
        Title = title;
        Subtitle = subtitle;
        Accent = accent;
        _age = 0f;
        _life = seconds;
        Revision++;
    }

    /// <summary>Ukončí nápis hned (hráč už jedná, nemá mu stát v cestě).</summary>
    public void Dismiss() => _age = Math.Max(_age, _life - FadeOutSeconds);

    public void Update(float deltaTime)
    {
        if (IsShowing)
        {
            _age += deltaTime;
        }
    }
}

/// <summary>
/// Oslava milníku (tisící obyvatel, Vzestup, div): nápis v pruhu přes celou
/// šířku, přiletí zdola, chvíli stojí a odletí nahoru. Logika MonoGame
/// <c>CelebrationRenderer</c> bez kreslení. S volbou „omezit pohyb" se
/// nespouští (<see cref="Enabled"/>).
/// </summary>
public sealed class Celebration
{
    /// <summary>Přílet (s).</summary>
    public const float FlyInSeconds = 0.35f;

    /// <summary>Stání (s).</summary>
    public const float HoldSeconds = 1.6f;

    /// <summary>Odlet (s).</summary>
    public const float FlyOutSeconds = 0.5f;

    /// <summary>Celá oslava (s).</summary>
    public const float TotalSeconds = FlyInSeconds + HoldSeconds + FlyOutSeconds;

    private float _age = TotalSeconds;

    /// <summary>Vypnuto přístupnostní volbou „omezit pohyb".</summary>
    public bool Enabled { get; set; } = true;

    public string Text { get; private set; } = string.Empty;

    public Rgba Color { get; private set; } = UiPalette.TextBright;

    /// <summary>Kolikrát se nápis vyměnil.</summary>
    public int Revision { get; private set; }

    /// <summary>Běží oslava?</summary>
    public bool IsPlaying => _age < TotalSeconds && Text.Length > 0;

    /// <summary>Svislý posun nápisu (px; kladný dolů).</summary>
    public float Offset =>
        _age < FlyInSeconds ? (1f - EaseOut(_age / FlyInSeconds)) * 70f
        : _age < FlyInSeconds + HoldSeconds ? 0f
        : -EaseOut(Math.Min(1f, (_age - FlyInSeconds - HoldSeconds) / FlyOutSeconds)) * 50f;

    /// <summary>Krytí 0–1.</summary>
    public float Alpha =>
        !IsPlaying ? 0f
        : _age < FlyInSeconds ? _age / FlyInSeconds
        : _age < FlyInSeconds + HoldSeconds ? 1f
        : Math.Max(0f, 1f - (_age - FlyInSeconds - HoldSeconds) / FlyOutSeconds);

    /// <summary>Spustí oslavu; běžící se přeruší.</summary>
    public void Show(string text, Rgba color)
    {
        if (!Enabled)
        {
            return;
        }

        Text = text;
        Color = color;
        _age = 0f;
        Revision++;
    }

    public void Update(float deltaTime)
    {
        if (_age < TotalSeconds)
        {
            _age += deltaTime;
        }
    }

    private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);
}
