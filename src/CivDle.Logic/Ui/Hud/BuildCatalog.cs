using System.Text;
using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Ui.Hud;

/// <summary>
/// Obsah vyskakovacího stavebního katalogu — převod <c>RefreshBuildMenu</c>,
/// <c>BuildableCategories</c>, <c>PopulateBuildItems</c>,
/// <c>RebuildBuildSearchIndex</c> a <c>RefreshBuildAffordability</c>.
///
/// <para>Ukazuje jen stavitelné budovy: katalog nesmí prozrazovat obsah, ke
/// kterému se hráč ještě nedostal (ani přes hledání). Hledá se i v surovinách,
/// které budova vyrábí nebo spotřebuje — „potřebuju prkna" má najít pilu, i když
/// si hráč nevzpomene, jak se jmenuje. Při zapsaném dotazu se kategorie
/// přeskočí: dotaz je silnější filtr než záložka.</para>
/// </summary>
public sealed class BuildCatalog
{
    private readonly GameContent _content;
    private readonly Localization _loc;
    private readonly List<string> _categories = new();
    private readonly List<int> _items = new();
    private SearchIndex _search = new(Array.Empty<string>());
    private string? _query;

    public BuildCatalog(GameContent content, Localization loc)
    {
        _content = content;
        _loc = loc;
    }

    /// <summary>Kategorie s aspoň jednou stavitelnou budovou (pořadí prvního výskytu).</summary>
    public IReadOnlyList<string> Categories => _categories;

    /// <summary>Zvolená záložka.</summary>
    public string SelectedCategory { get; private set; } = string.Empty;

    /// <summary>Budovy, které katalog teď ukazuje (indexy definic).</summary>
    public IReadOnlyList<int> Items => _items;

    /// <summary>Filtruje se podle dotazu (záložka se nebere v úvahu)?</summary>
    public bool IsSearching => _search.IsFiltering;

    /// <summary>
    /// Přestaví katalog podle toho, co je teď stavitelné (odemčení, Vzestup,
    /// změna jazyka). Zvolená záložka zůstane, pokud ještě existuje.
    /// </summary>
    public void Refresh(Simulation sim)
    {
        _categories.Clear();
        var entries = new string[_content.Buildings.Count];
        for (int i = 0; i < _content.Buildings.Count; i++)
        {
            if (!sim.IsBuildingBuildable(i))
            {
                entries[i] = string.Empty;
                continue;
            }

            var def = _content.Buildings[i];
            if (!_categories.Contains(def.Category))
            {
                _categories.Add(def.Category);
            }

            entries[i] = SearchText(def);
        }

        if (!_categories.Contains(SelectedCategory))
        {
            SelectedCategory = _categories.Count > 0 ? _categories[0] : string.Empty;
        }

        _search = new SearchIndex(entries);
        _search.Search(_query);
        Filter(sim);
    }

    /// <summary>Přepne záložku.</summary>
    public void SelectCategory(string category, Simulation sim)
    {
        SelectedCategory = category;
        Filter(sim);
    }

    /// <summary>Hledání napříč celým katalogem; prázdný dotaz = zpět na záložku.</summary>
    public void Search(string? query, Simulation sim)
    {
        _query = query;
        _search.Search(query);
        Filter(sim);
    }

    /// <summary>„10 dřeva, 4 kamene" — cena; se zapnutými vodítky i se značkou mám/nemám.</summary>
    public string PriceLine(int defIndex, bool affordable, bool colorCues)
    {
        string price = CostFormat.Line(_content, _loc, _content.Buildings[defIndex].BuildCost);
        return colorCues ? _loc[affordable ? "cue.yes" : "cue.no"] + ' ' + price : price;
    }

    /// <summary>
    /// „Chce sídlo Metropole: 123/300 budov" u budov, které potřebují velké
    /// sídlo; <c>null</c> u ostatních. Hráč má vidět rovnou u tlačítka, jak
    /// daleko k němu je, ne to zjišťovat odmítnutím při pokládání.
    /// </summary>
    public HudLine? RankLine(int defIndex, Simulation sim)
    {
        var def = _content.Buildings[defIndex];
        if (BuildingSummary.RequiredRank(_content, def) is not { } rank)
        {
            return null;
        }

        int largest = ToolStatus.LargestSettlementBuildings(sim);
        bool reached = sim.HighestSettlementRank >= def.MinSettlementRank;
        return new HudLine(
            _loc.Format(reached ? "hud.build.rankReached" : "hud.build.needsRank",
                _loc[rank.NameKey], Math.Min(largest, rank.MinBuildings), rank.MinBuildings),
            reached ? UiPalette.Good : UiPalette.Warn);
    }

    private void Filter(Simulation sim)
    {
        _items.Clear();
        for (int i = 0; i < _content.Buildings.Count; i++)
        {
            if (!sim.IsBuildingBuildable(i))
            {
                continue;
            }

            bool passes = _search.IsFiltering
                ? _search.IsMatch(i)
                : _content.Buildings[i].Category == SelectedCategory;
            if (passes)
            {
                _items.Add(i);
            }
        }
    }

    private string SearchText(BuildingDef def)
    {
        var text = new StringBuilder();
        text.Append(_loc[def.NameKey]).Append(' ').Append(def.Id);
        text.Append(' ').Append(_loc[$"category.{def.Category}"]);
        if (def.Recipe is { } recipe)
        {
            foreach (var output in recipe.Outputs)
            {
                text.Append(' ').Append(_loc[_content.Resources[output.ResourceIndex].NameKey]);
            }

            foreach (var input in recipe.Inputs)
            {
                text.Append(' ').Append(_loc[_content.Resources[input.ResourceIndex].NameKey]);
            }
        }

        return text.ToString();
    }
}
