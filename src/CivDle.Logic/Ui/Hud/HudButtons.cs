using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Ui.Hud;

/// <summary>Odbočka z HUD do obrazovky nebo pohledu (pravý blok tlačítek).</summary>
public enum HudScreenButton
{
    Speed,
    Home,
    Bottlenecks,
    Network,
    Subsea,
    Settlements,
    Quests,
    Contracts,
    Governor,
    Frontier,
    Tech,
    Ascend,
    GrandWork,
    Legacy,
    Orbit,
    Galaxy,
    Figures,
    Doctrines,
    Stats,
    Carillon,
    Chains,
    ChroniclePage,
    Achievements,
    Leaderboards,
    Election,
    Chronicle,
}

/// <summary>Koš odboček — podle otázky, kterou si hráč zrovna klade.</summary>
public enum HudSection
{
    /// <summary>Co teď vidím na mapě.</summary>
    View,

    /// <summary>Co město zrovna chce.</summary>
    City,

    /// <summary>Kam se posouvám.</summary>
    Progress,

    /// <summary>Co už se stalo.</summary>
    Records,
}

/// <summary>Nástroj v dolní liště (mění mapu).</summary>
public enum HudToolButton
{
    Build,
    Plant,
    Road,
    Templates,
    Merge,
    Zones,
    Faith,
    Terraform,
    Festival,
}

/// <summary>
/// Která tlačítka HUD právě patří na obrazovku — převod podmínek
/// z <c>BuildScreenButtons</c> a <c>BuildToolButtons</c> MonoGame verze.
///
/// <para>Každá funkce se objeví, teprve až si ji hráč odemkne
/// (<c>features.json</c>) nebo až má smysl (orbita s kosmodromem, zvonohra,
/// až nějaká stojí). Tlačítko na obrazovku, ze které se nedá nic udělat, by
/// jen slibovalo mechaniku, na kterou hráč nemá jak dosáhnout. Kdy se sada
/// mění, hlídá <see cref="HudLayout"/>.</para>
/// </summary>
public static class HudButtons
{
    /// <summary>
    /// Odbočky v pořadí, ve kterém je HUD skládá, i s košem — seřazené podle
    /// koše (stabilně: uvnitř koše pořadí přidání). HUD dává nadpis koše
    /// pokaždé, když se koš změní; dřív se koše prolínaly (Výzkum mezi
    /// Úkoly a Guvernérem) a na koloniích se nadpisy Město a Pokrok opakovaly.
    /// </summary>
    public static List<(HudSection Section, HudScreenButton Button)> ScreenButtons(
        GameContent content, Simulation sim, bool galaxyOpen)
    {
        // Rychlost hry a „zpět do města" mají vlastní místo (panel rychlosti pod
        // kartou města, tlačítko u minimapy); achievementy jsou v menu - v HUD
        // jen přidávaly ikonu navíc.
        var result = new List<(HudSection, HudScreenButton)>
        {
            (HudSection.View, HudScreenButton.Bottlenecks),
        };

        if (OverlayNetworks.Count(content) > 0)
        {
            result.Add((HudSection.View, HudScreenButton.Network));
        }

        if (sim.Subsea.IsEnabled)
        {
            result.Add((HudSection.View, HudScreenButton.Subsea));
        }

        if (sim.IsFeatureUnlocked("settlements"))
        {
            result.Add((HudSection.City, HudScreenButton.Settlements));
        }

        result.Add((HudSection.City, HudScreenButton.Quests));
        if (sim.ContractsEnabled)
        {
            result.Add((HudSection.City, HudScreenButton.Contracts));
        }

        if (content.Techs.Count > 0 && sim.IsFeatureUnlocked("research"))
        {
            result.Add((HudSection.Progress, HudScreenButton.Tech));
        }

        if (content.Policies.Count > 0 && sim.IsFeatureUnlocked("governor"))
        {
            result.Add((HudSection.City, HudScreenButton.Governor));
        }

        if (sim.IsFeatureUnlocked("ascend"))
        {
            result.Add((HudSection.Progress, HudScreenButton.Ascend));
        }

        if (sim.GrandWorkAvailable)
        {
            result.Add((HudSection.Progress, HudScreenButton.GrandWork));
        }

        if (sim.FrontierDefense)
        {
            result.Add((HudSection.City, HudScreenButton.Frontier));
        }

        if (sim.HasLaunchSite)
        {
            result.Add((HudSection.Records, HudScreenButton.Orbit));
        }

        if (galaxyOpen)
        {
            result.Add((HudSection.Records, HudScreenButton.Galaxy));
        }

        if (sim.Figures.Remembered.Count > 0)
        {
            result.Add((HudSection.Records, HudScreenButton.Figures));
        }

        if (content.Doctrines.IsEnabled && (sim.PrestigePoints > 0 || sim.Doctrine is not null))
        {
            result.Add((HudSection.Records, HudScreenButton.Doctrines));
        }

        if (sim.LegacyAvailable)
        {
            result.Add((HudSection.Progress, HudScreenButton.Legacy));
        }

        if (sim.HistoryEnabled)
        {
            result.Add((HudSection.Records, HudScreenButton.Stats));
        }

        if (sim.HasCarillon)
        {
            result.Add((HudSection.Records, HudScreenButton.Carillon));
        }

        result.Add((HudSection.Records, HudScreenButton.Chains));
        if (sim.HistoryEnabled && content.Chronicle.IsEnabled)
        {
            result.Add((HudSection.Records, HudScreenButton.ChroniclePage));
        }

        // Žebříčky zůstávají i v demu - zamčené, ne skryté.
        result.Add((HudSection.Records, HudScreenButton.Leaderboards));
        if (sim.IsFeatureUnlocked("elections") && content.Elections.IsEnabled)
        {
            result.Add((HudSection.Records, HudScreenButton.Election));
        }

        result.Add((HudSection.Records, HudScreenButton.Chronicle));
        return result.OrderBy(entry => entry.Item1).ToList();
    }

    /// <summary>Nástroje dolní lišty v pořadí, ve kterém je HUD skládá.</summary>
    public static List<HudToolButton> ToolButtons(GameContent content, Simulation sim)
    {
        var result = new List<HudToolButton> { HudToolButton.Build };
        if (sim.IsFeatureUnlocked("plant"))
        {
            result.Add(HudToolButton.Plant);
        }

        if (sim.IsFeatureUnlocked("roads"))
        {
            result.Add(HudToolButton.Road);
        }

        if (sim.IsFeatureUnlocked("templates"))
        {
            result.Add(HudToolButton.Templates);
        }

        if (sim.IsFeatureUnlocked("merge"))
        {
            result.Add(HudToolButton.Merge);
        }

        if (sim.IsFeatureUnlocked("zones") && content.ZoneTypes.Count > 0)
        {
            result.Add(HudToolButton.Zones);
        }

        if (sim.FaithEnabled)
        {
            result.Add(HudToolButton.Faith);
        }

        if (UnlockedTerraformActions(content, sim).Count > 0)
        {
            result.Add(HudToolButton.Terraform);
        }

        if (sim.IsFeatureUnlocked("festival"))
        {
            result.Add(HudToolButton.Festival);
        }

        return result;
    }

    /// <summary>Druhy, které jde zasadit teď. Zamčené se v nabídce neukazují.</summary>
    public static List<int> UnlockedPlantSpecies(GameContent content, Simulation sim)
    {
        var unlocked = new List<int>();
        var species = content.Gameplay.Planting.Species;
        for (int i = 0; i < species.Count; i++)
        {
            if (sim.IsPlantSpeciesUnlocked(i))
            {
                unlocked.Add(i);
            }
        }

        return unlocked;
    }

    /// <summary>
    /// Zásahy do krajiny, které už hráč vyzkoumal. Nevyzkoumaný se nenabízí —
    /// tlačítko, které jen řekne ne, je horší než žádné.
    /// </summary>
    public static List<int> UnlockedTerraformActions(GameContent content, Simulation sim)
    {
        var unlocked = new List<int>();
        if (!sim.IsFeatureUnlocked("terraform"))
        {
            return unlocked;
        }

        for (int a = 0; a < content.Terraform.Count; a++)
        {
            if (sim.CanTerraform(a, 0, 0) != PlacementResult.NotUnlocked)
            {
                unlocked.Add(a);
            }
        }

        return unlocked;
    }
}

/// <summary>
/// Čísla na ikonách HUD: kolik věcí čeká. Ukazuje se to, co jde <b>udělat
/// teď</b> — ne kolik toho ve hře existuje (převod <c>RefreshBadges</c>).
/// </summary>
public static class HudBadges
{
    /// <summary>
    /// Kolik úkolů ještě zbývá. Úkoly se dokončují samy, nemají co
    /// „vyzvednout" — užitečné číslo je „kolik je toho před tebou".
    /// </summary>
    public static int RemainingQuests(GameContent content, Simulation sim)
    {
        int remaining = 0;
        for (int i = 0; i < content.Quests.Count; i++)
        {
            if (!sim.IsQuestCompleted(i))
            {
                remaining++;
            }
        }

        return remaining;
    }

    /// <summary>Kolik zakázek jde právě teď odevzdat.</summary>
    public static int ReadyContracts(Simulation sim)
    {
        if (!sim.ContractsEnabled)
        {
            return 0;
        }

        int ready = 0;
        for (int slot = 0; slot < sim.ContractSlots.Length; slot++)
        {
            if (sim.CanFulfilContract(slot))
            {
                ready++;
            }
        }

        return ready;
    }

    /// <summary>Kolik technologií si hráč může koupit hned teď.</summary>
    public static int AffordableTechs(GameContent content, Simulation sim)
    {
        int available = 0;
        for (int i = 0; i < content.Techs.Count; i++)
        {
            if (sim.CanResearch(i) == PlacementResult.Ok)
            {
                available++;
            }
        }

        return available;
    }

    /// <summary>Teď se dá volit (jedna tečka, ne počet).</summary>
    public static int ElectionDot(Simulation sim) => sim.ElectionTerm >= 0 ? 0 : 1;
}

/// <summary>
/// Sítě, které jde ukázat překryvem: proud (když je zapnutý) a sítě světa
/// (voda, teplo, vztlak). Převod <c>OverlayNetworks</c>, <c>TogglePower</c>,
/// <c>NetworkOf</c> a <c>OverlayTitle</c>.
/// </summary>
public static class OverlayNetworks
{
    /// <summary>Je síť na tomhle světě zapnutá?</summary>
    public static bool IsEnabled(GameContent content, int network) =>
        network == NetworkCatalog.PowerIndex
            ? content.Gameplay.Power.IsEnabled
            : network >= 0 && network < content.Networks.Count && content.Networks[network].IsEnabled;

    /// <summary>Kolik sítí jde ukázat.</summary>
    public static int Count(GameContent content)
    {
        int count = 0;
        for (int n = 0; n < content.Networks.Count; n++)
        {
            if (IsEnabled(content, n))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Další stav překryvu po stisku: vypnuto → první síť → další → … →
    /// vypnuto. Svět s jedinou sítí se chová jako dřív (zapnout, vypnout).
    /// Vrací index sítě, −1 = vypnuto.
    /// </summary>
    public static int Next(GameContent content, int current)
    {
        bool passedCurrent = current < 0;
        for (int n = 0; n < content.Networks.Count; n++)
        {
            if (!IsEnabled(content, n))
            {
                continue;
            }

            if (passedCurrent)
            {
                return n;
            }

            if (n == current)
            {
                passedCurrent = true;
            }
        }

        // Za poslední sítí (i za neznámou sítí) je vypnuto.
        return -1;
    }

    /// <summary>Síť, na které budova závisí nejvíc (překryv při výběru ve stavebním menu); −1 = žádná.</summary>
    public static int NetworkOf(GameContent content, BuildingDef def)
    {
        foreach (var use in def.Networks)
        {
            if (IsEnabled(content, use.NetworkIndex))
            {
                return use.NetworkIndex;
            }
        }

        return (def.PowerSupply > 0 || def.PowerDemand > 0) && IsEnabled(content, NetworkCatalog.PowerIndex)
            ? NetworkCatalog.PowerIndex
            : -1;
    }

    /// <summary>Titulek legendy: „Pokrytí proudem", nebo jméno sítě světa.</summary>
    public static string Title(GameContent content, Localization loc, int network) =>
        network == NetworkCatalog.PowerIndex
            ? loc["hud.powerOverlay"]
            : loc.Format("hud.networkOverlay.of", loc[content.Networks[network].NameKey]);
}
