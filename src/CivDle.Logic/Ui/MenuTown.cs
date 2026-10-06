using System.Numerics;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Core.WorldGen;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Ui;

/// <summary>
/// Živé město za hlavním menu (převod logiky MonoGame <c>MenuBackground</c>):
/// malá simulace na náhodném světě, do které se každých
/// <see cref="PlaceIntervalSeconds"/> přistaví budova u náhodné existující
/// — organický shluk, převážně domy — a kamera nad ním klidně krouží.
///
/// <para>Sklady se pořád dorovnávají, aby stavba nikdy nestála; strop
/// <see cref="MaxBuildings"/> drží menu levné. Náhoda tu smí být
/// nedeterministická — jde o kulisu, ne o hru.</para>
/// </summary>
public sealed class MenuTown
{
    /// <summary>Kolik budov město za menu nejvýš má.</summary>
    public const int MaxBuildings = 160;

    /// <summary>Jak často přibude budova.</summary>
    public const float PlaceIntervalSeconds = 0.35f;

    /// <summary>Přiblížení kamery nad městem.</summary>
    public const float Zoom = 1.9f;

    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly Random _random;
    private readonly int[] _weights;
    private readonly int _weightSum;
    private readonly Vector2 _focus;
    private float _placeTimer;
    private float _time;

    /// <param name="seed">Seed světa (menu bere náhodný).</param>
    /// <param name="random">Náhoda stavění (testy dávají pevnou).</param>
    public MenuTown(GameContent content, long seed, Random random)
    {
        _content = content;
        _random = random;
        var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
        Simulation = new Simulation(content, new ProceduralTerrain(content.Biomes, preset, seed), seed);

        // Váhy typů: hodně domů, sem tam pole a sklad → vyváženě rostoucí město.
        _weights = new int[content.Buildings.Count];
        for (int i = 0; i < content.Buildings.Count; i++)
        {
            _weights[i] = content.Buildings[i].Id switch
            {
                "house" => 6,
                "farm" => 2,
                "warehouse" => 1,
                _ => 2,
            };
            _weightSum += _weights[i];
        }

        _focus = SeedTown();
        CameraTarget = _focus;
    }

    /// <summary>Město za menu (kreslí ho svět, tiká ho scéna).</summary>
    public Simulation Simulation { get; }

    /// <summary>Kam se má kamera dívat (world pixely).</summary>
    public Vector2 CameraTarget { get; private set; }

    /// <summary>Nový náhodný seed pro menu.</summary>
    public static long RandomSeed() => SeedUtil.NewRandom();

    /// <summary>
    /// Snímek: dorovnání skladů, přístavba, posun kamery. Tiky simulace
    /// dodává volající (stejná smyčka jako ve hře).
    /// </summary>
    public void Update(float dt)
    {
        _time += dt;
        TopUpResources();
        Grow(dt);

        // Klidný nálet nad centrum města (jemné Lissajous kolébání).
        var drift = new Vector2(MathF.Sin(_time * 0.11f) * 90f, MathF.Cos(_time * 0.08f) * 70f);
        CameraTarget = Centroid() + drift;
    }

    /// <summary>Plynulé přiblížení kamery k cíli (jako MonoGame: Lerp s dt × 0,6).</summary>
    public void Follow(Camera2D camera, float dt) =>
        camera.CenterOn(Vector2.Lerp(camera.Position, CameraTarget, dt * 0.6f), Zoom);

    /// <summary>Doplní všechny sklady do plna — stavba za menu nesmí stát.</summary>
    public void TopUpResources()
    {
        for (int i = 0; i < _content.Resources.Count; i++)
        {
            Simulation.AddResource(i, Simulation.GetStorageCap(i));
        }
    }

    private Vector2 SeedTown()
    {
        TopUpResources();
        int house = Find("house");
        for (int radius = 0; radius < 400; radius++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != radius)
                    {
                        continue;
                    }

                    if (Simulation.TryPlaceBuilding(house, x, y) == PlacementResult.Ok)
                    {
                        return new Vector2((x + 0.5f) * TileSize, (y + 0.5f) * TileSize);
                    }
                }
            }
        }

        return Vector2.Zero;
    }

    private void Grow(float dt)
    {
        var buildings = Simulation.Buildings;
        if (buildings.Length >= MaxBuildings || buildings.Length == 0)
        {
            return;
        }

        _placeTimer -= dt;
        if (_placeTimer > 0f)
        {
            return;
        }

        _placeTimer = PlaceIntervalSeconds;
        int defIndex = PickWeighted();
        var anchor = buildings[_random.Next(buildings.Length)];

        // Pár pokusů v malém okruhu kolem náhodné budovy → organický shluk.
        for (int attempt = 0; attempt < 24; attempt++)
        {
            int ox = _random.Next(-7, 8);
            int oy = _random.Next(-7, 8);
            if (Simulation.TryPlaceBuilding(defIndex, anchor.X + ox, anchor.Y + oy) == PlacementResult.Ok)
            {
                return;
            }
        }
    }

    private int PickWeighted()
    {
        int roll = _random.Next(Math.Max(1, _weightSum));
        for (int i = 0; i < _weights.Length; i++)
        {
            roll -= _weights[i];
            if (roll < 0)
            {
                return i;
            }
        }

        return 0;
    }

    private int Find(string id)
    {
        for (int i = 0; i < _content.Buildings.Count; i++)
        {
            if (_content.Buildings[i].Id == id)
            {
                return i;
            }
        }

        return 0;
    }

    private Vector2 Centroid()
    {
        var buildings = Simulation.Buildings;
        if (buildings.Length == 0)
        {
            return _focus;
        }

        float sumX = 0f, sumY = 0f;
        for (int i = 0; i < buildings.Length; i++)
        {
            sumX += buildings[i].X;
            sumY += buildings[i].Y;
        }

        return new Vector2(sumX / buildings.Length * TileSize, sumY / buildings.Length * TileSize);
    }
}
