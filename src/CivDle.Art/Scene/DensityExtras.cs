using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Doplňky pečení hustoty (převod MonoGame <c>BakeExtras</c>, endgame.md B4 —
/// město z výšky): buňka, kde převládá čtvrť, dostane barvu čtvrti nebo
/// zvoleného stylu; husté buňky vrhají stín na závětrnou stranu (reliéf);
/// silnice mimo zástavbu se kreslí jako tahy; centra sídel v noci září víc.
///
/// <para>Stav mezi pečeními drží jen silniční buňky (<see cref="RoadCells"/>),
/// které obnovuje vlastník při změně sítě.</para>
/// </summary>
public sealed class DensityExtras
{
    private const int Cells = DensityBaker.ChunkCells;

    private static readonly Rgba Road = new(196, 186, 160);
    private static readonly Rgba RoadNight = new Rgba(255, 214, 150) * 0.08f;

    private readonly DistrictCatalog _catalog;
    private int[] _votes = Array.Empty<int>();
    private int _types;
    private IReadOnlyList<District> _districts = Array.Empty<District>();

    public DensityExtras(DistrictCatalog catalog) => _catalog = catalog;

    /// <summary>Reliéf posledního pečení (světlo/stín na buňku, předvynásobené).</summary>
    public Rgba[] Relief { get; } = new Rgba[Cells * Cells];

    /// <summary>Počet silničních dlaždic v buňce (klíč <c>TileKey.Pack</c> buňky).</summary>
    public Dictionary<long, int> RoadCells { get; } = new();

    /// <summary>Mění se s každým přepočtem silnic — čtverce se podle ní přepečou.</summary>
    public long RoadVersion { get; set; }

    /// <summary>Spočte silniční buňky znovu ze seznamu silnic.</summary>
    public void RefreshRoads(IReadOnlyList<RoadTile> roads)
    {
        RoadCells.Clear();
        for (int i = 0; i < roads.Count; i++)
        {
            long cell = TileKey.Pack(
                DensityBaker.FloorDiv(roads[i].X, DensityBaker.CellTiles),
                DensityBaker.FloorDiv(roads[i].Y, DensityBaker.CellTiles));
            RoadCells.TryGetValue(cell, out int count);
            RoadCells[cell] = count + 1;
        }

        RoadVersion++;
    }

    /// <summary>Připraví pečení čtverce: vynuluje hlasy čtvrtí a reliéf.</summary>
    public void Begin(Simulation simulation)
    {
        _districts = simulation.Districts;
        _types = _catalog.Types.Count;
        int needed = Cells * Cells * Math.Max(1, _types);
        if (_votes.Length < needed)
        {
            _votes = new int[needed];
        }
        else
        {
            Array.Clear(_votes, 0, needed);
        }

        Array.Clear(Relief, 0, Relief.Length);
    }

    /// <summary>Budova v buňce hlasuje za druh své čtvrti.</summary>
    public void Vote(int cell, int districtIndex)
    {
        if (_types == 0 || districtIndex < 0 || districtIndex >= _districts.Count)
        {
            return;
        }

        int type = _districts[districtIndex].TypeIndex;
        if (type >= 0 && type < _types)
        {
            _votes[cell * _types + type]++;
        }
    }

    /// <summary>Vede přes čtverec nějaká silnice?</summary>
    public bool HasRoadsIn(int originCellX, int originCellY)
    {
        if (RoadCells.Count == 0)
        {
            return false;
        }

        for (int y = 0; y < Cells; y++)
        {
            for (int x = 0; x < Cells; x++)
            {
                if (RoadCells.ContainsKey(TileKey.Pack(originCellX + x, originCellY + y)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Dokončí pečení: čtvrti, tahy, reliéf, zář center.</summary>
    public void Finish(Simulation simulation, int originCellX, int originCellY, int[] counts, Rgba[] day, Rgba[] night)
    {
        for (int y = 0; y < Cells; y++)
        {
            for (int x = 0; x < Cells; x++)
            {
                int i = y * Cells + x;
                int count = counts[i];
                if (count > 0)
                {
                    PaintDistrict(simulation, i, count, day, night);
                }
                else if (RoadCells.TryGetValue(TileKey.Pack(originCellX + x, originCellY + y), out int roads) && roads >= 2)
                {
                    day[i] = Road * 0.75f;
                    night[i] = RoadNight;
                }

                Relief[i] = ReliefFor(counts, x, y);
            }
        }

        GlowCentres(simulation, originCellX, originCellY, night);
    }

    private void PaintDistrict(Simulation simulation, int cell, int count, Rgba[] day, Rgba[] night)
    {
        int best = -1, bestVotes = 0;
        for (int t = 0; t < _types; t++)
        {
            int votes = _votes[cell * _types + t];
            if (votes > bestVotes)
            {
                best = t;
                bestVotes = votes;
            }
        }

        // Většina, ne jen nejvíc: buňka napůl z domů mimo čtvrť zůstane hustotou.
        if (best < 0 || bestVotes * 2 < count)
        {
            return;
        }

        int style = simulation.DistrictStyleOf(best);
        var styleDef = style >= 0 && style < _catalog.Styles.Count ? _catalog.Styles[style] : null;
        var baseColor = (styleDef?.MapColor ?? _catalog.Types[best].MapColor).ToRgba();
        float t01 = MathF.Min(1f, count / (float)DensityBaker.DenseCount);
        day[cell] = Rgba.Lerp(baseColor, Rgba.White, 0.25f * t01) * (0.55f + (0.35f * t01));

        if (styleDef?.NightColor is { } nightColor)
        {
            float strength = night[cell].A / 255f;
            night[cell] = nightColor.ToRgba() * strength;
        }
    }

    private static Rgba ReliefFor(int[] counts, int x, int y)
    {
        int count = counts[y * Cells + x];
        int neighbour = x > 0 && y > 0 ? counts[(y - 1) * Cells + (x - 1)] : count;
        int difference = count - neighbour;
        if (difference > 0)
        {
            return Rgba.White * (0.16f * MathF.Min(1f, difference / (float)DensityBaker.DenseCount));
        }

        if (difference < 0)
        {
            // Stín vrhá i hustý soused na prázdnou zem — město pak stojí, neleží.
            return Rgba.Black * (0.28f * MathF.Min(1f, -difference / (float)DensityBaker.DenseCount));
        }

        return Rgba.Transparent;
    }

    private static void GlowCentres(Simulation simulation, int originCellX, int originCellY, Rgba[] night)
    {
        var settlements = simulation.Settlements;
        for (int s = 0; s < settlements.Count; s++)
        {
            var settlement = settlements[s];
            int rank = Math.Max(0, settlement.RankIndex);
            float radius = 2f + rank * 1.5f;
            float cx = settlement.CenterX / DensityBaker.CellTiles - originCellX;
            float cy = settlement.CenterY / DensityBaker.CellTiles - originCellY;
            if (cx + radius < 0 || cy + radius < 0 || cx - radius >= Cells || cy - radius >= Cells)
            {
                continue;
            }

            float boost = 0.12f + 0.05f * rank;
            int minX = Math.Max(0, (int)(cx - radius)), maxX = Math.Min(Cells - 1, (int)(cx + radius));
            int minY = Math.Max(0, (int)(cy - radius)), maxY = Math.Min(Cells - 1, (int)(cy + radius));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float distance = MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (distance >= radius)
                    {
                        continue;
                    }

                    int i = y * Cells + x;
                    float current = night[i].A / 255f;
                    float add = boost * (1f - distance / radius) * (current > 0 ? 1f : 0.3f);
                    float next = MathF.Min(1f, current + add);
                    night[i] = current > 0 ? night[i] * (next / current) : Rgba.White * next;
                }
            }
        }
    }
}
