using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Orbitální těžební paprsek (převod MonoGame <c>LaserRenderer</c>): sloup
/// světla z nebe do místa, kam hráč míří. Klikání na stromy se v páté hodině
/// nemění v novou mechaniku, jen v tah paprskem přes krajinu — odměna za
/// dojití daleko.
///
/// <para>Jen kresba a dohasínání; kolik se vytěží, rozhoduje simulace.
/// Aditivně — paprsek svítí skrz krajinu. Oproti plánu (<c>LineRenderer</c>)
/// jsou to tři obdélníky jako v MonoGame: svislý sloup v pohledu shora
/// <c>LineRenderer</c> nepotřebuje.</para>
/// </summary>
public sealed class OrbitalLaser
{
    /// <summary>Odkud paprsek přilétá (světové pixely nad cílem).</summary>
    public const float BeamHeight = 900f;

    /// <summary>Jak dlouho paprsek dosvítí po puštění tlačítka (s).</summary>
    public const float FadeSeconds = 0.18f;

    private const int CoreWidth = 2;

    private static readonly Rgba CoreColor = new(210, 255, 255);
    private static readonly Rgba HaloColor = new(90, 210, 255);

    private float _targetX;
    private float _targetY;
    private float _intensity;
    private float _phase;

    /// <summary>Vypnuto přístupnostní volbou „omezit pohyb".</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Svítí paprsek (nebo aspoň dohasíná)?</summary>
    public bool IsFiring => _intensity > 0.01f;

    /// <summary>Namíří paprsek (světové pixely). Volá se každý snímek, kdy hráč drží tlačítko.</summary>
    public void Aim(float worldX, float worldY)
    {
        if (!Enabled)
        {
            return;
        }

        _targetX = worldX;
        _targetY = worldY;
        _intensity = 1f;
    }

    /// <summary>Dohasínání místo tvrdého zhasnutí — paprsek, který zmizí v jednom snímku, vypadá jako chyba.</summary>
    public void Update(float dt)
    {
        _phase += dt;
        if (_intensity > 0f)
        {
            _intensity = Math.Max(0f, _intensity - dt / FadeSeconds);
        }
    }

    /// <summary>Zhasne paprsek okamžitě.</summary>
    public void Clear() => _intensity = 0f;

    /// <summary>Halo, jádro a zář dopadu (aditivně).</summary>
    public void Paint(IQuadSink sink)
    {
        if (!IsFiring)
        {
            return;
        }

        // Lehké chvění tloušťky, ať paprsek působí živě.
        float flicker = 0.85f + 0.15f * MathF.Sin(_phase * 24f);
        int top = (int)(_targetY - BeamHeight);
        int height = (int)BeamHeight;
        sink.Fill(new RectI((int)_targetX - CoreWidth * 3, top, CoreWidth * 6, height), HaloColor * (0.18f * _intensity * flicker));
        sink.Fill(new RectI((int)_targetX - CoreWidth, top, CoreWidth * 2, height), CoreColor * (0.75f * _intensity * flicker));

        // Dopad: zář na zemi, aby bylo vidět, kde paprsek pracuje.
        int glow = (int)(BuildingGeometry.TileSize * (0.9f + 0.2f * flicker));
        sink.Fill(new RectI((int)_targetX - glow / 2, (int)_targetY - glow / 2, glow, glow), HaloColor * (0.35f * _intensity));
    }
}
