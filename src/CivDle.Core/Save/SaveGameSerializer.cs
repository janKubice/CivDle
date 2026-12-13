using System.IO.Compression;
using System.Text;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.Core.Save;

/// <summary>
/// Binární (de)serializace uložené hry — vlastní writer dle tech-stack.md
/// („plná kontrola, žádný balast"), verzovaná hlavička od prvního savu.
///
/// Definice se ukládají přes STABILNÍ STRING ID, ne přes runtime indexy —
/// přeuspořádání datových souborů (modding, patch) save nerozbije; smazané ID
/// je jasná chyba při načtení. Na nekonečné mapě se terén NEUKLÁDÁ: je to čistá
/// funkce (seed + preset), takže při načtení se přesně zrekonstruuje. Ukládají
/// se jen řídká data — budovy a síť cest.
///
/// <para><b>Od verze 14 je tělo savu SEKČNÍ.</b> Každá část nese svůj název a délku,
/// takže čtečka umí přeskočit sekci, kterou nezná, a chybějící sekci nechat na
/// výchozí hodnotě. Do verze 13 byl formát lineární — každá nová mechanika tak
/// znehodnotila rozehranou hru, což je u idle hry hraté týdny to nejhorší, co
/// se může stát. Starší savy (v12, v13) proto pořád umíme přečíst starou cestou;
/// nové už nikdy „nevyprší".</para>
/// </summary>
public sealed class SaveGameSerializer
{
    private const string Magic = "CIVD";

    /// <summary>
    /// Verze formátu. v6: + úkoly. v7: + skrýše. v8: + zasazené uzly. v9: + zóny.
    /// v10: + politiky. v11: + guvernér. v12: + známé suroviny. v13: + zásahy do světa.
    /// <b>v14: sekční formát</b> — od téhle verze se čísluje jen kvůli přehledu,
    /// přidání sekce už kompatibilitu neruší. v15: + ID výzvy v hlavičce (svět
    /// výzvy se skládá jinak — zatopení, jeden biom — a čtečka to musí vědět
    /// dřív, než postaví terén). v16: + pravidla světa mimo výzvu (Nová hra+).
    /// v17: + ID světa galaxie v hlavičce (kolonie má vlastní obsah i terén
    /// a čtečka musí vědět, který, dřív než cokoli postaví) a sekce „galaxy".
    /// </summary>
    public const int FormatVersion = 17;

    /// <summary>První verze s ID světa v hlavičce.</summary>
    private const int FirstWorldIdHeaderVersion = 17;

    /// <summary>
    /// Galaxie: ostatní světy (snímky a souhrny), hodiny, loď. Jen v hlavním
    /// savu — snímek světa ji v sobě nemá. Na rozdíl od ostatních sekcí se
    /// vadná galaxie <b>nepřeskakuje</b>: načíst hru bez kolonií a při příštím
    /// uložení je přepsat by byla ztráta, kterou nic nevrátí.
    /// </summary>
    private const string SectionGalaxy = "galaxy";

    /// <summary>První verze s ID výzvy v hlavičce.</summary>
    private const int FirstScenarioHeaderVersion = 15;

    /// <summary>První verze s pravidly světa (Nová hra+) v hlavičce.</summary>
    private const int FirstWorldRulesHeaderVersion = 16;

    /// <summary>První verze se sekčním tělem (starší se čtou lineárně).</summary>
    private const int FirstSectionedVersion = 14;

    /// <summary>Nejstarší verze, jejíž rozvržení ještě umíme přečíst.</summary>
    private const int OldestReadableVersion = 12;

    // Názvy sekcí. Jsou součástí formátu — nikdy nepřejmenovávat, jen přidávat.
    private const string SectionCore = "core";
    private const string SectionResources = "resources";
    private const string SectionBuildings = "buildings";
    private const string SectionRoads = "roads";
    private const string SectionTech = "tech";
    private const string SectionPrestige = "prestige";
    private const string SectionQuests = "quests";

    /// <summary>Velké dílo. Vlastní sekce: starý sav ji nemá a dílo prostě začne od nuly.</summary>
    private const string SectionGrandWork = "grandwork";

    /// <summary>Odkaz (druhá prestižní vrstva). Vlastní sekce ze stejného důvodu.</summary>
    private const string SectionLegacy = "legacy";
    private const string SectionDiscoveries = "discoveries";
    private const string SectionPlanted = "planted";
    private const string SectionZones = "zones";
    private const string SectionPolicies = "policies";
    private const string SectionGovernor = "governor";
    private const string SectionKnownResources = "known";
    private const string SectionHarvested = "harvested";
    private const string SectionWorldChanges = "world";
    private const string SectionTutorial = "tutorial";
    private const string SectionChallenges = "challenges";
    private const string SectionElection = "election";
    private const string SectionMilestones = "milestones";
    private const string SectionConstruction = "construction";
    private const string SectionNodes = "nodes";
    private const string SectionFog = "fog";
    private const string SectionFaith = "faith";
    private const string SectionNpcCities = "npccities";
    private const string SectionPollution = "pollution";
    private const string SectionContracts = "contracts";
    private const string SectionCitizens = "citizens";
    private const string SectionRuns = "runs";
    private const string SectionHistory = "history";

    /// <summary>
    /// Úrovně opakovatelných technologií. Vlastní sekce schválně: sekce „tech"
    /// zůstává seznamem ID přesně jako dřív, takže starší sav se načte a všechny
    /// jeho technologie prostě mají úroveň 1.
    /// </summary>
    private const string SectionTechLevels = "techlevels";

    /// <summary>
    /// Režim hry (zatím jen pískoviště). Vlastní sekce, ne bit v „core":
    /// starší savy ji prostě nemají a načtou se jako normální hra, což je
    /// přesně to, co chceme — žádná migrace, žádná verze navíc.
    /// </summary>
    private const string SectionMode = "mode";

    /// <summary>
    /// Družice na oběžné dráze. Vlastní sekce: starší save ji nemá a načte se
    /// s prázdnou dráhou, což je přesně stav před tím, než orbita existovala.
    /// </summary>
    private const string SectionOrbit = "orbit";

    /// <summary>
    /// Stav volitelné obrany: která vlna je na řadě a kdo je zrovna na mapě.
    /// Útočníci se ukládají schválně — dopočítat je z rozvrhu by znamenalo, že
    /// se uložením a načtením dá rozběhnutá vlna zrušit.
    /// </summary>
    private const string SectionFrontier = "frontier";

    /// <summary>
    /// Významné osobnosti: kdo žije (a od kdy) a na koho už město vzpomíná.
    ///
    /// <para>Ukládá se i seznam mrtvých — bez něj by se po načtení narodili
    /// znovu na tomtéž milníku a hráč by měl jednoho člověka třikrát.</para>
    /// </summary>
    private const string SectionFigures = "figures";

    /// <summary>
    /// Melodie zvonohry — osm čísel. Vlastní sekce, protože je to jediná věc
    /// v savu, kterou hráč složil sám: starší sav ji nemá a načte se s výchozí
    /// melodií z dat, ne s tichem.
    /// </summary>
    private const string SectionCarillon = "carillon";

    /// <summary>
    /// Běžící scénář: který a jak dopadl.
    ///
    /// <para>Ukládá se i výsledek. Bez něj by se po načtení dohrané hry
    /// scénář rozběhl znovu a hráč by mohl prohru „vyzkoušet znovu" prostým
    /// načtením — přesně to, co dělá zadání bezcenným.</para>
    /// </summary>
    private const string SectionScenario = "scenario";
    private const string SectionProjects = "projects";

    /// <summary>
    /// Místo přistání kolonie. Vlastní sekce: Domovina ji nemá a načte se
    /// jako svět, který nepřistával — přesně to, čím je.
    /// </summary>
    private const string SectionLanding = "landing";

    /// <summary>Přírodní jevy světa: rozběhnutá bouře, statistika a zasypané budovy.</summary>
    private const string SectionHazards = "hazards";
    private const string SectionDistrictStyles = "districtStyles";

    /// <summary>
    /// Anomálie: které už hráč vybral, co je na cestě a jaké relikvie přivezl.
    ///
    /// <para>Pozice anomálií se <b>neukládají</b> — dopočítají se ze seedu.
    /// Ukládá se jen to, co hráč udělal, takže save neroste s tím, kam odjel
    /// kamerou.</para>
    /// </summary>
    private const string SectionExpedition = "expedition";

    /// <summary>
    /// Zvolená doktrína a koupené uzly.
    ///
    /// <para>Doktrína jménem, uzly taky — pořadí v datech se mezi verzemi
    /// změní a hráč by se probudil s jinou cestou, než jakou si vybral.</para>
    /// </summary>
    private const string SectionDoctrine = "doctrine";

    /// <summary>
    /// Vlastní plány jednotlivých sídel („město A těžba, město B zemědělství").
    ///
    /// <para>Vlastní sekce, ne dodatek k plánu guvernéra: sídel může být
    /// desítky a starší save žádné nemá — načte se tedy tak, že všechna jedou
    /// podle říšského plánu, což je přesně stav před tím, než plán na sídlo
    /// existoval.</para>
    /// </summary>
    private const string SectionSettlementPlans = "settlementplans";

    /// <summary>
    /// Klády na řekách.
    ///
    /// <para>Ukládají se, i když jsou to jen kulisy s užitkem: kláda nese
    /// surovinu, kterou hráč <b>zaplatil</b> ze skladu. Kdyby se neuložila,
    /// dalo by se uložením a načtením dřevo tiše ztrácet.</para>
    /// </summary>
    private const string SectionRafts = "rafts";

    /// <summary>
    /// Materiál, na který guvernér šetří (<see cref="ConstructionClaim"/>).
    ///
    /// <para>Ukládá se, protože o něm rozhoduje výroba v každém tiku: načtená hra
    /// bez rezervy by pár sekund řezala dřevo, které původní hra držela na dům,
    /// a rozešla by se s ní. Starší save sekci nemá = na nic se nešetří.</para>
    /// </summary>
    private const string SectionGovernorClaim = "governorclaim";

    /// <summary>
    /// Evidence toků (vyhlazené rychlosti). Dřív do savu nepatřila — byla to jen
    /// informace pro hráče. Teď se podle ní rozhoduje guvernér („teče dřevo?"),
    /// takže bez ní by se načtená hra rozešla s tou, která běžela dál. Starší
    /// save sekci nemá a začne s prázdnou evidencí.
    /// </summary>
    private const string SectionLedger = "ledger";

    /// <summary>
    /// Běžící dozvuky voleb z událostí (<see cref="EventEffects"/>). Zbývající
    /// čas se ukládá relativně, ne jako tik konce: efekt pak po načtení doběhne
    /// přesně tolik, kolik mu zbývalo. Starší save sekci nemá = nic neběží.
    /// </summary>
    private const string SectionEventEffects = "eventeffects";

    /// <summary>
    /// Ladicí stav z cheat menu: posun kalendáře a zvětšení skladů. Zapisuje se
    /// jen když je co zapsat a hned za jádro — před suroviny, aby se velké
    /// zásoby z cheatu při načítání neořízly na běžné sklady.
    /// </summary>
    private const string SectionDebug = "debug";

    /// <summary>Zapíše hru do streamu (hlavička nekomprimovaná, tělo gzip a sekční).</summary>
    /// <param name="stream">Kam psát.</param>
    /// <param name="simulation">Aktivní svět (tělo savu).</param>
    /// <param name="metadata">Seed, velikost a předvolba aktivního světa, čas uložení.</param>
    /// <param name="galaxy">Stav galaxie; <c>null</c> = snímek jednoho světa bez galaxie.</param>
    public void Write(Stream stream, Simulation simulation, SaveMetadata metadata, GalaxyState? galaxy = null)
    {
        using var header = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        header.Write(Encoding.ASCII.GetBytes(Magic));
        header.Write(FormatVersion);
        header.Flush();

        using var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
        using var writer = new BinaryWriter(gzip, Encoding.UTF8);

        // Metadata leží před sekcemi: bez seedu a presetu nejde postavit terén,
        // takže je čtečka potřebuje dřív, než začne sekce vůbec procházet.
        writer.Write(metadata.SavedAtUtc.Ticks);
        writer.Write(metadata.Seed);
        writer.Write(metadata.SizeId);
        writer.Write(metadata.PresetId);
        writer.Write(simulation.Content.World.Id); // v17: který svět galaxie — před vším, co potřebuje obsah
        writer.Write(simulation.Scenario?.Id ?? string.Empty);
        WriteWorldRules(writer, simulation);

        WriteSection(writer, SectionCore, w =>
        {
            w.Write(simulation.TickCount);
            w.Write(simulation.Population);
        });
        if (simulation.DebugDayShift > 0 || simulation.DebugStorageMult > 1.0)
        {
            WriteSection(writer, SectionDebug, w =>
            {
                w.Write(simulation.DebugDayShift);
                w.Write(simulation.DebugStorageMult);
            });
        }

        WriteSection(writer, SectionResources, w => WriteResources(w, simulation));
        WriteSection(writer, SectionBuildings, w => WriteBuildings(w, simulation));
        WriteSection(writer, SectionRoads, w => WriteRoads(w, simulation));
        WriteSection(writer, SectionTech, w => WriteTech(w, simulation));
        WriteSection(writer, SectionPrestige, w => WritePrestige(w, simulation));
        WriteSection(writer, SectionGrandWork, w => WriteGrandWork(w, simulation));
        WriteSection(writer, SectionLegacy, w => WriteLegacy(w, simulation));
        WriteSection(writer, SectionQuests, w => WriteQuests(w, simulation));
        WriteSection(writer, SectionDiscoveries, w => WriteDiscoveries(w, simulation));
        WriteSection(writer, SectionPlanted, w => WritePlanted(w, simulation));
        WriteSection(writer, SectionZones, w => WriteZones(w, simulation));
        WriteSection(writer, SectionPolicies, w => WritePolicies(w, simulation));
        WriteSection(writer, SectionGovernor, w =>
        {
            w.Write(simulation.AutoUpgradeLevelRaw);
            w.Write(simulation.AutoMergeRaw);
            w.Write(simulation.GovernorReserveRaw);

            // Plán se připojuje na konec téže sekce; starší save ho prostě
            // nemá a načte se s výchozím (= dosavadní chování).
            var plan = simulation.Plan;
            w.Write((int)plan.Focus);
            w.Write(plan.BlockedCategories.Count);
            foreach (string category in plan.BlockedCategories)
            {
                w.Write(category);
            }

            // Výběr výzkumu guvernérem přibyl až za plánem; starší save ho nemá.
            w.Write(plan.ChoosesResearch);
        });
        WriteSection(writer, SectionFog, w =>
        {
            var keys = simulation.Fog.ExploredKeys;
            w.Write(keys.Count);
            foreach (long key in keys)
            {
                w.Write(key);
            }
        });
        WriteSection(writer, SectionFaith, w => w.Write(simulation.PrayerCount));
        WriteSection(writer, SectionNpcCities, w =>
        {
            // Poloha měst se neukládá — plyne ze seedu. Do savu jde jen to,
            // co hráč změnil: vztah, obchody, cesta, pohlcení, zkáza.
            //
            // Záporné číslo na začátku je značka verze záznamu. Starší savy tu
            // mají rovnou počet (a ten je vždycky ≥ 0), takže se obě podoby
            // rozeznají bez hádání.
            var states = simulation.NpcStates;
            w.Write(NpcCityEntryVersion2);
            w.Write(states.Count);
            foreach (var pair in states)
            {
                w.Write(pair.Key);
                w.Write(pair.Value.Relation);
                w.Write(pair.Value.Trades);
                w.Write(pair.Value.RoadLinked);
                w.Write(pair.Value.Absorbed);
                w.Write(pair.Value.Destroyed);
            }
        });
        WriteSection(writer, SectionKnownResources, w => WriteKnownResources(w, simulation));
        WriteSection(writer, SectionHarvested, w => WriteHarvested(w, simulation));
        WriteSection(writer, SectionWorldChanges, w => WriteWorldChanges(w, simulation));
        WriteSection(writer, SectionTutorial, w => w.Write(simulation.TutorialStep));
        WriteSection(writer, SectionChallenges, w => WriteChallenges(w, simulation));
        WriteSection(writer, SectionMilestones, w => WriteMilestones(w, simulation));
        WriteSection(writer, SectionConstruction, w => WriteConstruction(w, simulation));
        WriteSection(writer, SectionNodes, w => WriteNodes(w, simulation));
        WriteSection(writer, SectionPollution, w => WritePollution(w, simulation));
        WriteSection(writer, SectionContracts, w => WriteContracts(w, simulation));
        WriteSection(writer, SectionCitizens, w => WriteCitizens(w, simulation));
        WriteSection(writer, SectionElection, w =>
        {
            w.Write(simulation.ElectionTerm);
            w.Write(simulation.ElectedCandidate);
        });

        // Vrchol běhu a nejlepší běh vůbec — bez nich by se bilance po Vzestupu
        // po restartu hry poměřovala s nulou.
        WriteSection(writer, SectionRuns, w =>
        {
            w.Write(simulation.PeakPopulation);
            w.Write(simulation.BestRunPopulation);
        });

        // Časosběr: bez něj by po restartu zmizel celý příběh běhu. Tělo savu
        // je gzip, takže si podobné snímky poradí samy.
        WriteSection(writer, SectionHistory, w => WriteHistory(w, simulation));

        WriteSection(writer, SectionTechLevels, w => WriteTechLevels(w, simulation));
        WriteSection(writer, SectionMode, w =>
        {
            w.Write(simulation.Sandbox);
            w.Write(simulation.FrontierDefense); // připojeno na konec: starší save to prostě nemá
        });
        WriteSection(writer, SectionFrontier, w =>
        {
            var frontier = simulation.Frontier;
            w.Write(frontier.NextWave);
            w.Write(frontier.Killed);
            w.Write(frontier.ReachedCity);

            var attackers = frontier.Attackers;
            w.Write(attackers.Length);
            for (int i = 0; i < attackers.Length; i++)
            {
                w.Write(attackers[i].X);
                w.Write(attackers[i].Y);
                w.Write(attackers[i].Health);
                w.Write(attackers[i].TypeIndex);
                w.Write(attackers[i].AttackCooldown);
            }

            // Poškození drží budovy, ale sekce budov je stará a měnit ji kvůli
            // volitelnému režimu by znamenalo nový formát pro všechny. Tady je
            // to pár čísel a starší save je prostě nemá.
            var buildings = simulation.Buildings;
            int damaged = 0;
            // Zaplavené příliv nepotřebuje: hladina je funkce času a po načtení
            // je příští kontrola (do sekundy) zaplaví znovu, se správnou příčinou.
            for (int i = 0; i < buildings.Length; i++)
            {
                if (buildings[i].DisabledTicks > 0 && buildings[i].DisabledCause != DisableCause.Flood)
                {
                    damaged++;
                }
            }

            w.Write(damaged);
            for (int i = 0; i < buildings.Length; i++)
            {
                if (buildings[i].DisabledTicks > 0 && buildings[i].DisabledCause != DisableCause.Flood)
                {
                    w.Write(i);
                    w.Write(buildings[i].DisabledTicks);
                }
            }
        });
        WriteSection(writer, SectionOrbit, w =>
        {
            // Ukládá se JEN kolik čeho je nahoře a co se staví. Poloha družice
            // na dráze je funkce tiku, takže ji není co ukládat a nemá se jak
            // rozejít s obrázkem.
            var counts = simulation.Orbit.CountsForSave();
            w.Write(counts.Count);
            for (int i = 0; i < counts.Count; i++)
            {
                w.Write(counts[i]);
            }

            w.Write(simulation.Orbit.UnderConstruction);
            w.Write(simulation.Orbit.TicksLeft);
        });

        WriteSection(writer, SectionFigures, w =>
        {
            var living = simulation.Figures.Living;
            w.Write(living.Count);
            for (int i = 0; i < living.Count; i++)
            {
                w.Write(living[i].FigureIndex);
                w.Write(living[i].BornTick);
            }

            var remembered = simulation.Figures.Remembered;
            w.Write(remembered.Count);
            for (int i = 0; i < remembered.Count; i++)
            {
                w.Write(remembered[i]);
            }
        });

        WriteSection(writer, SectionCarillon, w =>
        {
            var notes = simulation.Carillon.Notes;
            w.Write(notes.Count);
            for (int i = 0; i < notes.Count; i++)
            {
                w.Write(notes[i]);
            }
        });

        WriteSection(writer, SectionExpedition, w =>
        {
            var claimed = simulation.PointsOfInterest.ClaimedKeys.ToList();
            w.Write(claimed.Count);
            for (int i = 0; i < claimed.Count; i++)
            {
                w.Write(claimed[i]);
            }

            var target = simulation.ExpeditionTarget;
            w.Write(target.X);
            w.Write(target.Y);
            w.Write(simulation.ExpeditionRunning ? target.KindIndex : -1);
            w.Write(simulation.ExpeditionTicksLeft);

            var relics = simulation.Relics;
            w.Write(relics.Count);
            for (int i = 0; i < relics.Count; i++)
            {
                w.Write(relics[i]);
            }
        });

        if (simulation.Rafts.Count > 0)
        {
            WriteSection(writer, SectionRafts, w =>
            {
                var logs = simulation.Rafts.Logs.ToList();
                w.Write(logs.Count);
                for (int i = 0; i < logs.Count; i++)
                {
                    w.Write(logs[i].X);
                    w.Write(logs[i].Y);
                    w.Write(logs[i].ResourceIndex);
                    w.Write(logs[i].Amount);
                    w.Write(logs[i].TicksLeft);
                }
            });
        }

        if (simulation.Claim.IsActive)
        {
            WriteSection(writer, SectionGovernorClaim, w => WriteClaim(w, simulation));
        }

        WriteSection(writer, SectionLedger, w => WriteLedger(w, simulation));

        if (simulation.EventEffects.Active.Count > 0)
        {
            WriteSection(writer, SectionEventEffects, w => WriteEventEffects(w, simulation));
        }

        if (simulation.SettlementPlans.Count > 0)
        {
            WriteSection(writer, SectionSettlementPlans, w =>
            {
                w.Write(simulation.SettlementPlans.Count);
                foreach (var (nameIndex, plan) in simulation.SettlementPlans)
                {
                    // Klíčem je index jména, ne pořadí sídla: sídla se
                    // přepočítávají ze zástavby a jejich index se mění pokaždé,
                    // když někde vyroste dům.
                    w.Write(nameIndex);
                    w.Write((int)plan.Focus);
                    w.Write(plan.BlockedCategories.Count);
                    foreach (string category in plan.BlockedCategories)
                    {
                        w.Write(category);
                    }
                }
            });
        }

        if (simulation.Doctrine is { } doctrine)
        {
            WriteSection(writer, SectionDoctrine, w =>
            {
                w.Write(doctrine.Id);

                var owned = new List<string>();
                for (int i = 0; i < doctrine.Nodes.Count; i++)
                {
                    if (simulation.IsDoctrineNodeOwned(i))
                    {
                        owned.Add(doctrine.Nodes[i].Id);
                    }
                }

                w.Write(owned.Count);
                for (int i = 0; i < owned.Count; i++)
                {
                    w.Write(owned[i]);
                }
            });
        }

        if (simulation.InScenario)
        {
            WriteSection(writer, SectionScenario, w =>
            {
                // Jménem, ne indexem: pořadí v datech se mezi verzemi změní
                // a hráč by se probudil v jiném scénáři, než ve kterém usnul.
                w.Write(simulation.Scenario!.Id);
                w.Write((int)simulation.ScenarioResult);
            });
        }

        // Až po budovách: vklad patří staveništi, které už musí stát.
        WriteSection(writer, SectionProjects, w => WriteProjects(w, simulation));
        WriteSection(writer, SectionDistrictStyles, w => WriteDistrictStyles(w, simulation));
        if (simulation.HasLanded)
        {
            WriteSection(writer, SectionLanding, w =>
            {
                w.Write(simulation.LandingX);
                w.Write(simulation.LandingY);
            });
        }

        // Až po sekci obrany: ta vrací odpočty vyřazených budov, tahle k nim
        // doplní, že je zasypal písek. Nese i počítadlo polárních nocí, takže
        // se píše i na světě s polární nocí bez jevů.
        if (simulation.Content.Hazards.Count > 0 || simulation.Content.Seasons.PolarNightIndex >= 0)
        {
            WriteSection(writer, SectionHazards, w => WriteHazards(w, simulation));
        }

        if (galaxy is not null)
        {
            WriteSection(writer, SectionGalaxy, w => GalaxyCodec.Write(w, galaxy));
        }
    }

    /// <summary>
    /// Projekty (stavby po stupních): otevření brány a vklady rozestavěných
    /// stupňů. Suroviny jménem — pořadí v datech se mezi verzemi mění.
    /// </summary>
    private static void WriteProjects(BinaryWriter writer, Simulation simulation)
    {
        writer.Write(simulation.GateOpenedAtTick);
        var resources = SimContent(simulation).Resources;
        var projects = simulation.ProjectInvestments().ToList();
        writer.Write(projects.Count);
        foreach (var (x, y, invested) in projects)
        {
            writer.Write(x);
            writer.Write(y);
            int nonZero = invested.Count(amount => amount > 0);
            writer.Write(nonZero);
            for (int r = 0; r < invested.Length; r++)
            {
                if (invested[r] > 0)
                {
                    writer.Write(resources[r].Id);
                    writer.Write(invested[r]);
                }
            }
        }
    }

    /// <summary>Styly čtvrtí jménem: druh čtvrti → styl.</summary>
    private static void WriteDistrictStyles(BinaryWriter writer, Simulation simulation)
    {
        var districts = SimContent(simulation).Districts;
        var chosen = new List<(string Type, string Style)>();
        for (int t = 0; t < districts.Types.Count; t++)
        {
            int style = simulation.DistrictStyleOf(t);
            if (style >= 0)
            {
                chosen.Add((districts.Types[t].Id, districts.Styles[style].Id));
            }
        }

        writer.Write(chosen.Count);
        foreach (var (type, style) in chosen)
        {
            writer.Write(type);
            writer.Write(style);
        }
    }

    private static void ReadDistrictStyles(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            string type = reader.ReadString();
            string style = reader.ReadString();
            int styleIndex = -1;
            for (int s = 0; s < content.Districts.Styles.Count; s++)
            {
                if (content.Districts.Styles[s].Id == style)
                {
                    styleIndex = s;
                }
            }

            if (content.Districts.Types.TryIndexOf(type, out int typeIndex) && styleIndex >= 0)
            {
                simulation.RestoreDistrictStyle(typeIndex, styleIndex);
            }
        }
    }

    private static void ReadProjects(BinaryReader reader, GameContent content, Simulation simulation)
    {
        simulation.RestoreGateOpened(reader.ReadInt64());
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            int entries = reader.ReadInt32();
            for (int e = 0; e < entries; e++)
            {
                string id = reader.ReadString();
                double amount = reader.ReadDouble();
                if (content.Resources.TryIndexOf(id, out int resource))
                {
                    simulation.RestoreProjectInvestment(x, y, resource, amount);
                }
            }
        }
    }

    /// <summary>
    /// Načte hru ze streamu nad obsahem Domoviny (nástroje, testy, starší savy).
    /// Save s kolonií jako aktivním světem touhle cestou nejde — potřebuje
    /// obsah galaxie (<see cref="Read(Stream, GalaxyContent)"/>).
    /// </summary>
    public (Simulation Simulation, SaveMetadata Metadata) Read(Stream stream, GameContent content)
    {
        var loaded = Read(stream, GalaxyContent.HomeOnly(content));
        return (loaded.Simulation, loaded.Metadata);
    }

    /// <summary>
    /// Načte hru ze streamu: aktivní svět (jeho obsah vybere podle ID světa
    /// v hlavičce) a stav galaxie, pokud ho save nese.
    /// </summary>
    public LoadedSave Read(Stream stream, GalaxyContent galaxyContent)
    {
        try
        {
            using var header = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            var magic = header.ReadBytes(4);
            if (magic.Length != 4 || Encoding.ASCII.GetString(magic) != Magic)
            {
                throw new SaveLoadException("Soubor není uložená hra CivDle (chybí hlavička).");
            }

            int version = header.ReadInt32();
            if (version > FormatVersion)
            {
                throw new SaveLoadException(
                    $"Save je z novější verze hry (formát {version}, tahle hra umí {FormatVersion}). Aktualizuj hru.");
            }

            if (version < OldestReadableVersion)
            {
                throw new SaveLoadException(
                    $"Save je z příliš staré verze hry (formát {version}, nejstarší čitelný je {OldestReadableVersion}).");
            }

            using var gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
            using var reader = new BinaryReader(gzip, Encoding.UTF8);

            var savedAt = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
            long seed = reader.ReadInt64();
            string sizeId = reader.ReadString();
            string presetId = reader.ReadString();
            var metadata = new SaveMetadata(seed, sizeId, presetId, savedAt);

            // Starší savy galaxii neznají — jsou to vždy Domovina.
            string worldId = version >= FirstWorldIdHeaderVersion ? reader.ReadString() : WorldScope.HomeId;
            GameContent content;
            try
            {
                content = galaxyContent.For(worldId);
            }
            catch (ContentLoadException ex)
            {
                throw new SaveLoadException($"Save patří světu '{worldId}', jehož data se nepodařilo načíst: {ex.Message}", ex);
            }

            string scenarioId = version >= FirstScenarioHeaderVersion ? reader.ReadString() : string.Empty;
            int scenarioIndex = scenarioId.Length > 0 ? content.Scenarios.IndexOf(scenarioId) : -1;
            var worldRules = version >= FirstWorldRulesHeaderVersion ? ReadWorldRules(reader, content) : WorldRules.None;

            // Terén se rekonstruuje z presetu + seedu — bit za bit stejný jako při
            // uložení. Svět výzvy skládá ScenarioWorld (přebitá čísla, zatopení,
            // jeden biom), stejně jako při startu.
            Simulation simulation;
            if (scenarioIndex >= 0)
            {
                var scenario = content.Scenarios[scenarioIndex];
                var scenarioContent = ScenarioWorld.ContentFor(content, scenario);
                simulation = new Simulation(scenarioContent, ScenarioWorld.TerrainFor(scenarioContent, scenario), seed);
            }
            else if (!worldRules.IsEmpty)
            {
                // Nová hra+: svět s pravidly se skládá stejně jako při založení.
                int presetIndex = IndexOfPreset(content, presetId);
                var ruledContent = ScenarioWorld.ContentFor(content, worldRules);
                simulation = new Simulation(ruledContent, ScenarioWorld.TerrainFor(ruledContent, presetIndex, worldRules, seed), seed);
                simulation.RestoreWorldRules(worldRules);
            }
            else
            {
                var preset = FindPreset(content, presetId);
                if (preset.Id != presetId)
                {
                    metadata = metadata with { PresetId = preset.Id }; // příští uložení zapíše správný terén
                }

                simulation = new Simulation(content, WorldTerrain.Create(content, preset, seed), seed);
            }

            byte[]? galaxyPayload = null;
            if (version >= FirstSectionedVersion)
            {
                galaxyPayload = ReadSections(reader, content, simulation);
            }
            else
            {
                ReadLegacyBody(reader, content, simulation, version);
            }

            simulation.FinalizeLoad(); // bonusy Vzestupu → přepočet bydlení/skladů + politik

            GalaxyState? galaxy = null;
            if (galaxyPayload is not null)
            {
                try
                {
                    using var galaxyReader = new BinaryReader(new MemoryStream(galaxyPayload), Encoding.UTF8);
                    galaxy = GalaxyCodec.Read(galaxyReader);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
                {
                    throw new SaveLoadException("Galaxie v savu je poškozená — načtení by přišlo o kolonie.", ex);
                }

                if (galaxy.ActiveWorldId != worldId)
                {
                    throw new SaveLoadException(
                        $"Save hlásí aktivní svět '{worldId}', galaxie '{galaxy.ActiveWorldId}' — soubor je poškozený.");
                }
            }

            return new LoadedSave(simulation, metadata, galaxy);
        }
        catch (SaveLoadException)
        {
            throw; // vlastní hlášky (verze, neznámá budova…) už jsou srozumitelné
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Jakákoli jiná výjimka odsud znamenala pád celé hry na tlačítku
            // „Pokračovat" — hráč přišel o partii kvůli chybě čtečky. Save je
            // vstup z disku a zachází se s ním jako se vstupem: nejhorší povolený
            // výsledek je hláška „soubor se nepovedlo načíst", ne pád.
            throw new SaveLoadException("Uložená hra je poškozená nebo neúplná.", ex);
        }
    }

    /// <summary>
    /// Zapíše jednu sekci: název, délka v bajtech, obsah. Obsah se nejdřív složí
    /// do paměti, protože gzip stream neumí zpětně doplnit délku — a bez délky by
    /// čtečka neznámou sekci nedokázala přeskočit.
    /// </summary>
    /// <summary>Dnešní sada výzev: den, indexy do fondu, výchozí metriky a splněnost.</summary>
    /// <summary>Dosažené milníky podle ID — přeskládání dat tak nezpůsobí opakovanou oslavu.</summary>
    private static void WriteMilestones(BinaryWriter writer, Simulation simulation)
    {
        var milestones = SimContent(simulation).Milestones;
        var reached = simulation.ReachedMilestoneIndices().ToList();
        writer.Write(reached.Count);
        foreach (int index in reached)
        {
            writer.Write(milestones[index].Id);
        }
    }

    private static void ReadMilestones(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 10_000, what: "milníků");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            for (int m = 0; m < content.Milestones.Count; m++)
            {
                if (content.Milestones[m].Id == id)
                {
                    simulation.RestoreMilestone(m);
                    break;
                }
            }

            // Smazaný milník v datech se prostě přeskočí.
        }
    }

    /// <summary>
    /// Odhalené čtverce mapy. Starší save sekci nemá — hráč pak uvidí jen okolí
    /// svých budov, což je pořád lepší než celá mapa odkrytá zadarmo.
    /// </summary>
    private static void ReadFog(BinaryReader reader, Simulation simulation)
    {
        int count = reader.ReadInt32();
        var keys = new List<long>(Math.Max(0, Math.Min(count, 1_000_000)));
        for (int i = 0; i < count; i++)
        {
            keys.Add(reader.ReadInt64());
        }

        simulation.Fog.Restore(keys);
    }

    /// <summary>Vztahy k cizím městům. Chybějící sekce = hráč zatím žádné nepotkal.</summary>
    /// <summary>Značka druhé podoby záznamu cizího města (přibyla zkáza).</summary>
    private const int NpcCityEntryVersion2 = -2;

    private static void ReadNpcCities(BinaryReader reader, Simulation simulation)
    {
        int first = reader.ReadInt32();
        bool hasDestroyed = first == NpcCityEntryVersion2;
        int count = hasDestroyed ? reader.ReadInt32() : first;

        for (int i = 0; i < count; i++)
        {
            long key = reader.ReadInt64();
            simulation.RestoreNpcState(key, new NpcCityState
            {
                Relation = reader.ReadInt32(),
                Trades = reader.ReadInt64(),
                RoadLinked = reader.ReadBoolean(),
                Absorbed = reader.ReadBoolean(),
                Destroyed = hasDestroyed && reader.ReadBoolean(),
            });
        }
    }

    private static void ReadGovernor(BinaryReader reader, Simulation simulation)
    {
        simulation.RestoreAutoUpgradeLevel(reader.ReadInt32());

        // Automatické slučování přibylo později — starší sekce ho nemá.
        if (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            simulation.RestoreAutoMerge(reader.ReadBoolean());
        }

        // Rezerva přibyla ještě později; starší save prostě žádnou nemá.
        if (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            simulation.RestoreGovernorReserve(reader.ReadDouble());
        }

        // Plán guvernéra přibyl jako poslední. Bez něj zůstane výchozí, tedy
        // přesně to chování, které rozehraná hra měla.
        if (reader.BaseStream.Position >= reader.BaseStream.Length)
        {
            return;
        }

        var focus = (GovernorFocus)reader.ReadInt32();
        int blockedCount = reader.ReadInt32();
        var blocked = new List<string>(Math.Max(0, blockedCount));
        for (int i = 0; i < blockedCount; i++)
        {
            blocked.Add(reader.ReadString());
        }

        bool choosesResearch = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
        simulation.RestorePlan(focus, blocked, choosesResearch);
    }

    private static void WriteChallenges(BinaryWriter writer, Simulation simulation)
    {
        var active = simulation.ActiveChallenges;
        writer.Write(simulation.ChallengeDay);
        writer.Write(active.Count);
        for (int i = 0; i < active.Count; i++)
        {
            writer.Write(active[i]);
            writer.Write(simulation.ChallengeBaselines[i]);
            writer.Write(simulation.ChallengeDoneFlags[i]);
        }
    }

    private static void ReadChallenges(BinaryReader reader, Simulation simulation)
    {
        string day = reader.ReadString();
        int count = reader.ReadInt32();
        var indices = new List<int>(count);
        var baselines = new List<long>(count);
        var done = new List<bool>(count);
        for (int i = 0; i < count; i++)
        {
            indices.Add(reader.ReadInt32());
            baselines.Add(reader.ReadInt64());
            done.Add(reader.ReadBoolean());
        }

        simulation.RestoreChallenges(day, indices, baselines, done);
    }

    private static void WriteSection(BinaryWriter writer, string name, Action<BinaryWriter> body)
    {
        var buffer = new MemoryStream();
        using (var sectionWriter = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            body(sectionWriter);
        }

        writer.Write(name);
        writer.Write((int)buffer.Length);
        writer.Write(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <summary>
    /// Dočte řetězec ve formátu <see cref="BinaryWriter.Write(string)"/>
    /// (délka 7bitově, pak UTF-8), jehož první bajt už je přečtený.
    /// </summary>
    private static string ReadStringAfter(BinaryReader reader, byte first)
    {
        int length = first & 0x7F;
        int shift = 7;
        byte current = first;
        while ((current & 0x80) != 0)
        {
            if (shift > 28)
            {
                throw new SaveLoadException("Poškozená hlavička sekce (neplatná délka jména).");
            }

            current = reader.ReadByte();
            length |= (current & 0x7F) << shift;
            shift += 7;
        }

        var bytes = reader.ReadBytes(length);
        if (bytes.Length != length)
        {
            throw new EndOfStreamException();
        }

        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// Projde sekce až do konce streamu. Neznámou sekci přeskočí (save z novější
    /// hry se stejným hlavním formátem), chybějící sekce prostě zůstane výchozí.
    /// </summary>
    /// <returns>Obsah sekce galaxie (čte ji volající, až je simulace hotová), nebo <c>null</c>.</returns>
    private static byte[]? ReadSections(BinaryReader reader, GameContent content, Simulation simulation)
    {
        byte[]? galaxy = null;
        while (true)
        {
            // Tělo je za GZipem — délku streamu neznáme. Řádný konec je, když
            // už nepřijde ani první bajt hlavičky; konec uprostřed hlavičky je
            // useknutý soubor (dřív se bral jako konec a hra se načetla bez
            // zbylých sekcí).
            int first = reader.BaseStream.ReadByte();
            if (first < 0)
            {
                return galaxy; // konec těla — všechny sekce přečtené
            }

            string name;
            int length;
            try
            {
                name = ReadStringAfter(reader, (byte)first);
                length = reader.ReadInt32();
            }
            catch (EndOfStreamException)
            {
                throw new SaveLoadException("Poškozená hlavička sekce (soubor je useknutý).");
            }

            if (length < 0)
            {
                throw new SaveLoadException($"Poškozená sekce '{name}' (záporná délka).");
            }

            var payload = reader.ReadBytes(length);
            if (payload.Length != length)
            {
                throw new SaveLoadException($"Poškozená sekce '{name}' (neúplná data).");
            }

            if (name == SectionGalaxy)
            {
                galaxy = payload; // galaxie nepatří simulaci — přečte ji volající
                continue;
            }

            using var section = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
            TryApplySection(name, section, content, simulation);
        }
    }

    /// <summary>
    /// Aplikuje jednu sekci a <b>přežije, když se to nepovede</b>.
    ///
    /// <para>Sekce jsou nezávislé a v souboru mají svoji délku, takže přeskočit
    /// tu vadnou je bezpečné. Bez tohohle stačilo, aby se změnil formát jediné
    /// sekce (nebo se soubor cestou poškodil), a „Pokračovat" shodilo celou hru —
    /// hráč přišel o rozehranou partii kvůli údaji, bez kterého by se klidně
    /// obešel (tolerantní savy, viz mvp-roadmap.md).</para>
    /// </summary>
    private static void TryApplySection(string name, BinaryReader section, GameContent content, Simulation simulation)
    {
        try
        {
            ApplySection(name, section, content, simulation);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            // Zbytek savu je pořád v pořádku — jedna vynechaná sekce znamená
            // ztrátu jedné vrstvy (třeba časosběru), ne ztrátu rozehrané hry.
            Console.Error.WriteLine($"Sekce savu '{name}' se nepovedla načíst, přeskakuji: {ex.Message}");
        }
    }

    /// <summary>Načte klády plující po řekách.</summary>
    private static void ReadRafts(BinaryReader section, Simulation simulation)
    {
        int count = section.ReadInt32();
        var logs = new FloatingLog[Math.Max(0, count)];
        for (int i = 0; i < logs.Length; i++)
        {
            logs[i] = new FloatingLog(
                section.ReadInt32(), section.ReadInt32(), section.ReadInt32(),
                section.ReadDouble(), section.ReadInt32());
        }

        simulation.RestoreRafts(logs);
    }

    /// <summary>Načte vlastní plány sídel.</summary>
    private static void ReadSettlementPlans(BinaryReader section, Simulation simulation)
    {
        int count = section.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int nameIndex = section.ReadInt32();
            var focus = (GovernorFocus)section.ReadInt32();

            int blockedCount = section.ReadInt32();
            var blocked = new string[Math.Max(0, blockedCount)];
            for (int b = 0; b < blocked.Length; b++)
            {
                blocked[b] = section.ReadString();
            }

            simulation.RestoreSettlementPlan(nameIndex, focus, blocked);
        }
    }

    /// <summary>Načte zvolenou doktrínu a koupené uzly (jménem, ne indexem).</summary>
    private static void ReadDoctrine(BinaryReader section, GameContent content, Simulation simulation)
    {
        int doctrineIndex = content.Doctrines.IndexOf(section.ReadString());
        int count = section.ReadInt32();

        var owned = new List<int>();
        for (int i = 0; i < count; i++)
        {
            string nodeId = section.ReadString();
            if (doctrineIndex < 0)
            {
                continue; // doktrína z dat zmizela (mod) — uzly nemají kam patřit
            }

            var nodes = content.Doctrines[doctrineIndex].Nodes;
            for (int n = 0; n < nodes.Count; n++)
            {
                if (string.Equals(nodes[n].Id, nodeId, StringComparison.Ordinal))
                {
                    owned.Add(n);
                    break;
                }
            }
        }

        simulation.RestoreDoctrine(doctrineIndex, owned);
    }

    /// <summary>Načte vybrané anomálie, běžící výpravu a přivezené relikvie.</summary>
    private static void ReadExpedition(BinaryReader section, Simulation simulation)
    {
        int claimedCount = section.ReadInt32();
        var claimed = new long[Math.Max(0, claimedCount)];
        for (int i = 0; i < claimed.Length; i++)
        {
            claimed[i] = section.ReadInt64();
        }

        int x = section.ReadInt32();
        int y = section.ReadInt32();
        int kind = section.ReadInt32();
        long ticksLeft = section.ReadInt64();

        int relicCount = section.ReadInt32();
        var relics = new int[Math.Max(0, relicCount)];
        for (int i = 0; i < relics.Length; i++)
        {
            relics[i] = section.ReadInt32();
        }

        simulation.RestoreExpedition(claimed, x, y, kind, ticksLeft, relics);
    }

    /// <summary>Načte melodii zvonohry.</summary>
    private static void ReadCarillon(BinaryReader section, Simulation simulation)
    {
        int count = section.ReadInt32();
        var notes = new int[Math.Max(0, count)];
        for (int i = 0; i < notes.Length; i++)
        {
            notes[i] = section.ReadInt32();
        }

        simulation.RestoreCarillon(notes);
    }

    /// <summary>
    /// Načte osobnosti: kdo žije a na koho město vzpomíná.
    ///
    /// <para>Sochy se znovu nestaví — ty už na mapě stojí jako běžné budovy
    /// v sekci <c>buildings</c>. Kdyby je obnova stavěla znovu, přibyla by
    /// s každým načtením jedna navíc.</para>
    /// </summary>
    private static void ReadFigures(BinaryReader section, Simulation simulation)
    {
        int livingCount = section.ReadInt32();
        var living = new LivingFigure[Math.Max(0, livingCount)];
        for (int i = 0; i < living.Length; i++)
        {
            living[i] = new LivingFigure(section.ReadInt32(), section.ReadInt64());
        }

        int rememberedCount = section.ReadInt32();
        var remembered = new int[Math.Max(0, rememberedCount)];
        for (int i = 0; i < remembered.Length; i++)
        {
            remembered[i] = section.ReadInt32();
        }

        simulation.RestoreFigures(living, remembered);
    }

    /// <summary>Načte stav bitvy: vlnu, počty a útočníky na mapě.</summary>
    private static void ReadFrontier(BinaryReader section, Simulation simulation)
    {
        int nextWave = section.ReadInt32();
        int killed = section.ReadInt32();
        int reached = section.ReadInt32();

        int count = section.ReadInt32();
        var attackers = new Attacker[Math.Max(0, count)];
        for (int i = 0; i < attackers.Length; i++)
        {
            attackers[i].X = section.ReadSingle();
            attackers[i].Y = section.ReadSingle();
            attackers[i].Health = section.ReadInt32();
            attackers[i].TypeIndex = section.ReadInt32();
            attackers[i].AttackCooldown = section.ReadInt32();
        }

        int damaged = section.ReadInt32();
        var damage = new (int Index, int Ticks)[Math.Max(0, damaged)];
        for (int i = 0; i < damage.Length; i++)
        {
            damage[i] = (section.ReadInt32(), section.ReadInt32());
        }

        simulation.RestoreFrontier(nextWave, killed, reached, attackers, damage);
    }

    /// <summary>
    /// Přírodní jevy jménem (ne indexem — pořadí v datech se mění): rozběhnutá
    /// bouře, statistika, které budovy leží zasypané a (od verze 2) polární
    /// noci přečkané v teple.
    /// </summary>
    private static void WriteHazards(BinaryWriter w, Simulation simulation)
    {
        w.Write(3); // verze sekce (2 = polární noci, 3 = láva: budovy pod ní a nová zem)
        w.Write(simulation.HazardsWeathered);
        w.Write(simulation.CalmHazards);

        var hazards = simulation.Content.Hazards.Hazards;
        w.Write(hazards.Count);
        for (int h = 0; h < hazards.Count; h++)
        {
            var state = simulation.HazardState(h);
            w.Write(hazards[h].Id);
            w.Write(state.ActiveStorm);
            w.Write(state.WarnedStorm);
            w.Write(state.Buried);
            w.Write(state.CityStood);
            w.Write(state.CenterX);
            w.Write(state.CenterY);
            w.Write(state.Radius);
        }

        var buildings = simulation.Buildings;
        int buried = 0;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].DisabledTicks > 0 && buildings[i].DisabledCause == DisableCause.Burial)
            {
                buried++;
            }
        }

        w.Write(buried);
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].DisabledTicks > 0 && buildings[i].DisabledCause == DisableCause.Burial)
            {
                w.Write(i);
            }
        }

        var winter = simulation.WinterState;
        w.Write(winter.WarmWinters);
        w.Write(winter.Frozen);
        w.Write(winter.Season);

        // Láva: výpadek sám nese sekce obrany, tahle k němu doplní příčinu.
        int scorched = 0;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].DisabledTicks > 0 && buildings[i].DisabledCause == DisableCause.Lava)
            {
                scorched++;
            }
        }

        w.Write(scorched);
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].DisabledTicks > 0 && buildings[i].DisabledCause == DisableCause.Lava)
            {
                w.Write(i);
            }
        }

        w.Write(simulation.LavaLandTiles);
    }

    private static void ReadHazards(BinaryReader section, GameContent content, Simulation simulation)
    {
        int version = section.ReadInt32();
        if (version is < 1 or > 3)
        {
            return; // novější formát sekce: bouře začnou znovu, nic horšího se nestane
        }

        simulation.RestoreHazards(section.ReadInt32(), section.ReadInt32());
        int count = section.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            string id = section.ReadString();
            int active = section.ReadInt32();
            int warned = section.ReadInt32();
            int buriedByStorm = section.ReadInt32();
            bool stood = section.ReadBoolean();
            int centerX = section.ReadInt32();
            int centerY = section.ReadInt32();
            double radius = section.ReadDouble();

            int index = content.Hazards.IndexOf(id);
            if (index < 0)
            {
                continue; // jev z dat zmizel
            }

            var state = simulation.HazardState(index);
            state.ActiveStorm = active;
            state.WarnedStorm = warned;
            state.Buried = buriedByStorm;
            state.CityStood = stood;
            state.CenterX = centerX;
            state.CenterY = centerY;
            state.Radius = radius;
        }

        int buried = section.ReadInt32();
        for (int i = 0; i < buried; i++)
        {
            simulation.RestoreBurial(section.ReadInt32());
        }

        if (version >= 2)
        {
            simulation.RestoreWinters(section.ReadInt32(), section.ReadBoolean(), section.ReadInt32());
        }

        if (version >= 3)
        {
            int scorched = section.ReadInt32();
            for (int i = 0; i < scorched; i++)
            {
                simulation.RestoreDisableCause(section.ReadInt32(), DisableCause.Lava);
            }

            simulation.LavaLandTiles = section.ReadInt64();
        }
    }

    private static void ApplySection(string name, BinaryReader section, GameContent content, Simulation simulation)
    {
        switch (name)
        {
            case SectionCore:
                long tickCount = section.ReadInt64();       // pořadí musí sedět se zápisem
                simulation.RestoreCore(section.ReadDouble(), tickCount);
                break;
            case SectionResources: simulation.RestoreResources(ReadResources(section, content)); break;
            case SectionBuildings: ReadBuildings(section, content, simulation); break;
            case SectionRoads: ReadRoads(section, simulation); break;
            case SectionTech: ReadTech(section, content, simulation); break;
            case SectionPrestige: ReadPrestige(section, content, simulation); break;
            case SectionGrandWork: ReadGrandWork(section, content, simulation); break;
            case SectionLegacy: ReadLegacy(section, content, simulation); break;
            case SectionLanding: simulation.RestoreLanding(section.ReadInt32(), section.ReadInt32()); break;
            case SectionHazards: ReadHazards(section, content, simulation); break;
            case SectionQuests: ReadQuests(section, content, simulation); break;
            case SectionDiscoveries: ReadDiscoveries(section, simulation); break;
            case SectionPlanted: ReadPlanted(section, content, simulation); break;
            case SectionZones: ReadZones(section, content, simulation); break;
            case SectionPolicies: ReadPolicies(section, content, simulation); break;
            case SectionGovernor: ReadGovernor(section, simulation); break;
            case SectionKnownResources: ReadKnownResources(section, content, simulation); break;
            case SectionHarvested: ReadHarvested(section, content, simulation); break;
            case SectionWorldChanges: ReadWorldChanges(section, content, simulation); break;
            case SectionTutorial: simulation.RestoreTutorialStep(section.ReadInt32()); break;
            case SectionChallenges: ReadChallenges(section, simulation); break;
            case SectionConstruction: ReadConstruction(section, simulation); break;
            case SectionNodes: ReadNodes(section, simulation); break;
            case SectionFog: ReadFog(section, simulation); break;
            case SectionFaith: simulation.RestorePrayerCount(section.ReadInt64()); break;
            case SectionNpcCities: ReadNpcCities(section, simulation); break;
            case SectionPollution: ReadPollution(section, simulation); break;
            case SectionContracts: ReadContracts(section, content, simulation); break;
            case SectionCitizens: ReadCitizens(section, simulation); break;
            case SectionElection: simulation.RestoreElection(section.ReadInt64(), section.ReadInt32()); break;
            case SectionMilestones: ReadMilestones(section, content, simulation); break;
            case SectionHistory: ReadHistory(section, simulation); break;
            case SectionTechLevels: ReadTechLevels(section, content, simulation); break;
            case SectionOrbit:
                int satelliteKinds = section.ReadInt32();
                var launched = new int[satelliteKinds];
                for (int i = 0; i < satelliteKinds; i++)
                {
                    launched[i] = section.ReadInt32();
                }

                simulation.RestoreOrbit(launched, section.ReadInt32(), section.ReadInt32());
                break;
            case SectionMode:
                // Jednosměrka: z pískoviště se do normální hry vrátit nedá, takže
                // se jen zapíná. Kdyby se dalo i vypnout, dala by se hra „vyprat".
                if (section.ReadBoolean())
                {
                    simulation.MarkAsSandbox();
                }

                // Obrana je připojená za pískovištěm; save z doby před ní tady
                // prostě končí a přečte se jako „režim vypnutý".
                if (section.BaseStream.Position < section.BaseStream.Length && section.ReadBoolean())
                {
                    simulation.EnableFrontierDefense();
                }

                break;
            case SectionFrontier:
                ReadFrontier(section, simulation);
                break;
            case SectionFigures:
                ReadFigures(section, simulation);
                break;
            case SectionCarillon:
                ReadCarillon(section, simulation);
                break;
            case SectionRafts:
                ReadRafts(section, simulation);
                break;
            case SectionGovernorClaim:
                ReadClaim(section, content, simulation);
                break;
            case SectionLedger:
                ReadLedger(section, content, simulation);
                break;
            case SectionEventEffects:
                ReadEventEffects(section, content, simulation);
                break;
            case SectionDebug:
                double dayShift = section.ReadDouble();       // pořadí musí sedět se zápisem
                simulation.RestoreDebugState(dayShift, section.ReadDouble());
                break;
            case SectionSettlementPlans:
                ReadSettlementPlans(section, simulation);
                break;
            case SectionDoctrine:
                ReadDoctrine(section, content, simulation);
                break;
            case SectionExpedition:
                ReadExpedition(section, simulation);
                break;
            case SectionScenario:
                int scenarioIndex = content.Scenarios.IndexOf(section.ReadString());
                simulation.RestoreScenario(scenarioIndex, (ScenarioOutcome)section.ReadInt32());
                break;
            case SectionProjects:
                ReadProjects(section, content, simulation);
                break;
            case SectionDistrictStyles:
                ReadDistrictStyles(section, content, simulation);
                break;
            case SectionRuns:
                simulation.PeakPopulation = section.ReadInt64();  // pořadí musí sedět se zápisem
                simulation.BestRunPopulation = section.ReadInt64();
                break;
            default: break; // neznámá sekce z novější hry — přeskočit, ne spadnout
        }
    }

    /// <summary>
    /// Čtení starého LINEÁRNÍHO těla (v12, v13). Sekce se musí brát v přesném pořadí,
    /// v jakém je tehdejší writer zapsal — proto zůstává jako oddělená cesta, aby
    /// sekční čtečku nezaplevelila výjimkami z minulosti.
    /// </summary>
    private static void ReadLegacyBody(BinaryReader reader, GameContent content, Simulation simulation, int version)
    {
        long tickCount = reader.ReadInt64();
        double population = reader.ReadDouble();
        simulation.RestoreState(ReadResources(reader, content), population, tickCount);

        ReadBuildings(reader, content, simulation);
        ReadRoads(reader, simulation);
        ReadTech(reader, content, simulation);
        ReadPrestige(reader, content, simulation);
        ReadQuests(reader, content, simulation);
        ReadDiscoveries(reader, simulation);
        ReadPlanted(reader, content, simulation);
        ReadZones(reader, content, simulation);
        ReadPolicies(reader, content, simulation);
        simulation.RestoreAutoUpgradeLevel(reader.ReadInt32());
        ReadKnownResources(reader, content, simulation);

        if (version >= 13)
        {
            ReadWorldChanges(reader, content, simulation);
        }
    }

    /// <summary>
    /// Pravidla světa mimo výzvu (Nová hra+) — jménem, ne číslem výčtu, ať
    /// přejmenování v kódu nezmění svět ve starém savu potichu. U výzvy se
    /// nepíšou: ta je má v definici.
    /// </summary>
    private static void WriteWorldRules(BinaryWriter writer, Simulation simulation)
    {
        var rules = simulation.InScenario ? WorldRules.None : simulation.WorldRules;
        writer.Write(rules.Rules.Count);
        foreach (var rule in rules.Rules)
        {
            writer.Write(rule.ToString());
        }

        var biomes = SimContent(simulation).Biomes;
        writer.Write(rules.BiomeIndex >= 0 && rules.BiomeIndex < biomes.Count ? biomes[rules.BiomeIndex].Id : string.Empty);
    }

    private static WorldRules ReadWorldRules(BinaryReader reader, GameContent content)
    {
        int count = reader.ReadInt32();
        var rules = new List<ScenarioRule>(count);
        for (int i = 0; i < count; i++)
        {
            // Pravidlo, které novější hra zná a tahle ne, se přeskočí — svět se
            // načte bez něj, což je lepší než ho nenačíst vůbec.
            if (Enum.TryParse<ScenarioRule>(reader.ReadString(), out var rule))
            {
                rules.Add(rule);
            }
        }

        string biome = reader.ReadString();
        int biomeIndex = biome.Length > 0 && content.Biomes.TryIndexOf(biome, out int index) ? index : -1;
        return rules.Count == 0 ? WorldRules.None : new WorldRules(rules, biomeIndex);
    }

    private static int IndexOfPreset(GameContent content, string presetId)
    {
        var presets = content.WorldGen.Presets;
        for (int i = 0; i < presets.Count; i++)
        {
            if (presets[i].Id == presetId)
            {
                return i;
            }
        }

        throw new SaveLoadException($"Save používá typ světa '{presetId}', který v aktuálních datech neexistuje.");
    }

    /// <summary>
    /// Preset terénu z hlavičky. Když ve světě není, ale svět si terén volí sám
    /// (kolonie, <c>world.json</c> → <c>preset</c>), použije se jeho vlastní:
    /// starší verze zapisovala do savu kolonie typ terénu jiného světa (Duna
    /// s „xeno") a kolonie se pak nedala načíst, i když se z jejích dat dá
    /// složit. Domovina, kde terén volí hráč, takovou náhradu nemá.
    /// </summary>
    private static TerrainPreset FindPreset(GameContent content, string presetId)
    {
        foreach (var preset in content.WorldGen.Presets)
        {
            if (preset.Id == presetId)
            {
                return preset;
            }
        }

        int own = content.World.PresetIndex;
        if (own >= 0 && own < content.WorldGen.Presets.Count)
        {
            return content.WorldGen.Presets[own];
        }

        throw new SaveLoadException($"Save používá typ světa '{presetId}', který v aktuálních datech neexistuje.");
    }

    // ----- zápis -----

    private static void WriteResources(BinaryWriter writer, Simulation simulation)
    {
        var resources = simulation.Resources;
        writer.Write(resources.Length);
        for (int i = 0; i < resources.Length; i++)
        {
            writer.Write(SimContent(simulation).Resources[i].Id);
            writer.Write(resources[i]);
        }
    }

    private static void WriteBuildings(BinaryWriter writer, Simulation simulation)
    {
        var buildingDefs = SimContent(simulation).Buildings;
        var buildings = simulation.Buildings;
        writer.Write(buildings.Length);
        for (int i = 0; i < buildings.Length; i++)
        {
            ref readonly var building = ref buildings[i];
            writer.Write(buildingDefs[building.DefIndex].Id);
            writer.Write(building.X);
            writer.Write(building.Y);
            writer.Write(building.Progress);
        }
    }

    private static void WriteRoads(BinaryWriter writer, Simulation simulation)
    {
        var roadTiles = simulation.RoadTiles;
        writer.Write(roadTiles.Count);
        for (int i = 0; i < roadTiles.Count; i++)
        {
            writer.Write(roadTiles[i].X);
            writer.Write(roadTiles[i].Y);
        }
    }

    // ----- čtení -----

    private static double[] ReadResources(BinaryReader reader, GameContent content)
    {
        var amounts = new double[content.Resources.Count];
        int count = ReadCount(reader, max: 10_000, what: "surovin");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            double amount = reader.ReadDouble();
            if (!content.Resources.TryIndexOf(id, out int index))
            {
                throw new SaveLoadException($"Save odkazuje na surovinu '{id}', která v aktuálních datech neexistuje.");
            }

            amounts[index] = amount;
        }

        return amounts;
    }

    /// <summary>
    /// Rozestavěné budovy: jen ty, které zrovna stojí na lešení, a jako index do
    /// pořadí ze sekce budov. Vlastní sekce místo dalšího pole u každé budovy —
    /// staré savy ji prostě nemají a jejich města se načtou hotová, což je
    /// správně (dřív se stavělo okamžitě).
    /// </summary>
    private static void WriteConstruction(BinaryWriter writer, Simulation simulation)
    {
        var buildings = simulation.Buildings;
        int count = 0;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (!buildings[i].IsComplete)
            {
                count++;
            }
        }

        writer.Write(count);
        for (int i = 0; i < buildings.Length; i++)
        {
            if (!buildings[i].IsComplete)
            {
                writer.Write(i);
                writer.Write(buildings[i].BuildTicksRemaining);
            }
        }

        writer.Write(simulation.WondersCompleted);
    }

    /// <summary>Evidence toků po surovinách (podle ID) — výroba, propad, spotřeba po druzích.</summary>
    private static void WriteLedger(BinaryWriter writer, Simulation simulation)
    {
        var content = SimContent(simulation);
        writer.Write(ResourceLedger.KindCount);
        writer.Write(content.Resources.Count);
        for (int i = 0; i < content.Resources.Count; i++)
        {
            var (produced, wasted, byKind) = simulation.Ledger.Export(i);
            writer.Write(content.Resources[i].Id);
            writer.Write(produced);
            writer.Write(wasted);
            foreach (double value in byKind)
            {
                writer.Write(value);
            }
        }
    }

    private static void ReadLedger(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int kinds = ReadCount(reader, max: 64, what: "druhů spotřeby");
        int count = ReadCount(reader, max: 10_000, what: "surovin v evidenci");
        var byKind = new double[kinds];
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            double produced = reader.ReadDouble();
            double wasted = reader.ReadDouble();
            for (int k = 0; k < kinds; k++)
            {
                byKind[k] = reader.ReadDouble();
            }

            if (content.Resources.TryIndexOf(id, out int index))
            {
                simulation.Ledger.Import(index, produced, wasted, byKind);
            }
        }
    }

    /// <summary>Dozvuky událostí: druh, surovina podle ID („" = všechny), násobič, zbývající tiky.</summary>
    private static void WriteEventEffects(BinaryWriter writer, Simulation simulation)
    {
        var content = SimContent(simulation);
        var active = simulation.EventEffects.Active;
        writer.Write(active.Count);
        foreach (var effect in active)
        {
            writer.Write((int)effect.Kind);
            writer.Write(effect.ResourceIndex >= 0 ? content.Resources[effect.ResourceIndex].Id : string.Empty);
            writer.Write(effect.Multiplier);
            writer.Write(EventEffects.TicksLeft(effect, simulation.TickCount));
        }
    }

    private static void ReadEventEffects(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 1_000, what: "efektů událostí");
        for (int i = 0; i < count; i++)
        {
            int kind = reader.ReadInt32();
            string resourceId = reader.ReadString();
            double multiplier = reader.ReadDouble();
            long ticksLeft = reader.ReadInt64();

            // Neznámý druh (novější verze) nebo surovina, která z dat zmizela:
            // efekt se zahodí. Dočasný dozvuk nestojí za rozbitý save.
            if (!Enum.IsDefined(typeof(EventEffectKind), kind))
            {
                continue;
            }

            int resourceIndex = -1;
            if (resourceId.Length > 0 && !content.Resources.TryIndexOf(resourceId, out resourceIndex))
            {
                continue;
            }

            simulation.RestoreEventEffect((EventEffectKind)kind, resourceIndex, multiplier, ticksLeft);
        }
    }

    /// <summary>Rezerva guvernéra: budova a suroviny podle ID, ať přežije přeskládání dat.</summary>
    private static void WriteClaim(BinaryWriter writer, Simulation simulation)
    {
        var content = SimContent(simulation);
        var claim = simulation.Claim;
        writer.Write(content.Buildings[claim.DefIndex].Id);
        writer.Write(claim.SinceTick);

        var held = new List<int>();
        for (int i = 0; i < content.Resources.Count; i++)
        {
            if (claim.AmountOf(i) > 0)
            {
                held.Add(i);
            }
        }

        writer.Write(held.Count);
        foreach (int index in held)
        {
            writer.Write(content.Resources[index].Id);
            writer.Write(claim.AmountOf(index));
        }
    }

    private static void ReadClaim(BinaryReader reader, GameContent content, Simulation simulation)
    {
        string buildingId = reader.ReadString();
        long since = reader.ReadInt64();
        int count = ReadCount(reader, max: 10_000, what: "rezervovaných surovin");
        var amounts = new List<(int ResourceIndex, double Amount)>(count);
        for (int i = 0; i < count; i++)
        {
            string resourceId = reader.ReadString();
            double amount = reader.ReadDouble();
            if (content.Resources.TryIndexOf(resourceId, out int index))
            {
                amounts.Add((index, amount));
            }
        }

        // Budova mohla z dat zmizet (mod, přejmenování) — pak se prostě nešetří.
        if (content.Buildings.TryIndexOf(buildingId, out int defIndex))
        {
            simulation.Claim.Restore(defIndex, since, amounts);
        }
    }

    private static void ReadConstruction(BinaryReader reader, Simulation simulation)
    {
        int count = ReadCount(reader, max: 5_000_000, what: "staveniště");
        for (int i = 0; i < count; i++)
        {
            int buildingIndex = reader.ReadInt32();
            int remaining = reader.ReadInt32();
            simulation.RestoreConstruction(buildingIndex, remaining);
        }

        // Počet dostavěných divů dorazil do sekce později — starší savy ho nemají.
        if (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            simulation.RestoreWondersCompleted(reader.ReadInt64());
        }
    }

    /// <summary>
    /// Vytěžené dlaždice. Ukládají se jen ty dotčené — na nekonečné mapě není jak
    /// (ani proč) si pamatovat každý strom. Starší savy sekci nemají a načtou se
    /// s nedotčenou krajinou, což je správně: dřív se nic nevytěžilo.
    /// </summary>
    private static void WriteNodes(BinaryWriter writer, Simulation simulation)
    {
        var entries = simulation.Nodes.Entries().ToList();
        writer.Write(entries.Count);
        foreach (var (x, y, chargesLeft, depletedTick) in entries)
        {
            writer.Write(x);
            writer.Write(y);
            writer.Write(chargesLeft);
            writer.Write(depletedTick);
        }
    }

    /// <summary>
    /// Zamořené buňky. Ukládají se jen ty špinavé — čistá mapa nezabere nic.
    /// Starší savy sekci nemají a načtou se s nedotčenou krajinou, což je správně:
    /// dřív se nedalo nic zamořit.
    /// </summary>
    private static void WritePollution(BinaryWriter writer, Simulation simulation)
    {
        var entries = simulation.PollutionMap.Entries().ToList();
        writer.Write(entries.Count);
        foreach (var (cellX, cellY, air, water, soil) in entries)
        {
            writer.Write(cellX);
            writer.Write(cellY);
            writer.Write(air);
            writer.Write(water);
            writer.Write(soil);
        }
    }

    private static void ReadPollution(BinaryReader reader, Simulation simulation)
    {
        int count = ReadCount(reader, max: 20_000_000, what: "zamořených buněk");
        for (int i = 0; i < count; i++)
        {
            int cellX = reader.ReadInt32();
            int cellY = reader.ReadInt32();
            double air = reader.ReadDouble();
            double water = reader.ReadDouble();
            double soil = reader.ReadDouble();
            simulation.PollutionMap.RestoreCell(cellX, cellY, air, water, soil);
        }
    }

    /// <summary>
    /// Nástěnka zakázek. Ukládá se přes stabilní ID šablony, ne přes index —
    /// aby přidání nové zakázky do dat nepřeházelo rozehrané nabídky.
    /// Starší savy sekci nemají a načtou se s prázdnou nástěnkou, která se sama
    /// zaplní; o nic se tím nepřijde.
    /// </summary>
    private static void WriteContracts(BinaryWriter writer, Simulation simulation)
    {
        writer.Write(simulation.ContractsCompleted);

        var slots = simulation.ContractSlots;
        writer.Write(slots.Length);
        for (int i = 0; i < slots.Length; i++)
        {
            var def = simulation.ContractAt(i);
            writer.Write(def?.Id ?? string.Empty); // prázdný řetězec = volné místo
            writer.Write(slots[i].DemandAmount);
            writer.Write(slots[i].TicksLeft);
            writer.Write(slots[i].RewardScale);
        }
    }

    private static void ReadContracts(BinaryReader reader, GameContent content, Simulation simulation)
    {
        simulation.RestoreContractsCompleted(reader.ReadInt64());

        int count = ReadCount(reader, max: 64, what: "míst na nástěnce zakázek");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            long demand = reader.ReadInt64();
            int ticksLeft = reader.ReadInt32();
            double scale = reader.ReadDouble();

            // Zakázka, která z dat zmizela, se tiše zahodí — místo se doplní samo.
            // Padat kvůli obsahu, který se mezi verzemi mění, by byla krutost.
            if (id.Length == 0 || !content.Contracts.Contracts.TryIndexOf(id, out int defIndex))
            {
                continue;
            }

            simulation.RestoreContractSlot(i, defIndex, demand, ticksLeft, scale);
        }
    }

    /// <summary>
    /// Obyvatelé: běžící prosba a zakladatelé budov. Jména se ukládají jako dvojice
    /// indexů do seznamů — kratší než řetězec a odolné vůči přeložení hry.
    /// Starší savy sekci nemají a načtou se bez zakladatelů, což je správně.
    /// </summary>
    private static void WriteCitizens(BinaryWriter writer, Simulation simulation)
    {
        var request = simulation.PendingCitizenRequest;
        writer.Write(request.DefIndex);
        writer.Write(request.FirstNameIndex);
        writer.Write(request.SurnameIndex);
        writer.Write(request.TicksLeft);
        writer.Write(simulation.FoundedByCitizens);

        var founders = simulation.Founders().ToList();
        writer.Write(founders.Count);
        foreach (var (x, y, first, surname) in founders)
        {
            writer.Write(x);
            writer.Write(y);
            writer.Write(first);
            writer.Write(surname);
        }
    }

    private static void ReadCitizens(BinaryReader reader, Simulation simulation)
    {
        int defIndex = reader.ReadInt32();
        int first = reader.ReadInt32();
        int surname = reader.ReadInt32();
        int ticksLeft = reader.ReadInt32();
        simulation.RestoreCitizenRequest(defIndex, first, surname, ticksLeft, cooldown: 0);
        simulation.RestoreFoundedByCitizens(reader.ReadInt64());

        int count = ReadCount(reader, max: 5_000_000, what: "zakladatelů budov");
        for (int i = 0; i < count; i++)
        {
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            simulation.RestoreFounder(x, y, reader.ReadInt32(), reader.ReadInt32());
        }
    }

    /// <summary>
    /// Vztahy se sousedy. Ukládají se přes stabilní ID, ne index — přidání
    /// souseda do dat tak nepřehází, s kým už město obchodovalo. Starší savy
    /// sekci nemají a začnou jako cizinci, což je správně.
    /// </summary>
    private static void WriteHistory(BinaryWriter writer, Simulation simulation) =>
        TimelapseStore.WriteBody(writer, simulation.History);

    private static void ReadHistory(BinaryReader reader, Simulation simulation) =>
        TimelapseStore.ReadBody(reader, simulation.History);

    private static void ReadNodes(BinaryReader reader, Simulation simulation)
    {
        int count = ReadCount(reader, max: 20_000_000, what: "vytěžených dlaždic");
        for (int i = 0; i < count; i++)
        {
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            int chargesLeft = reader.ReadInt32();
            long depletedTick = reader.ReadInt64();
            simulation.Nodes.RestoreEntry(x, y, chargesLeft, depletedTick);
        }
    }

    private static void ReadBuildings(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 5_000_000, what: "budov");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            float progress = reader.ReadSingle();

            // Neznámé ID = budova z odinstalovaného modu nebo ze zrušeného
            // obsahu. Vyhodit celé načtení by hráče stálo město kvůli jedné
            // budově — vynechá se jen ona a zbytek se načte.
            if (!content.Buildings.TryIndexOf(id, out int defIndex))
            {
                Console.Error.WriteLine($"Save odkazuje na neznámou budovu '{id}' — přeskakuji ji.");
                continue;
            }

            simulation.RestoreBuilding(defIndex, x, y, progress);
        }
    }

    private static void ReadRoads(BinaryReader reader, Simulation simulation)
    {
        int count = ReadCount(reader, max: 20_000_000, what: "silnic");
        for (int i = 0; i < count; i++)
        {
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            simulation.AddRoadTile(x, y);
        }
    }

    private static void WriteTech(BinaryWriter writer, Simulation simulation)
    {
        var techDefs = SimContent(simulation).Techs;
        var researched = simulation.ResearchedTechIndices().ToList();
        writer.Write(researched.Count);
        foreach (int index in researched)
        {
            writer.Write(techDefs[index].Id);
        }
    }

    private static void ReadTech(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 100_000, what: "technologií");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            if (content.Techs.TryIndexOf(id, out int index))
            {
                simulation.RestoreTech(index);
            }

            // Smazaná technologie v datech se ze savu tiše přeskočí (odemčení
            // budov by stejně chybělo — nedělá se z toho chyba).
        }
    }

    /// <summary>
    /// Doplňkové úrovně opakovatelných technologií — jen ty nad první, ostatní
    /// už zapsala sekce „tech". Zapisuje se až za ní, aby při čtení bylo co
    /// zvyšovat.
    /// </summary>
    private static void WriteTechLevels(BinaryWriter writer, Simulation simulation)
    {
        var techDefs = SimContent(simulation).Techs;
        var extra = new List<(string Id, int Levels)>();
        for (int i = 0; i < techDefs.Count; i++)
        {
            int level = simulation.TechLevel(i);
            if (level > 1)
            {
                extra.Add((techDefs[i].Id, level - 1));
            }
        }

        writer.Write(extra.Count);
        foreach (var (id, levels) in extra)
        {
            writer.Write(id);
            writer.Write(levels);
        }
    }

    private static void ReadTechLevels(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 100_000, what: "úrovní technologií");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            int levels = reader.ReadInt32();
            if (!content.Techs.TryIndexOf(id, out int index))
            {
                continue; // smazaná technologie — stejně jako v sekci „tech"
            }

            // Strop hlídá RestoreTech, ale počet průchodů si ohlídáme sami —
            // poškozený sav nesmí roztočit smyčku na dvě miliardy kol.
            int capped = Math.Clamp(levels, 0, content.Techs[index].MaxLevel);
            for (int level = 0; level < capped; level++)
            {
                simulation.RestoreTech(index);
            }
        }
    }

    /// <summary>
    /// Velké dílo: stupeň a rozestavěné vklady. Vlastní sekce, takže starý sav
    /// se načte bez ní a dílo prostě začne od nuly.
    /// </summary>
    private static void WriteGrandWork(BinaryWriter writer, Simulation simulation)
    {
        writer.Write(simulation.GrandWorkStage);

        var invested = simulation.GrandWorkInvested();
        writer.Write(invested.Count);
        for (int i = 0; i < invested.Count; i++)
        {
            writer.Write(invested[i]);
        }
    }

    private static void ReadGrandWork(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int stage = reader.ReadInt32();
        if (stage < 0)
        {
            throw new SaveLoadException($"Save má nesmyslný stupeň Velkého díla ({stage}).");
        }

        int count = ReadCount(reader, max: 10_000, what: "vkladů do Velkého díla");
        var invested = new double[count];
        for (int i = 0; i < count; i++)
        {
            invested[i] = reader.ReadDouble();
        }

        _ = content;
        simulation.RestoreGrandWork(stage, invested);
    }

    /// <summary>
    /// Odkaz: hloubka, body a koupené úrovně. ID se zapisuje <b>jednou za každou
    /// úroveň</b> — stejně jako u Vzestupu, takže čtení je prostý součet.
    /// </summary>
    private static void WriteLegacy(BinaryWriter writer, Simulation simulation)
    {
        writer.Write(simulation.LegacyDepth);
        writer.Write(simulation.LegacyPoints);

        var upgradeDefs = SimContent(simulation).LegacyUpgrades;
        var purchased = simulation.LegacyPurchasedLevels().ToList();
        writer.Write(purchased.Count);
        foreach (int index in purchased)
        {
            writer.Write(upgradeDefs[index].Id);
        }
    }

    private static void ReadLegacy(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int depth = reader.ReadInt32();
        long points = reader.ReadInt64();
        if (depth < 0 || points < 0)
        {
            throw new SaveLoadException($"Save má nesmyslný stav Odkazu (hloubka {depth}, body {points}).");
        }

        simulation.RestoreLegacy(depth, points);

        int count = ReadCount(reader, max: 100_000, what: "upgradů Odkazu");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            if (content.LegacyUpgrades.TryIndexOf(id, out int index))
            {
                simulation.RestoreLegacyLevel(index);
            }

            // Smazaný upgrade v datech se ze savu tiše přeskočí.
        }
    }

    private static void WritePrestige(BinaryWriter writer, Simulation simulation)
    {
        writer.Write(simulation.AscensionLevel);
        writer.Write(simulation.PrestigePoints);

        var upgradeDefs = SimContent(simulation).PrestigeUpgrades;
        var purchased = simulation.PurchasedUpgradeIndices().ToList();
        writer.Write(purchased.Count);
        foreach (int index in purchased)
        {
            writer.Write(upgradeDefs[index].Id);
        }
    }

    private static void ReadPrestige(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int ascensionLevel = reader.ReadInt32();
        long points = reader.ReadInt64();
        if (ascensionLevel < 0 || points < 0)
        {
            throw new SaveLoadException($"Save má nesmyslný stav Vzestupu (úroveň {ascensionLevel}, body {points}).");
        }

        simulation.RestoreAscension(ascensionLevel, points);

        int count = ReadCount(reader, max: 100_000, what: "upgradů Vzestupu");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            if (content.PrestigeUpgrades.TryIndexOf(id, out int index))
            {
                simulation.RestoreUpgrade(index);
            }

            // Smazaný upgrade v datech se ze savu tiše přeskočí.
        }
    }

    private static void WriteQuests(BinaryWriter writer, Simulation simulation)
    {
        writer.Write(simulation.DynamicQuestTier);

        var questDefs = SimContent(simulation).Quests;
        var completed = simulation.CompletedQuestIndices().ToList();
        writer.Write(completed.Count);
        foreach (int index in completed)
        {
            writer.Write(questDefs[index].Id);
        }
    }

    private static void ReadQuests(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int dynamicTier = reader.ReadInt32();
        if (dynamicTier < 0)
        {
            throw new SaveLoadException($"Save má nesmyslný tier dynamického úkolu: {dynamicTier}.");
        }

        simulation.DynamicQuestTier = dynamicTier;

        int count = ReadCount(reader, max: 1_000_000, what: "úkolů");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            if (content.Quests.TryIndexOf(id, out int index))
            {
                simulation.RestoreQuestCompleted(index);
            }

            // Smazaný úkol v datech se ze savu tiše přeskočí.
        }
    }

    private static void WriteDiscoveries(BinaryWriter writer, Simulation simulation)
    {
        var claimed = simulation.ClaimedDiscoveries().ToList();
        writer.Write(claimed.Count);
        foreach (var (x, y) in claimed)
        {
            writer.Write(x);
            writer.Write(y);
        }
    }

    private static void ReadDiscoveries(BinaryReader reader, Simulation simulation)
    {
        int count = ReadCount(reader, max: 20_000_000, what: "skrýší");
        for (int i = 0; i < count; i++)
        {
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            simulation.RestoreDiscovery(x, y);
        }
    }

    private static void WritePlanted(BinaryWriter writer, Simulation simulation)
    {
        var resourceDefs = SimContent(simulation).Resources;
        var planted = simulation.PlantedNodes().ToList();
        writer.Write(planted.Count);
        foreach (var (x, y, resourceIndex, amount) in planted)
        {
            writer.Write(x);
            writer.Write(y);
            writer.Write(resourceDefs[resourceIndex].Id); // stabilní ID, ne index
            writer.Write(amount);
        }
    }

    private static void ReadPlanted(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 20_000_000, what: "zasazených uzlů");
        for (int i = 0; i < count; i++)
        {
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            string id = reader.ReadString();
            int amount = reader.ReadInt32();
            if (content.Resources.TryIndexOf(id, out int resourceIndex))
            {
                simulation.RestorePlantedNode(x, y, resourceIndex, amount);
            }

            // Smazaná surovina v datech = zasazený uzel se tiše přeskočí.
        }
    }

    /// <summary>
    /// Zásahy do světa, které nejsou funkcí seedu: terraformované dlaždice a poslední
    /// okno, ve kterém už UFO zasáhlo. Bez toho druhého by se po načtení savu tentýž
    /// zásah provedl znovu.
    /// </summary>
    private static void WriteWorldChanges(BinaryWriter writer, Simulation simulation)
    {
        var biomeDefs = SimContent(simulation).Biomes;
        var overrides = simulation.BiomeOverrides().ToList();
        writer.Write(overrides.Count);
        foreach (var (tile, biomeIndex) in overrides)
        {
            writer.Write(tile);
            writer.Write(biomeDefs[biomeIndex].Id); // stabilní ID, ne index
        }

        writer.Write(simulation.LastUfoWindow);
        writer.Write(simulation.TerraformedTiles);
        writer.Write(simulation.MergedBuildings);
    }

    private static void ReadWorldChanges(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 20_000_000, what: "terraformovaných dlaždic");
        for (int i = 0; i < count; i++)
        {
            long tile = reader.ReadInt64();
            string id = reader.ReadString();
            if (content.Biomes.TryIndexOf(id, out int biomeIndex))
            {
                simulation.RestoreBiomeOverride(tile, (byte)biomeIndex);
            }

            // Smazaný biom v datech = dlaždice se vrátí k původnímu terénu.
        }

        simulation.RestoreLastUfoWindow(reader.ReadInt64());

        // Počítadla terraformace a slučování přibyla později — starší sekce je
        // nemají a to nevadí, sekční formát čte, co tam je.
        if (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            simulation.RestoreTerraformedTiles(reader.ReadInt64());
        }

        if (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            simulation.RestoreMergedBuildings(reader.ReadInt64());
        }
    }

    private static void WriteZones(BinaryWriter writer, Simulation simulation)
    {
        var zoneTypeDefs = SimContent(simulation).ZoneTypes;
        var zones = simulation.Zones;
        writer.Write(zones.Count);
        for (int i = 0; i < zones.Count; i++)
        {
            var zone = zones[i];
            writer.Write(zoneTypeDefs[zone.TypeIndex].Id); // stabilní ID, ne index
            writer.Write(zone.X);
            writer.Write(zone.Y);
            writer.Write(zone.Width);
            writer.Write(zone.Height);
        }
    }

    private static void ReadZones(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: Simulation.MaxZones, what: "zón");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            if (content.ZoneTypes.TryIndexOf(id, out int typeIndex))
            {
                simulation.RestoreZone(typeIndex, x, y, width, height);
            }

            // Smazaný typ zóny v datech = zóna se tiše přeskočí.
        }
    }

    private static void WritePolicies(BinaryWriter writer, Simulation simulation)
    {
        var policyDefs = SimContent(simulation).Policies;
        var active = simulation.ActivePolicyIndices().ToList();
        writer.Write(active.Count);
        foreach (int index in active)
        {
            writer.Write(policyDefs[index].Id); // stabilní ID, ne index
        }
    }

    private static void ReadPolicies(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 100_000, what: "politik");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            if (content.Policies.TryIndexOf(id, out int index))
            {
                simulation.RestorePolicyActive(index);
            }

            // Smazaná politika v datech se ze savu tiše přeskočí.
        }
    }

    private static void WriteKnownResources(BinaryWriter writer, Simulation simulation)
    {
        var defs = SimContent(simulation).Resources;
        var known = simulation.KnownResourceIndices().ToList();
        writer.Write(known.Count);
        foreach (int index in known)
        {
            writer.Write(defs[index].Id); // stabilní ID, ne index
        }
    }

    private static void ReadKnownResources(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 10_000, what: "známých surovin");
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            if (content.Resources.TryIndexOf(id, out int index))
            {
                simulation.MarkResourceKnown(index);
            }

            // Smazaná surovina v datech se tiše přeskočí.
        }
    }

    /// <summary>Ruční sběr podle stabilního ID suroviny (jen nenulové položky).</summary>
    private static void WriteHarvested(BinaryWriter writer, Simulation simulation)
    {
        var defs = SimContent(simulation).Resources;
        int count = 0;
        for (int i = 0; i < defs.Count; i++)
        {
            if (simulation.GetHarvestedTotal(i) > 0)
            {
                count++;
            }
        }

        writer.Write(count);
        for (int i = 0; i < defs.Count; i++)
        {
            long amount = simulation.GetHarvestedTotal(i);
            if (amount > 0)
            {
                writer.Write(defs[i].Id);
                writer.Write(amount);
            }
        }
    }

    private static void ReadHarvested(BinaryReader reader, GameContent content, Simulation simulation)
    {
        int count = ReadCount(reader, max: 10_000, what: "nasbíraných surovin");
        var totals = new List<(int, long)>(count);
        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            long amount = reader.ReadInt64();
            if (content.Resources.TryIndexOf(id, out int index))
            {
                totals.Add((index, amount));
            }

            // Smazaná surovina v datech se tiše přeskočí.
        }

        simulation.RestoreHarvestedTotals(totals);
    }

    private static int ReadCount(BinaryReader reader, int max, string what)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > max)
        {
            throw new SaveLoadException($"Save má nesmyslný počet {what}: {count}.");
        }

        return count;
    }

    /// <summary>Obsah, nad kterým simulace běží (interní přístup v rámci assembly).</summary>
    private static GameContent SimContent(Simulation simulation) => simulation.ContentRef;
}
