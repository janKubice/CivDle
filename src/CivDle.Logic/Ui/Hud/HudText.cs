using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui.Hud;

/// <summary>
/// Texty HUD nad simulací — převod <c>RefreshHudTexts</c> a jeho pomocníků
/// z MonoGame <c>GameplayScreen</c> bez prvků UI.
///
/// <para>Každá metoda vrací <see cref="HudLine"/>: text, barvu a případně
/// bublinu. Pravidla („řádek o smogu až když se něco kazí", „měřítko
/// zežloutne u stropu") jsou tak na jednom místě a testují se bez enginu;
/// UI Toolkit jen přepíše popisek.</para>
///
/// <para>Simulaci jen čte (vrstva UI, CLAUDE.md).</para>
/// </summary>
public static class HudText
{
    /// <summary>„Obyvatelé 120 / 200" — populace a bydlení.</summary>
    public static HudLine Population(Localization loc, Simulation sim)
    {
        // Bez slova „Obyvatelé": vedle čísla je ikona lidí. Celá věta jde do bubliny.
        string population = Numbers.Format(sim.Population), housing = Numbers.Format(sim.HousingCapacity);
        return new HudLine($"{population} / {housing}", UiPalette.TextBright,
            loc.Format("hud.population", population, housing));
    }

    /// <summary>
    /// Nadpis pravého panelu: jméno největšího sídla (stejné jako na sdílecí
    /// kartě); dokud žádné sídlo nevzniklo, „Bezejmenná osada".
    /// </summary>
    public static string CityName(Localization loc, Simulation sim) => CivDle.Logic.Capture.ShareCardText.Headline(sim, loc);

    /// <summary>Ikona nálady vedle spokojenosti: úsměv, neutrální tvář, mračení (stejné prahy jako barva).</summary>
    public static string MoodIcon(Simulation sim) =>
        sim.Happiness >= 0.75 ? "ui.mood.happy" : sim.Happiness >= 0.45 ? "ui.mood.neutral" : "ui.mood.sad";

    /// <summary>Ikona ročního období (<c>ui.season.&lt;id&gt;</c>); bez období null.</summary>
    public static string? SeasonIcon(Simulation sim) => sim.CurrentSeason is { } season ? $"ui.season.{season.Id}" : null;

    /// <summary>Budovy bez dělníků — bez nich hráč neví, proč stavění přestalo něco přinášet.</summary>
    public static HudLine IdleBuildings(Localization loc, Simulation sim) =>
        sim.IdleBuildings > 0
            ? new HudLine(loc.Format("hud.idleBuildings", sim.IdleBuildings), UiPalette.Warn)
            : HudLine.Hidden;

    /// <summary>Dozvuky voleb z událostí; zelené, oranžové, když něco ubírá.</summary>
    public static HudLine EventEffects(GameContent content, Localization loc, Simulation sim)
    {
        var active = sim.EventEffects.Active;
        string line = EventChoiceSummary.ActiveLine(content, loc, active, sim.TickCount);
        return line.Length == 0
            ? HudLine.Hidden
            : new HudLine(line, EventChoiceSummary.AnyPenalty(active) ? UiPalette.Warn : UiPalette.Good);
    }

    /// <summary>Jméno éry.</summary>
    public static HudLine Era(GameContent content, Localization loc, Simulation sim)
    {
        int eraIndex = sim.CurrentEraIndex;
        return eraIndex >= 0
            ? new HudLine(loc.Format("hud.era", loc[content.Eras[eraIndex].NameKey]), UiPalette.TextBright)
            : HudLine.Hidden;
    }

    /// <summary>
    /// „Další: Doba bronzová (Kovářství)" — kam to celé směřuje. Samotné jméno
    /// éry je jen údaj; tohle z něj dělá směr. Poslední éra nic neukazuje.
    /// </summary>
    public static HudLine NextEra(GameContent content, Localization loc, Simulation sim)
    {
        var eras = content.Eras;
        int currentIndex = sim.CurrentEraIndex;
        int currentOrder = currentIndex >= 0 ? eras[currentIndex].Order : int.MinValue;

        EraDef? next = null;
        foreach (var era in eras.All)
        {
            if (era.Order > currentOrder && (next is null || era.Order < next.Order))
            {
                next = era;
            }
        }

        if (next is null || next.UnlockTechId.Length == 0
            || !content.Techs.TryIndexOf(next.UnlockTechId, out int techIndex))
        {
            return HudLine.Hidden;
        }

        return new HudLine(
            loc.Format("hud.eraNext", loc[next.NameKey], loc[content.Techs[techIndex].NameKey]),
            UiPalette.TextDim);
    }

    /// <summary>
    /// Měřítko (stupeň Vzestupu). Dokud je kam růst, stačí jméno; u stropu se
    /// strop ukáže a řádek zežloutne — zastavený růst musí vypadat jako pobídka
    /// k Vzestupu, ne jako porouchaná hra. V demu strop drží ukázka, ne měřítko.
    /// </summary>
    public static HudLine Tier(GameContent content, Localization loc, Simulation sim, bool isDemo)
    {
        int tierIndex = sim.CurrentTierIndex;
        if (tierIndex < 0)
        {
            return HudLine.Hidden;
        }

        string tierName = loc[content.AscensionTiers[tierIndex].NameKey];
        bool capped = sim.IsAtScaleCap;
        bool demoCap = capped && isDemo;
        string cap = Numbers.Format(sim.PopulationCap);
        string text = capped ? loc.Format("hud.tierCapped", tierName, cap) : loc.Format("hud.tier", tierName);
        var color = capped
            ? demoCap ? UiPalette.Warn : UiPalette.TextBright
            : UiPalette.Accent;
        // Věta o stropu ukázky je na kompaktní panel dlouhá - patří do bubliny.
        return new HudLine(text, color, demoCap ? loc.Format("demo.popCap", cap) : null);
    }

    /// <summary>Body Vzestupu a Odkazu — až když je hráč má; nula na startu je jen šum.</summary>
    public static HudLine Currencies(Localization loc, Simulation sim)
    {
        long ascend = sim.PrestigePoints;
        long legacy = sim.LegacyAvailable ? sim.LegacyPoints : 0;
        string text = (ascend, legacy) switch
        {
            (0, 0) => string.Empty,
            (_, 0) => loc.Format("hud.prestigePoints", Numbers.Format(ascend)),
            (0, _) => loc.Format("hud.legacyPoints", Numbers.Format(legacy)),
            _ => loc.Format("hud.prestigePoints", Numbers.Format(ascend))
                + "   " + loc.Format("hud.legacyPoints", Numbers.Format(legacy)),
        };
        return new HudLine(text, UiPalette.TextBright);
    }

    /// <summary>Počasí: ambientní jen informuje, extrémní varuje oranžově i s odpočtem.</summary>
    public static HudLine Weather(GameContent content, Localization loc, Simulation sim)
    {
        int weatherIndex = sim.CurrentWeatherIndex;
        if (weatherIndex < 0)
        {
            return HudLine.Hidden;
        }

        string name = loc[content.Weather[weatherIndex].NameKey];
        return sim.IsExtremeWeather
            ? new HudLine(
                loc.Format("hud.weatherExtreme", name, (int)Math.Ceiling(sim.WeatherSecondsRemaining)),
                UiPalette.Warn)
            : new HudLine(loc.Format("hud.weather", name), UiPalette.Accent);
    }

    /// <summary>
    /// Předpověď přírodního jevu („Písečná bouře od západu — za 42 s", pak
    /// „probíhá"); mimo bouři na světě s přílivem hladina („Příliv stoupá (63 %)").
    /// </summary>
    public static HudLine Hazard(GameContent content, Localization loc, Simulation sim)
    {
        var view = sim.CurrentHazard;
        if (view.HazardIndex < 0)
        {
            int tide = sim.TideHazardIndex;
            if (tide < 0)
            {
                return HudLine.Hidden;
            }

            var tideDef = content.Hazards.Hazards[tide];
            return new HudLine(
                loc.Format(sim.TideRising ? tideDef.RisingKey : tideDef.EbbingKey, (int)Math.Round(sim.TideLevel * 100)),
                UiPalette.Warn);
        }

        var hazard = content.Hazards.Hazards[view.HazardIndex];
        string name = loc[hazard.NameKey];
        if (hazard.Eruption is not null || hazard.Flora is not null)
        {
            // Erupce ani tep flóry nepřichází „od západu" — duní průduch, dýchá flóra.
            return new HudLine(
                view.Phase == HazardPhase.Warning
                    ? loc.Format("hud.hazard.soon", name, (int)Math.Ceiling(view.SecondsToStart))
                    : loc.Format("hud.hazard.active", name),
                UiPalette.Warn);
        }

        return new HudLine(
            view.Phase == HazardPhase.Warning
                ? loc.Format("hud.hazard.warning", name, loc[$"hazard.from.{view.DirectionIndex}"], (int)Math.Ceiling(view.SecondsToStart))
                : loc.Format("hud.hazard.active", name),
            UiPalette.Warn);
    }

    /// <summary>
    /// Roční období v barvě z dat; zima bez paliva zčervená a bublina řekne
    /// proč — mrznoucí město je jediná chvíle, kdy období hráče opravdu brzdí.
    /// </summary>
    public static HudLine Season(Localization loc, Simulation sim)
    {
        if (sim.CurrentSeason is not { } season)
        {
            return HudLine.Hidden;
        }

        bool freezing = season.NeedsHeating && !sim.HasFuelForHeating;
        return new HudLine(
            loc.Format("hud.season", loc[season.NameKey]),
            freezing ? UiPalette.Bad : season.TintColor.ToRgba(),
            freezing
                ? loc["hud.season.freezing"]
                : loc.Format("hud.season.tip", loc[season.NameKey], loc[season.DescriptionKey]));
    }

    /// <summary>Stav obrany: kolik nepřátel je na mapě, jinak za jak dlouho přijde vlna.</summary>
    public static HudLine Frontier(Localization loc, Simulation sim)
    {
        if (!sim.FrontierDefense)
        {
            return HudLine.Hidden;
        }

        var frontier = sim.Frontier;
        if (frontier.Count > 0)
        {
            return new HudLine(loc.Format("frontier.enemies", frontier.Count), UiPalette.Bad);
        }

        double seconds = Math.Max(0, frontier.NextWaveTick - sim.TickCount) / Simulation.TicksPerSecond;
        return new HudLine(loc.Format("frontier.calm", DurationFormat.Human(seconds)), UiPalette.TextDim);
    }

    /// <summary>Vybavenost nástroji — až když hráč nějaké nástroje má.</summary>
    public static HudLine Tools(GameContent content, Localization loc, Simulation sim)
    {
        var tools = content.Gameplay.Tools;
        if (!tools.IsEnabled || !sim.IsResourceKnown(tools.ResourceIndex))
        {
            return HudLine.Hidden;
        }

        double coverage = sim.ToolCoverage;
        return new HudLine(
            loc.Format("hud.tools", (int)Math.Round(coverage * 100)),
            coverage >= 0.75 ? UiPalette.Good : coverage >= 0.35 ? UiPalette.TextBright : UiPalette.Text);
    }

    /// <summary>Znečištění — teprve až se něco kazí; čistý vzduch není o čem mluvit.</summary>
    public static HudLine Pollution(Localization loc, Simulation sim)
    {
        double severity = sim.AirPollutionSeverity;
        if (!sim.PollutionEnabled || severity < 0.01)
        {
            return HudLine.Hidden;
        }

        return new HudLine(
            loc.Format("hud.pollution", (int)Math.Round(severity * 100)),
            severity >= 0.6 ? UiPalette.Bad : severity >= 0.3 ? UiPalette.TextBright : UiPalette.Text);
    }

    /// <summary>Spokojenost: barva nese stav, bublina rozpad na sčítance.</summary>
    public static HudLine Happiness(GameContent content, Localization loc, Simulation sim)
    {
        if (!content.Gameplay.Happiness.IsEnabled)
        {
            return HudLine.Hidden;
        }

        double happiness = sim.Happiness;
        return new HudLine(
            loc.Format("hud.happiness", (int)Math.Round(happiness * 100)),
            happiness >= 0.75 ? UiPalette.Good : happiness >= 0.45 ? UiPalette.TextBright : UiPalette.Bad,
            HappinessBreakdown(loc, sim));
    }

    /// <summary>
    /// Spokojenost rozepsaná na sčítance („Základ 60 · služby +25 · přelidnění −12").
    /// Vláda, smog a sítě se zmíní, jen když něco dělají; nedostatek služeb
    /// řekne, jestli chybí dosah, nebo údržba — to jsou dvě různé rady.
    /// </summary>
    public static string HappinessBreakdown(Localization loc, Simulation sim)
    {
        var parts = sim.HappinessParts;
        string text = loc.Format("hud.happinessParts",
            Points(parts.Base), Points(parts.Services), Points(parts.Crowding));

        if (Math.Abs(parts.Government) > 0.0005)
        {
            text += loc.Format("hud.happinessGovernment", Points(parts.Government));
        }

        if (Math.Abs(parts.Pollution) > 0.0005)
        {
            text += loc.Format("hud.happinessPollution", Points(parts.Pollution));
        }

        if (Math.Abs(parts.Networks) > 0.0005)
        {
            text += loc.Format("hud.happinessNetworks", Points(parts.Networks));
        }

        int unpaid = (int)Math.Round((parts.ServiceReach - parts.ServiceCoverage) * 100);
        int outOfReach = (int)Math.Round((1.0 - parts.ServiceReach) * 100);
        if (unpaid >= 5)
        {
            text += loc.Format("hud.happinessUnpaid", unpaid);
        }

        if (outOfReach >= 5)
        {
            text += loc.Format("hud.happinessOutOfReach", outOfReach);
        }

        return text;
    }

    /// <summary>Položka spokojenosti jako body se znaménkem (0.25 → „+25").</summary>
    public static string Points(double value)
    {
        int points = (int)Math.Round(value * 100);
        return points > 0 ? $"+{points}" : points.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Rozvodná síť — až když má město spotřebiče; červená = nedostatek.</summary>
    public static HudLine Power(Localization loc, Simulation sim)
    {
        if (sim.TotalPowerDemand <= 0)
        {
            return HudLine.Hidden;
        }

        return new HudLine(
            loc.Format("hud.power", sim.TotalPowerSupply, sim.TotalPowerDemand),
            sim.TotalPowerSupply < sim.TotalPowerDemand ? UiPalette.Bad : UiPalette.Accent);
    }

    /// <summary>„Den 12, 14:30".</summary>
    public static HudLine Day(Localization loc, Simulation sim)
    {
        double hours = sim.TimeOfDay01 * 24.0;
        return new HudLine(
            loc.Format("hud.day", sim.DayNumber, (int)hours, (int)((hours - (int)hours) * 60)),
            UiPalette.Accent);
    }

    /// <summary>Cedulka pískoviště — pořád vidět, ať hráč ví, proč se neodemykají achievementy.</summary>
    public static HudLine Sandbox(Localization loc, Simulation sim) =>
        sim.Sandbox ? new HudLine(loc["hud.sandbox"], UiPalette.Warn, loc["tip.sandbox"]) : HudLine.Hidden;

    /// <summary>
    /// Tlačítko zakázek: kolik jich visí a kolik jde odevzdat. Zelená je celé
    /// to „pojď se podívat" — hráč nemusí nic otevírat.
    /// </summary>
    public static HudLine Contracts(Localization loc, Simulation sim)
    {
        if (!sim.ContractsEnabled)
        {
            return HudLine.Hidden;
        }

        int offers = 0;
        int ready = 0;
        for (int slot = 0; slot < sim.ContractSlots.Length; slot++)
        {
            if (!sim.ContractSlots[slot].IsActive)
            {
                continue;
            }

            offers++;
            if (sim.CanFulfilContract(slot))
            {
                ready++;
            }
        }

        return ready > 0
            ? new HudLine($"{loc["hud.contracts"]} {ready}/{offers} ✓", UiPalette.Good)
            : new HudLine($"{loc["hud.contracts"]} {offers}", UiPalette.TextBright);
    }

    /// <summary>
    /// Slavnost: jde ji spustit? Bublina nese odpočet (do tlačítka s ikonou
    /// se číslo nevejde).
    /// </summary>
    public static (bool Enabled, string Tooltip) Festival(Localization loc, Simulation sim)
    {
        if (sim.IsBoostActive)
        {
            return (false, loc.Format("hud.festivalActive", (int)Math.Ceiling(sim.BoostSecondsRemaining)));
        }

        if (!sim.CanStartBoost)
        {
            return (false, loc.Format("hud.festivalCooldown", (int)Math.Ceiling(sim.BoostCooldownSecondsRemaining)));
        }

        return (true, loc["hud.festival"]);
    }

    /// <summary>Barva oznámení podle druhu (toast, oslava).</summary>
    public static Rgba NotificationColor(NotificationKind kind) => kind switch
    {
        NotificationKind.QuestCompleted => UiPalette.Good,
        NotificationKind.ContractReady => UiPalette.Good,
        NotificationKind.AchievementUnlocked => UiPalette.TextBright,
        NotificationKind.Ascended => UiPalette.Accent,
        NotificationKind.BuildingMilestone => UiPalette.TextBright,
        NotificationKind.BuildingMerged => UiPalette.Text,
        NotificationKind.GovernorStuck => UiPalette.Warn,
        _ => UiPalette.Accent,
    };
}
