using System.Text.Json;
using CivDle.Core.Content.Dto;
using CivDle.Core.Content.Mods;
using CivDle.Core.Sim;

namespace CivDle.Core.Content;

/// <summary>
/// Načte JSON definice ze složky <c>data/</c> a fail-fast je zvaliduje:
/// chybný odkaz nebo hodnota = <see cref="ContentLoadException"/> hned při startu
/// se jménem souboru a srozumitelnou hláškou (viz data-driven-content.md, sekce 8).
/// Součástí validace jsou i jazyky: všechny musí mít shodnou sadu klíčů
/// a pokrývat jména veškerého obsahu (biomy, suroviny, budovy, presety).
/// </summary>
public sealed class ContentLoader
{
    /// <summary>Verze schématu, které tento loader rozumí. Starší/novější data jsou chyba.</summary>
    public const int SupportedSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Mody, jejichž data se vrství na základní hru. Drží se v instanci, protože
    /// všechny <c>Load*</c> metody čtou přes jediné místo (<see cref="ReadFile"/>)
    /// a nemá smysl protahovat seznam všemi.
    /// </summary>
    private IReadOnlyList<ModPackage> _mods = Array.Empty<ModPackage>();

    /// <summary>Načte kompletní herní obsah ze složky s daty.</summary>
    public GameContent LoadFrom(string dataDirectory) => LoadFrom(dataDirectory, Array.Empty<ModPackage>());

    /// <summary>
    /// Načte obsah a navrství na něj mody. Mod nemusí dodat celý soubor — stačí
    /// mu položka, kterou přidává nebo mění (viz <see cref="JsonOverlay"/>).
    /// </summary>
    public GameContent LoadFrom(string dataDirectory, IReadOnlyList<ModPackage> mods) =>
        LoadFrom(dataDirectory, mods, WorldScope.HomeId);

    /// <summary>
    /// Načte obsah jednoho světa galaxie (svety-design.md 7.1): položky
    /// základních souborů, které mu patří (<see cref="WorldScope"/>), přeložené
    /// složkou <c>data/worlds/&lt;id&gt;/</c>. Každý svět se validuje sám za sebe
    /// — chybný odkaz v kolonii spadne při načtení kolonie, ne za hodinu hraní.
    /// </summary>
    public GameContent LoadFrom(string dataDirectory, IReadOnlyList<ModPackage> mods, string worldId)
    {
        if (!Directory.Exists(dataDirectory))
        {
            throw new ContentLoadException(dataDirectory, $"Složka s herními daty '{dataDirectory}' neexistuje.");
        }

        _mods = mods;
        _dataDirectory = dataDirectory;
        _worldId = worldId;
        _worldFile = worldId == WorldScope.HomeId ? null : ReadWorldFile(dataDirectory, worldId);
        _substitutes = _worldFile?.Substitutes ?? new Dictionary<string, string>();
        _withoutSystems = new HashSet<string>(_worldFile?.WithoutSystems ?? new List<string>(), StringComparer.Ordinal);
        _knownResources = null;

        // Suroviny první — odkazují na ně biomy (clickYield) i budovy (ceny, recepty).
        var resources = LoadResources(Path.Combine(dataDirectory, "resources.json"));
        if (worldId != WorldScope.HomeId)
        {
            // Sdíleným skladům se odříznou kapacity pro suroviny, které kolonie nemá.
            _knownResources = new HashSet<string>(resources.All.Select(r => r.Id), StringComparer.Ordinal).AsReadOnlySet();
        }
        var biomes = LoadBiomes(Path.Combine(dataDirectory, "biomes.json"), resources);
        // Žebříček sídel před budovami: budova může vyžadovat stupeň sídla,
        // takže loader musí znát ID stupňů dřív, než je začne překládat.
        var settlementRanks = LoadSettlementRanks(Path.Combine(dataDirectory, "settlement-ranks.json"));
        _settlementRanks = settlementRanks; // podmínky „sídla dané hodnosti" (Velké cíle)
        // Teraformace se načítá až za technologiemi (odemyká se jimi), ale budovy
        // na ni musí umět odkázat indexem. Soubor se proto přečte jednou dopředu
        // a oběma stranám poslouží tentýž seznam — pořadí tak nemůže rozejít.
        string terraformPath = Path.Combine(dataDirectory, "terraform.json");
        var terraformFile = ReadTerraformFile(terraformPath);
        var terraformIds = TerraformIds(terraformPath, terraformFile);
        // Druhy sítí před budovami: budova na síť odkazuje jménem a loader ho
        // musí umět přeložit. Elektřina se přidá až s gameplay.json (její dosah
        // leží tam), proto je tu zatím jen seznam ostatních.
        _networkTypes = LoadNetworkTypes(Path.Combine(dataDirectory, "networks.json"), biomes);
        // Přírodní jevy: budova na ně odkazuje jménem (větrolam chrání před
        // pískem), takže se ID čtou napřed; registr se sestaví až s počasím.
        string hazardsPath = Path.Combine(dataDirectory, "hazards.json");
        var hazardsFile = HasFile(hazardsPath) ? ReadFile<HazardsFileDto>(hazardsPath) : null;
        _hazardIds = (hazardsFile?.Hazards ?? new List<HazardDto>())
            .Select((dto, i) => RequireId(hazardsPath, dto.Id, $"Přírodní jev na pozici {i}")).ToList();
        var buildings = LoadBuildings(
            Path.Combine(dataDirectory, "buildings.json"), biomes, resources, settlementRanks, terraformIds);
        var techs = LoadTech(Path.Combine(dataDirectory, "tech.json"), buildings, resources);
        var (prestige, prestigeUpgrades) = LoadPrestige(Path.Combine(dataDirectory, "prestige.json"), resources, buildings, techs);
        var (legacy, legacyUpgrades) = LoadLegacy(Path.Combine(dataDirectory, "legacy.json"), resources, buildings, techs);
        var (quests, questsDynamic) = LoadQuests(Path.Combine(dataDirectory, "quests.json"), resources, buildings, techs);
        var achievements = LoadAchievements(Path.Combine(dataDirectory, "achievements.json"), resources, buildings, techs);
        var events = LoadEvents(Path.Combine(dataDirectory, "events.json"), resources, buildings, techs);
        var eras = LoadEras(Path.Combine(dataDirectory, "eras.json"));
        var zoneTypes = LoadZoneTypes(Path.Combine(dataDirectory, "zones.json"), buildings);
        var policies = LoadPolicies(Path.Combine(dataDirectory, "policies.json"));
        var tiers = LoadAscensionTiers(Path.Combine(dataDirectory, "ascension-tiers.json"), buildings);
        var weather = LoadWeather(Path.Combine(dataDirectory, "weather.json"), biomes);
        var hazards = LoadHazards(hazardsPath, hazardsFile, weather, biomes);
        var landmarks = LoadLandmarks(Path.Combine(dataDirectory, "landmarks.json"), biomes, resources);
        var features = LoadFeatures(Path.Combine(dataDirectory, "features.json"), resources, buildings, techs);
        var ufo = LoadUfo(Path.Combine(dataDirectory, "ufo.json"));
        var ambience = LoadAmbience(Path.Combine(dataDirectory, "ambience.json"), biomes, weather);
        var terraform = LoadTerraform(terraformPath, terraformFile, biomes, resources, techs);
        var milestones = LoadMilestones(Path.Combine(dataDirectory, "milestones.json"), resources, buildings, techs);
        var elections = LoadElections(Path.Combine(dataDirectory, "elections.json"));
        var challenges = LoadChallenges(Path.Combine(dataDirectory, "challenges.json"), resources, buildings, techs);
        var contracts = LoadContracts(Path.Combine(dataDirectory, "contracts.json"), resources, buildings, techs);
        var districts = LoadDistricts(Path.Combine(dataDirectory, "districts.json"), buildings);
        var citizens = LoadCitizens(Path.Combine(dataDirectory, "citizens.json"), resources, buildings, techs);
        var seasons = LoadSeasons(Path.Combine(dataDirectory, "seasons.json"), resources);
        var tutorial = LoadTutorial(Path.Combine(dataDirectory, "tutorial.json"), resources, buildings, techs);
        var worldGen = LoadWorldGen(Path.Combine(dataDirectory, "worldgen.json"), biomes);
        var gameplay = LoadGameplay(Path.Combine(dataDirectory, "gameplay.json"), resources, buildings, techs);
        var devlog = LoadDevlog(Path.Combine(dataDirectory, "devlog.json"));
        // Orbita se načítá PŘED jazyky: jména družic se validují spolu se
        // zbytkem obsahu, takže musí být na světě dřív, než se kontrolují klíče.
        var orbit = LoadOrbit(Path.Combine(dataDirectory, "orbit.json"), resources, buildings);
        var frontier = LoadFrontier(Path.Combine(dataDirectory, "frontier.json"));
        var figures = LoadFigures(Path.Combine(dataDirectory, "figures.json"), buildings, milestones);
        var chronicle = LoadChronicle(Path.Combine(dataDirectory, "chronicle.json"));
        var carillon = LoadCarillon(Path.Combine(dataDirectory, "carillon.json"), buildings);
        var scenarios = LoadScenarios(
            Path.Combine(dataDirectory, "scenarios.json"), biomes, resources, buildings, techs, worldGen);
        CheckRewardUnlocks(
            Path.Combine(dataDirectory, "buildings.json"), Path.Combine(dataDirectory, "policies.json"),
            Path.Combine(dataDirectory, "districts.json"),
            buildings, policies, districts, quests, scenarios, checkShared: worldId == WorldScope.HomeId);
        var poi = LoadPointsOfInterest(Path.Combine(dataDirectory, "poi.json"), resources, biomes);
        var doctrines = LoadDoctrines(Path.Combine(dataDirectory, "doctrines.json"));
        var languages = LoadLanguages(Path.Combine(dataDirectory, "lang"), biomes, resources, buildings, worldGen, techs, prestigeUpgrades, legacyUpgrades, quests, achievements, events, eras, zoneTypes, policies, tiers, weather, landmarks, features, devlog, terraform, tutorial, challenges, contracts, districts, settlementRanks, citizens, elections, milestones, seasons, orbit, figures, chronicle, scenarios, poi, doctrines);
        var settlementNames = LoadSettlementNames(Path.Combine(dataDirectory, "settlement-names.json"));
        var decorations = LoadDecorations(Path.Combine(dataDirectory, "decorations.json"), biomes);
        var fauna = LoadFauna(Path.Combine(dataDirectory, "fauna.json"), biomes);
        var vehicles = LoadVehicles(Path.Combine(dataDirectory, "vehicles.json"));
        var aircraft = LoadAircraft(Path.Combine(dataDirectory, "vehicles.json"), buildings);
        var faith = LoadFaith(Path.Combine(dataDirectory, "faith.json"), resources);
        var npcCities = LoadNpcCities(Path.Combine(dataDirectory, "npc-cities.json"), resources, buildings, settlementNames);
        var grandWork = LoadGrandWork(Path.Combine(dataDirectory, "grandwork.json"), resources, buildings, techs);

        // Galaxii zná jen Domovina: cena lodi se platí v jejích surovinách.
        var galaxy = worldId == WorldScope.HomeId
            ? LoadWorlds(Path.Combine(dataDirectory, "worlds.json"), resources, buildings)
            : WorldCatalog.Empty;
        CheckWorldNames(Path.Combine(dataDirectory, "lang"), languages, galaxy);
        CheckHazardNames(Path.Combine(dataDirectory, "lang"), languages, hazards);
        var world = _worldFile is null
            ? _homeProfile
            : BuildWorldProfile(Path.Combine(dataDirectory, "worlds", worldId, "world.json"),
                _worldFile, resources, buildings, techs, worldGen, gameplay, biomes, terraform);
        var atmosphere = PickAtmosphere(
            Path.Combine(dataDirectory, "atmospheres.json"),
            LoadAtmospheres(Path.Combine(dataDirectory, "atmospheres.json")),
            _worldFile?.Atmosphere ?? worldId);

        return new GameContent(
            biomes, resources, buildings, techs, prestige, prestigeUpgrades, quests, questsDynamic, achievements, events, eras,
            worldGen, gameplay, languages, settlementNames, decorations, fauna, devlog, zoneTypes, policies, tiers, weather, landmarks, features, ufo, ambience, terraform, tutorial, challenges, contracts, districts, settlementRanks, citizens, elections, milestones, seasons, faith, npcCities, vehicles, mods,
            grandWork, legacy, legacyUpgrades, aircraft, orbit, frontier, figures, chronicle, carillon,
            scenarios, poi, doctrines)
        {
            Networks = new NetworkCatalog(NetworkCatalog.PowerType(gameplay.Power), _networkTypes),
            World = world,
            Galaxy = galaxy,
            Atmosphere = atmosphere,
            Hazards = hazards,
        };
    }

    // ----- atmosféra -----

    /// <summary>
    /// Profily atmosféry. Chybějící soubor = jen vestavěný vzhled Domoviny
    /// (<see cref="AtmosphereProfile.Home"/>) — starší data vypadají jako dřív.
    /// </summary>
    private IReadOnlyList<AtmosphereProfile> LoadAtmospheres(string path)
    {
        if (!HasFile(path))
        {
            return Array.Empty<AtmosphereProfile>();
        }

        var file = ReadFile<AtmospheresFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);
        var result = new List<AtmosphereProfile>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Atmospheres ?? new List<AtmosphereDto>())
        {
            string id = RequireId(path, dto.Id, $"Atmosféra na pozici {result.Count}");
            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID atmosféry '{id}'.");
            }

            string owner = $"Atmosféra '{id}'";
            string particles = dto.Particles ?? "none";
            if (!AtmosphereProfile.ParticleKinds.Contains(particles))
            {
                throw new ContentLoadException(path,
                    $"{owner}: neznámé částice '{particles}' (známé: {string.Join(", ", AtmosphereProfile.ParticleKinds.OrderBy(k => k))}).");
            }

            if (dto.MorningAlpha is < 0 or > 0.5 || dto.EveningAlpha is < 0 or > 0.5)
            {
                throw new ContentLoadException(path, $"{owner}: síla ranního a večerního nádechu musí být 0–0,5 — víc už je filtr, ne světlo.");
            }

            if (dto.TintStrength is < 0 or > 1 || dto.ParticleDensity is < 0 or > 1)
            {
                throw new ContentLoadException(path, $"{owner}: 'tintStrength' a 'particleDensity' musí být 0–1.");
            }

            if (dto.Moons is < 0 or > 4)
            {
                throw new ContentLoadException(path, $"{owner}: 'moons' musí být 0–4.");
            }

            result.Add(new AtmosphereProfile(
                id,
                ParseColor(path, dto.Morning, owner), ParseColor(path, dto.Noon, owner), ParseColor(path, dto.Evening, owner),
                dto.MorningAlpha, dto.EveningAlpha,
                dto.Tint is null ? new RgbColor(255, 255, 255) : ParseColor(path, dto.Tint, owner), dto.TintStrength,
                particles, dto.ParticleDensity, dto.Aurora, dto.Moons, dto.Ring,
                dto.SecondSun is null ? null : ParseColor(path, dto.SecondSun, owner),
                dto.HudAccent is null ? AtmosphereProfile.Home.HudAccent : ParseColor(path, dto.HudAccent, owner)));
        }

        return result;
    }

    /// <summary>
    /// Profil světa: ten se jménem z <c>world.json</c> (nebo ID světa). Svět,
    /// který o profil výslovně žádá, ho mít musí; bez souboru profilů platí
    /// vestavěná Domovina.
    /// </summary>
    private AtmosphereProfile PickAtmosphere(string path, IReadOnlyList<AtmosphereProfile> profiles, string id)
    {
        foreach (var profile in profiles)
        {
            if (profile.Id == id)
            {
                return profile;
            }
        }

        if (_worldFile?.Atmosphere is { } wanted)
        {
            throw new ContentLoadException(path, $"Svět '{_worldId}' chce atmosféru '{wanted}', která neexistuje.");
        }

        foreach (var profile in profiles)
        {
            if (profile.Id == WorldScope.HomeId)
            {
                return profile; // svět bez vlastního profilu vypadá jako Domovina
            }
        }

        return AtmosphereProfile.Home;
    }

    /// <summary>
    /// Každý svět galaxie musí mít jméno, popis a jednu větu o svém pravidle —
    /// karta světa bez nich by ukázala holé klíče.
    /// </summary>
    private static void CheckWorldNames(string langDirectory, DefRegistry<LanguageDef> languages, WorldCatalog galaxy)
    {
        foreach (var language in languages.All)
        {
            foreach (var world in galaxy.Worlds)
            {
                foreach (string key in new[] { world.NameKey, world.DescriptionKey, world.RuleKey })
                {
                    if (!language.Strings.ContainsKey(key))
                    {
                        throw new ContentLoadException(langDirectory,
                            $"Jazyk '{language.Id}' nemá klíč '{key}' (svět galaxie '{world.Id}').");
                    }
                }
            }
        }
    }

    // ----- světy galaxie -----

    private string _dataDirectory = string.Empty;
    private string _worldId = WorldScope.HomeId;
    private WorldFileDto? _worldFile;
    private IReadOnlyDictionary<string, string> _substitutes = new Dictionary<string, string>();
    private HashSet<string> _withoutSystems = new(StringComparer.Ordinal);

    /// <summary>Suroviny světa (jen kolonie) — viz <see cref="WorldScope.Filter"/>.</summary>
    private IReadOnlySet<string>? _knownResources;

    /// <summary>
    /// Je soubor pro tenhle svět k dispozici? Základní soubor, nebo soubor
    /// ze složky světa — a svět ho nesmí mít vypnutý (<c>withoutSystems</c>).
    /// Volitelné mechaniky se tak dají v kolonii vypnout, aniž by se mazalo.
    /// </summary>
    private bool HasFile(string path)
    {
        if (_withoutSystems.Contains(Path.GetFileNameWithoutExtension(path)))
        {
            return false;
        }

        return File.Exists(path) || (WorldOverlayPath(path) is { } world && File.Exists(world));
    }

    /// <summary>Stejnojmenný soubor ve složce světa; <c>null</c> pro Domovinu.</summary>
    private string? WorldOverlayPath(string path)
    {
        if (_worldId == WorldScope.HomeId || _dataDirectory.Length == 0)
        {
            return null;
        }

        string relative = Path.GetRelativePath(_dataDirectory, path);
        return Path.Combine(_dataDirectory, "worlds", _worldId, relative);
    }

    /// <summary>
    /// <c>world.json</c> světa. Čte se jako první — náhrady surovin a vypnuté
    /// systémy mění, jak se čtou všechny ostatní soubory. Zbytek (přistávací
    /// modul, výbava) se validuje až nad hotovým obsahem.
    /// </summary>
    private static WorldFileDto ReadWorldFile(string dataDirectory, string worldId)
    {
        string path = Path.Combine(dataDirectory, "worlds", worldId, "world.json");
        if (!File.Exists(path))
        {
            throw new ContentLoadException(path, $"Svět '{worldId}' nemá world.json — bez něj se nedá založit.");
        }

        WorldFileDto file;
        try
        {
            file = JsonSerializer.Deserialize<WorldFileDto>(File.ReadAllText(path), JsonOptions)
                ?? throw new ContentLoadException(path, "Soubor obsahuje jen 'null'.");
        }
        catch (JsonException ex)
        {
            throw new ContentLoadException(path, $"Neplatný JSON: {ex.Message}");
        }

        CheckSchemaVersion(path, file.SchemaVersion);
        foreach (string system in file.WithoutSystems ?? new List<string>())
        {
            if (!WorldProfile.OptionalSystems.Contains(system))
            {
                throw new ContentLoadException(path,
                    $"'withoutSystems' obsahuje '{system}' — vypnout jde jen volitelné systémy: {string.Join(", ", WorldProfile.OptionalSystems.OrderBy(x => x))}.");
            }
        }

        return file;
    }

    /// <summary>
    /// Profil světa nad hotovým obsahem: všechny odkazy musí vést na obsah
    /// <b>tohohle</b> světa. A svět musí jít rozjet (viz <see cref="CheckWorldStarts"/>).
    /// </summary>
    private static WorldProfile BuildWorldProfile(
        string path, WorldFileDto dto, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings,
        DefRegistry<TechDef> techs, WorldGenCatalog worldGen, GameplayConfig gameplay,
        BiomeRegistry biomes, DefRegistry<TerraformDef> terraform)
    {
        string worldId = Path.GetFileName(Path.GetDirectoryName(path) ?? string.Empty);

        int preset = -1;
        for (int i = 0; i < worldGen.Presets.Count; i++)
        {
            if (worldGen.Presets[i].Id == dto.Preset)
            {
                preset = i;
            }
        }

        if (preset < 0)
        {
            throw new ContentLoadException(path, $"Svět '{worldId}': neznámá předvolba terénu '{dto.Preset}'.");
        }

        if (dto.LandingModule is null || !buildings.TryIndexOf(dto.LandingModule, out int landing))
        {
            throw new ContentLoadException(path, $"Svět '{worldId}': přistávací modul '{dto.LandingModule}' není budova tohoto světa.");
        }

        var kit = new List<ResourceAmount>();
        foreach (var (id, amount) in dto.StartingKit ?? new Dictionary<string, int>())
        {
            if (!resources.TryIndexOf(id, out int resource))
            {
                throw new ContentLoadException(path, $"Svět '{worldId}': startovní výbava obsahuje neznámou surovinu '{id}'.");
            }

            if (amount <= 0)
            {
                throw new ContentLoadException(path, $"Svět '{worldId}': startovní výbava '{id}' musí být kladná.");
            }

            kit.Add(new ResourceAmount(resource, amount));
        }

        var exports = new List<int>();
        foreach (string id in dto.Exports ?? new List<string>())
        {
            if (!resources.TryIndexOf(id, out int resource))
            {
                throw new ContentLoadException(path, $"Svět '{worldId}': vývoz '{id}' není surovina tohoto světa.");
            }

            exports.Add(resource);
        }

        int port = -1;
        if (dto.Port is not null && !buildings.TryIndexOf(dto.Port, out port))
        {
            throw new ContentLoadException(path, $"Svět '{worldId}': přístav '{dto.Port}' není budova tohoto světa.");
        }

        var profile = new WorldProfile(
            worldId, preset, landing, kit, exports, port,
            dto.Substitutes ?? new Dictionary<string, string>(),
            new HashSet<string>(dto.WithoutSystems ?? new List<string>(), StringComparer.Ordinal).AsReadOnlySet(),
            ParsePlatform(path, worldId, dto.Platform, biomes, terraform, buildings[landing]));
        CheckWorldStarts(path, profile, resources, buildings, techs, gameplay);
        return profile;
    }

    /// <summary>
    /// Nosná plošina: biom paluby, nástroj, který ji klade (musí mířit právě na
    /// ni), a modul, který na palubě smí přistát.
    /// </summary>
    private static PlatformDef? ParsePlatform(
        string path, string worldId, PlatformDto? dto, BiomeRegistry biomes, DefRegistry<TerraformDef> terraform,
        BuildingDef landing)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.Biome is null || !biomes.TryIndexOf(dto.Biome, out int biome) || biomes[biome].IsWater || biomes[biome].HasNoGround)
        {
            throw new ContentLoadException(path, $"Svět '{worldId}': plošina '{dto.Biome}' musí být biom se zemí (paluba).");
        }

        if (dto.Terraform is null || !terraform.TryIndexOf(dto.Terraform, out int action)
            || terraform[action].TargetBiomeIndex != biome)
        {
            throw new ContentLoadException(path,
                $"Svět '{worldId}': plošinu klade terraformace '{dto.Terraform}', a ta musí měnit oblaka právě v '{dto.Biome}'.");
        }

        if (dto.LandingRadius is < 1 or > 16)
        {
            throw new ContentLoadException(path, $"Svět '{worldId}': 'landingRadius' plošiny musí být 1–16, je {dto.LandingRadius}.");
        }

        if (!landing.IsBiomeAllowed(biome) || landing.FootprintWidth > dto.LandingRadius * 2 + 1)
        {
            throw new ContentLoadException(path,
                $"Svět '{worldId}': přistávací modul '{landing.Id}' musí stát na palubě '{dto.Biome}' a vejít se na ni.");
        }

        return new PlatformDef(biome, action, dto.LandingRadius);
    }

    /// <summary>
    /// Jde svět rozjet? S přistávacím modulem a startovní výbavou musí jít bez
    /// výzkumu postavit bydlení a vyrobit jídlo (svety-design.md 7.1). Svět,
    /// který to neumí, spadne při startu — jinak by kolonie uvízla po první
    /// minutě a hráč by nevěděl proč.
    ///
    /// <para>Počítá se pevný bod: co mám (výbava + výroba modulu), z toho
    /// postavím, co jde bez výzkumu, a to vyrábí další suroviny — dokud
    /// přibývá.</para>
    /// </summary>
    private static void CheckWorldStarts(
        string path, WorldProfile profile, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings,
        DefRegistry<TechDef> techs, GameplayConfig gameplay)
    {
        var landing = buildings[profile.LandingModuleIndex];
        if (landing.HousingCapacity <= 0)
        {
            throw new ContentLoadException(path,
                $"Svět '{profile.Id}': přistávací modul '{landing.Id}' musí dát bydlení — kolonisté musí někde spát.");
        }

        var gated = new bool[buildings.Count];
        foreach (var tech in techs.All)
        {
            foreach (int index in tech.UnlockedBuildingIndices)
            {
                gated[index] = true;
            }
        }

        var have = new bool[resources.Count];
        foreach (var item in profile.StartingKit)
        {
            have[item.ResourceIndex] = true;
        }

        void Produce(BuildingDef def)
        {
            if (def.Recipe is { } recipe && recipe.Inputs.All(input => have[input.ResourceIndex]))
            {
                foreach (var output in recipe.Outputs)
                {
                    have[output.ResourceIndex] = true;
                }
            }
        }

        Produce(landing);
        var built = new bool[buildings.Count];
        bool grew = true;
        while (grew)
        {
            grew = false;
            for (int i = 0; i < buildings.Count; i++)
            {
                var def = buildings[i];
                if (built[i] || gated[i] || !def.Buildable || def.UnlockedBy is not null || def.IsProject
                    || !def.BuildCost.All(cost => have[cost.ResourceIndex]))
                {
                    continue;
                }

                built[i] = true;
                grew = true;
                Produce(def);
            }
        }

        bool housing = false;
        for (int i = 0; i < buildings.Count; i++)
        {
            housing |= built[i] && buildings[i].HousingCapacity > 0;
        }

        if (!housing)
        {
            throw new ContentLoadException(path,
                $"Svět '{profile.Id}' nejde rozjet: bez výzkumu se z výbavy a výroby modulu nedá postavit žádné bydlení.");
        }

        int food = gameplay.FoodResourceIndex;
        if (food >= 0 && !have[food])
        {
            throw new ContentLoadException(path,
                $"Svět '{profile.Id}' nejde rozjet: bez výzkumu se nedá vyrobit jídlo ('{resources[food].Id}').");
        }
    }

    /// <summary>
    /// Světy galaxie. Chybějící soubor = hra bez galaxie (starší data, mody).
    /// Cena kolonizace se platí na Domovině, proto se validuje proti jejím surovinám.
    /// </summary>
    /// <summary>
    /// Profil Domoviny: výchozí, jen vývoz a přístav z domovského záznamu
    /// <c>worlds.json</c> (Domovina nemá vlastní <c>world.json</c>).
    /// </summary>
    private WorldProfile _homeProfile = WorldProfile.Home;

    private WorldCatalog LoadWorlds(string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings)
    {
        _homeProfile = WorldProfile.Home;
        if (!File.Exists(path))
        {
            return WorldCatalog.Empty;
        }

        var file = ReadFile<WorldsFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var trade = TradeConfig.Default;
        if (file.Trade is { } tradeDto)
        {
            if (tradeDto.TravelSecondsPerStep is < 1 or > 86_400 || tradeDto.DispatchSeconds is < 1 or > 3_600)
            {
                throw new ContentLoadException(path,
                    "'trade': 'travelSecondsPerStep' musí být 1–86 400 a 'dispatchSeconds' 1–3 600.");
            }

            trade = new TradeConfig(tradeDto.TravelSecondsPerStep, tradeDto.DispatchSeconds);
        }

        var worlds = new List<WorldDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Worlds ?? new List<WorldDto>())
        {
            string id = RequireId(path, dto.Id, $"Svět na pozici {worlds.Count}");
            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID světa '{id}'.");
            }

            bool home = id == WorldScope.HomeId;
            if (!home && !Directory.Exists(Path.Combine(Path.GetDirectoryName(path) ?? ".", "worlds", id)))
            {
                throw new ContentLoadException(path, $"Svět '{id}' nemá složku data/worlds/{id}.");
            }

            var stages = new List<ProjectStage>();
            foreach (var stage in dto.ColonyCost ?? new List<ProjectStageDto>())
            {
                stages.Add(new ProjectStage(ParseResourceAmounts(path, $"kolonizace {id}", "colonyCost", stage.Cost, resources)));
            }

            if (!home && stages.Count == 0)
            {
                throw new ContentLoadException(path, $"Svět '{id}': 'colonyCost' chybí — kolonizační loď zadarmo by nebyla projekt.");
            }

            if (!home && dto.ColonyCostGrowth < 1)
            {
                throw new ContentLoadException(path, $"Svět '{id}': 'colonyCostGrowth' musí být aspoň 1 (další kolonie nesmí zlevňovat).");
            }

            if (home)
            {
                _homeProfile = HomeTradeProfile(path, dto, resources, buildings);
            }
            else if (dto.Exports is not null || dto.Port is not null)
            {
                throw new ContentLoadException(path,
                    $"Svět '{id}': vývoz a přístav kolonie patří do data/worlds/{id}/world.json, ne do worlds.json.");
            }

            var planet = dto.Planet ?? new PlanetLookDto("#4A7A3A", "#2E5D8A", 1, false, false, false);
            worlds.Add(new WorldDef(
                id, dto.Order, Math.Max(0, dto.StarsRequired), dto.RequiresGate, stages,
                Math.Max(1, dto.ColonyCostGrowth), dto.Atmosphere ?? id,
                new PlanetLook(
                    ParseColor(path, planet.Surface, $"Planeta '{id}'"),
                    ParseColor(path, planet.Accent, $"Planeta '{id}'"),
                    planet.Size > 0 ? planet.Size : 1, planet.Bands, planet.Ring, planet.IceCaps)));
        }

        if (worlds.Count > 0 && !seen.Contains(WorldScope.HomeId))
        {
            throw new ContentLoadException(path, "Galaxie musí obsahovat Domovinu ('home').");
        }

        return new WorldCatalog(worlds, trade);
    }

    /// <summary>Vývoz a přístav Domoviny — odkazy musí vést na obsah Domoviny.</summary>
    private static WorldProfile HomeTradeProfile(
        string path, WorldDto dto, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings)
    {
        var exports = new List<int>();
        foreach (string id in dto.Exports ?? new List<string>())
        {
            if (!resources.TryIndexOf(id, out int resource))
            {
                throw new ContentLoadException(path, $"Domovina: vývoz '{id}' není surovina Domoviny.");
            }

            exports.Add(resource);
        }

        int port = -1;
        if (dto.Port is not null && !buildings.TryIndexOf(dto.Port, out port))
        {
            throw new ContentLoadException(path, $"Domovina: přístav '{dto.Port}' není budova Domoviny.");
        }

        return WorldProfile.Home with { ExportIndices = exports, PortIndex = port };
    }

    // ----- sítě -----

    /// <summary>
    /// Druhy sítí mimo elektřinu, v pořadí souboru (budovy na ně odkazují
    /// jménem). Nastaví <see cref="LoadNetworkTypes"/>.
    /// </summary>
    private IReadOnlyList<NetworkTypeDef> _networkTypes = Array.Empty<NetworkTypeDef>();

    /// <summary>
    /// Druhy sítí z <c>networks.json</c>. Chybějící soubor není chyba — svět
    /// bez vody a tepla (Domovina, starší mody) má jen elektřinu.
    /// </summary>
    private IReadOnlyList<NetworkTypeDef> LoadNetworkTypes(string path, BiomeRegistry biomes)
    {
        if (!HasFile(path))
        {
            return Array.Empty<NetworkTypeDef>();
        }

        var file = ReadFile<NetworksFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var result = new List<NetworkTypeDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Networks ?? new List<NetworkTypeDto>())
        {
            string id = RequireId(path, dto.Id, $"Síť na pozici {result.Count}");
            if (id == NetworkTypeDef.PowerId)
            {
                throw new ContentLoadException(path,
                    "Elektřina se nastavuje blokem 'power' v gameplay.json a u budov poli powerSupply/powerDemand — do networks.json nepatří.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID sítě '{id}'.");
            }

            // Stejný strop jako u elektřiny: dosah ve stovkách buněk je záplava
            // přes půl světa při každém postaveném zdroji.
            if (dto.Range is < 1 or > 64)
            {
                throw new ContentLoadException(path, $"Síť '{id}': 'range' musí být 1–64, je {dto.Range}.");
            }

            var shortage = dto.Shortage switch
            {
                null or "slowdown" => NetworkShortage.Slowdown,
                "cutoff" => NetworkShortage.Cutoff,
                _ => throw new ContentLoadException(path,
                    $"Síť '{id}': neznámý 'shortage' '{dto.Shortage}' (slowdown nebo cutoff)."),
            };

            if (shortage == NetworkShortage.Cutoff && dto.CutoffBelow is <= 0 or > 1)
            {
                throw new ContentLoadException(path,
                    $"Síť '{id}': 'cutoffBelow' musí být v (0, 1] — jinak by budova nevypadla nikdy, nebo vždycky.");
            }

            result.Add(new NetworkTypeDef(
                id, dto.Range, shortage, shortage == NetworkShortage.Cutoff ? dto.CutoffBelow : 0,
                ParseColor(path, dto.OverlayColor, $"Síť '{id}'"),
                ParseTerrainSources(path, id, dto.TerrainSources, biomes),
                ParseNetworkHousing(path, id, dto.Housing),
                ParseNetworkGround(path, id, dto.Ground, biomes),
                ParseShortageLook(path, id, dto.ShortageLook)));
        }

        return result;
    }

    /// <summary>Vzhled budovy, které síť nestačí (jinovatka na Mrazu); jen známé vzhledy.</summary>
    private static string ParseShortageLook(string path, string id, string? look)
    {
        string value = look ?? NetworkTypeDef.PlainLook;
        if (!NetworkTypeDef.ShortageLooks.Contains(value))
        {
            throw new ContentLoadException(path,
                $"Síť '{id}': neznámý 'shortageLook' '{value}' (známé: {string.Join(", ", NetworkTypeDef.ShortageLooks.OrderBy(x => x))}).");
        }

        return value;
    }

    /// <summary>Stopa sítě na zemi: barva, biomy (musí existovat, voda ne) a hustota 0–1.</summary>
    private static NetworkGround? ParseNetworkGround(string path, string id, NetworkGroundDto? dto, BiomeRegistry biomes)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.On is not { Count: > 0 })
        {
            throw new ContentLoadException(path, $"Síť '{id}': 'ground' musí říct, na kterých biomech se kreslí ('on').");
        }

        if (dto.Density is <= 0 or > 1)
        {
            throw new ContentLoadException(path, $"Síť '{id}': 'ground.density' musí být v (0, 1].");
        }

        var mask = new bool[biomes.Count];
        foreach (string name in dto.On)
        {
            if (!biomes.TryIndexOf(name, out int biome))
            {
                throw new ContentLoadException(path, $"Síť '{id}': 'ground' odkazuje na neexistující biom '{name}'.");
            }

            if (biomes[biome].IsWater)
            {
                throw new ContentLoadException(path, $"Síť '{id}': 'ground' na vodě ('{name}') nemá co zazelenat.");
            }

            mask[biome] = true;
        }

        return new NetworkGround(ParseColor(path, dto.Color, $"Síť '{id}', ground"), mask, dto.Density);
    }

    /// <summary>Přírodní zdroje sítě: biom musí existovat a dodávat rozumně.</summary>
    private static IReadOnlyList<TerrainSource>? ParseTerrainSources(
        string path, string id, List<TerrainSourceDto>? dtos, BiomeRegistry biomes)
    {
        if (dtos is not { Count: > 0 })
        {
            return null;
        }

        var result = new List<TerrainSource>(dtos.Count);
        foreach (var dto in dtos)
        {
            if (dto.Biome is null || !biomes.TryIndexOf(dto.Biome, out int biome))
            {
                throw new ContentLoadException(path, $"Síť '{id}': přírodní zdroj odkazuje na neexistující biom '{dto.Biome}'.");
            }

            // Buňka má 64 dlaždic: víc než 100 na dlaždici by z jedné oázy
            // udělalo zdroj pro půl světa.
            if (dto.SupplyPerTile is <= 0 or > 100)
            {
                throw new ContentLoadException(path, $"Síť '{id}', zdroj '{dto.Biome}': 'supplyPerTile' musí být v (0, 100].");
            }

            result.Add(new TerrainSource(biome, dto.SupplyPerTile));
        }

        return result;
    }

    /// <summary>Dopad nedostatku sítě na bydlení; oba postihy 0–1.</summary>
    private static NetworkHousing? ParseNetworkHousing(string path, string id, NetworkHousingDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.GrowthPenalty is < 0 or > 1 || dto.HappinessPenalty is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"Síť '{id}': 'housing' — growthPenalty i happinessPenalty musí být 0–1.");
        }

        return new NetworkHousing(dto.GrowthPenalty, dto.HappinessPenalty);
    }

    /// <summary>
    /// Sítě, které budova dodává, chce nebo přenáší. Elektřina tu nesmí být —
    /// má svá stará pole a dvojí zápis by se rozešel.
    /// </summary>
    private IReadOnlyList<NetworkUse>? ParseNetworks(string path, string id, Dictionary<string, NetworkUseDto>? dto)
    {
        if (dto is null || dto.Count == 0)
        {
            return null;
        }

        var result = new List<NetworkUse>(dto.Count);
        foreach (var (networkId, use) in dto)
        {
            if (networkId == NetworkTypeDef.PowerId)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': elektřina se píše do 'powerSupply'/'powerDemand', ne do 'networks'.");
            }

            int index = -1;
            for (int i = 0; i < _networkTypes.Count; i++)
            {
                if (_networkTypes[i].Id == networkId)
                {
                    index = i + 1; // index 0 je elektřina
                    break;
                }
            }

            if (index < 0)
            {
                throw new ContentLoadException(path, $"Budova '{id}' odkazuje na neexistující síť '{networkId}'.");
            }

            if (use.Supply is < 0 or > 1_000_000 || use.Demand is < 0 or > 1_000_000 || use.Relay is < 0 or > 64)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}', síť '{networkId}': supply a demand 0–1 000 000, relay 0–64.");
            }

            if (use.Supply == 0 && use.Demand == 0 && use.Relay == 0)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}', síť '{networkId}': nic nedodává, nechce ani nepřenáší — překlep?");
            }

            if (use.CutoffBelow is < 0 or > 1 || (use.CutoffBelow > 0 && use.Demand == 0))
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}', síť '{networkId}': 'cutoffBelow' musí být 0–1 a dává smysl jen u budovy, která síť chce.");
            }

            result.Add(new NetworkUse(index, use.Supply, use.Demand, use.Relay, use.CutoffBelow));
        }

        return result;
    }

    // ----- cizí města -----

    /// <summary>
    /// Načte pravidla soužití s cizími městy. Chybějící soubor není chyba —
    /// mechanika je volitelná a hra (i starší mody) musí naběhnout bez ní.
    /// </summary>
    private NpcCityCatalog LoadNpcCities(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings,
        IReadOnlyList<string> settlementNames)
    {
        if (!HasFile(path))
        {
            return NpcCityCatalog.Empty;
        }

        var file = ReadFile<NpcCitiesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var archetypes = new List<NpcCityArchetype>();
        foreach (var dto in file.Archetypes ?? new List<NpcArchetypeDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Druh cizího města bez 'id'.");
            }

            // Z čeho město stojí. Odkaz na neexistující budovu je chyba obsahu —
            // fail-fast při startu, ne prázdné město po hodině hraní.
            var palette = new List<int>();
            foreach (string buildingId in dto.Buildings ?? new List<string>())
            {
                if (!buildings.TryIndexOf(buildingId.Trim(), out int buildingIndex))
                {
                    throw new ContentLoadException(path,
                        $"Cizí město '{id}' staví z neexistující budovy '{buildingId}'.");
                }

                palette.Add(buildingIndex);
            }

            archetypes.Add(new NpcCityArchetype(
                id,
                ParseColor(path, dto.MapColor, $"cizí město '{id}'"),
                Math.Max(0, dto.Population),
                ParseResourceAmounts(path, id, "trade", dto.Trade, resources),
                palette));
        }

        // Jména se berou ze STEJNÉ množiny jako hráčova sídla. Vlastní seznam
        // dělal z cizích měst jiný svět; sdílená množina je drží ve stejném.
        var names = settlementNames;
        if (archetypes.Count > 0 && names.Count == 0)
        {
            throw new ContentLoadException(path, "Cizí města nemají odkud vzít jména (settlement-names.json je prázdný).");
        }

        return new NpcCityCatalog(
            ParseResourceAmounts(path, "npc", "giftCost", file.GiftCost, resources),
            Math.Max(0, file.GiftRelation),
            ParseResourceAmounts(path, "npc", "roadCost", file.RoadCost, resources),
            (int)Math.Round(file.TradeIntervalSeconds * 10),
            Math.Clamp(file.BuyRelation, 0, 100),
            ParseResourceAmounts(path, "npc", "buyCost", file.BuyCost, resources),
            Math.Max(1, file.SurroundRadius),
            Math.Max(1, file.SurroundBuildings),
            Math.Max(0, file.TradeRelation),
            Math.Max(0.0, file.CaravanBonusAtFullRelation),
            new DefRegistry<NpcCityArchetype>(archetypes, a => a.Id, "cizí město", allowEmpty: true),
            names,
            ParseDemandSpike(path, file.DemandSpike));
    }

    /// <summary>
    /// Tržní konjunktura. Chybějící blok není chyba — bez něj se ceny nehýbou
    /// a obchod se chová jako dřív.
    /// </summary>
    private static DemandSpike? ParseDemandSpike(string path, DemandSpikeDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.IntervalSeconds <= 0)
        {
            throw new ContentLoadException(path, "'demandSpike.intervalSeconds' musí být kladné.");
        }

        // Konjunktura delší než okno by nikdy neskončila — a „pořád lepší cena"
        // není konjunktura, jen jiná cena.
        if (dto.DurationSeconds <= 0 || dto.DurationSeconds >= dto.IntervalSeconds)
        {
            throw new ContentLoadException(
                path,
                $"'demandSpike.durationSeconds' musí být mezi 0 a 'intervalSeconds' ({dto.IntervalSeconds}), "
                + $"je {dto.DurationSeconds}.");
        }

        if (dto.ChancePercent is < 0 or > 100)
        {
            throw new ContentLoadException(path, $"'demandSpike.chancePercent' má být 0–100, je {dto.ChancePercent}.");
        }

        if (dto.Multiplier <= 1.0)
        {
            throw new ContentLoadException(
                path, $"'demandSpike.multiplier' musí být větší než 1, je {dto.Multiplier} — jinak není co slavit.");
        }

        return new DemandSpike(
            (int)Math.Round(dto.IntervalSeconds * Simulation.TicksPerSecond),
            (int)Math.Round(dto.DurationSeconds * Simulation.TicksPerSecond),
            dto.ChancePercent,
            dto.Multiplier);
    }

    // ----- víra -----

    /// <summary>
    /// Načte modlitby. Chybějící soubor <b>není chyba</b> — víra je volitelná
    /// mechanika a hra bez ní musí naběhnout (a všechny starší mody taky).
    /// </summary>
    /// <summary>
    /// Načte Velké dílo. Chybějící soubor <b>není chyba</b> — je to volitelná
    /// mechanika a hra bez ní běží dál (stejně jako víra).
    /// </summary>
    /// <summary>
    /// Načte významné osobnosti. Chybějící soubor není chyba — mechanika je
    /// volitelná a hra (i starší mody) musí naběhnout bez ní.
    /// </summary>
    private FigureCatalog LoadFigures(
        string path, DefRegistry<BuildingDef> buildings, IReadOnlyList<MilestoneDef> milestones)
    {
        if (!HasFile(path))
        {
            return FigureCatalog.Empty;
        }

        var file = ReadFile<FiguresFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var figures = new List<FigureDef>();
        foreach (var dto in file.Figures ?? new List<FigureDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Osobnost bez 'id'.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Osobnost '{id}' je v datech dvakrát.");
            }

            string effect = dto.Effect?.Trim() ?? string.Empty;

            // Tentýž slovník efektů jako Vzestup a družice — jedna soustava
            // násobičů, ne tři. Překlep by jinak tiše nedělal nic.
            if (!KnownPrestigeEffects.Contains(effect))
            {
                throw new ContentLoadException(
                    path, $"Osobnost '{id}': neznámý efekt '{effect}' (známé: {string.Join(", ", KnownPrestigeEffects)}).");
            }

            if (dto.Magnitude <= 0)
            {
                throw new ContentLoadException(path, $"Osobnost '{id}': 'magnitude' musí být kladná.");
            }

            // Osobnost, která žije nula vteřin, se narodí a hned zemře —
            // hráč by z ní viděl leda dva toasty za sebou.
            if (dto.LifeSeconds <= 0)
            {
                throw new ContentLoadException(path, $"Osobnost '{id}': 'lifeSeconds' musí být kladné.");
            }

            int milestone = -1;
            if (!string.IsNullOrWhiteSpace(dto.Milestone))
            {
                string wanted = dto.Milestone.Trim();
                for (int i = 0; i < milestones.Count; i++)
                {
                    if (string.Equals(milestones[i].Id, wanted, StringComparison.Ordinal))
                    {
                        milestone = i;
                        break;
                    }
                }

                if (milestone < 0)
                {
                    throw new ContentLoadException(
                        path, $"Osobnost '{id}' se váže na neexistující milník '{dto.Milestone}'.");
                }
            }

            int statue = -1;
            if (!string.IsNullOrWhiteSpace(dto.Statue) && !buildings.TryIndexOf(dto.Statue.Trim(), out statue))
            {
                throw new ContentLoadException(
                    path, $"Osobnost '{id}' odkazuje na neexistující sochu '{dto.Statue}'.");
            }

            figures.Add(new FigureDef(
                id, effect, dto.Magnitude,
                // V datech vteřiny, v simulaci tiky: „žije dvacet minut" napíše
                // autor obsahu správně, „žije 12000 tiků" dřív nebo později ne.
                (long)Math.Round(dto.LifeSeconds * Simulation.TicksPerSecond),
                milestone, statue));
        }

        return new FigureCatalog(figures);
    }

    /// <summary>
    /// Načte doktríny. Chybějící soubor není chyba — bez nich se hra chová
    /// přesně jako dřív.
    /// </summary>
    private DoctrineCatalog LoadDoctrines(string path)
    {
        if (!HasFile(path))
        {
            return DoctrineCatalog.Empty;
        }

        var file = ReadFile<DoctrinesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var doctrines = new List<DoctrineDef>();
        foreach (var dto in file.Doctrines ?? new List<DoctrineDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Doktrína bez 'id'.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Doktrína '{id}' je v datech dvakrát.");
            }

            doctrines.Add(new DoctrineDef(id, LoadDoctrineNodes(path, id, dto.Nodes)));
        }

        return new DoctrineCatalog(doctrines);
    }

    private static IReadOnlyList<DoctrineNodeDef> LoadDoctrineNodes(
        string path, string doctrineId, List<DoctrineNodeDto>? dtos)
    {
        var raw = dtos ?? new List<DoctrineNodeDto>();
        if (raw.Count == 0)
        {
            throw new ContentLoadException(path, $"Doktrína '{doctrineId}' nemá žádné uzly.");
        }

        // Nejdřív jména, teprve pak prerekvizity: uzel smí odkazovat i na ten,
        // který v souboru leží níž, a bez dvou průchodů by to byla chyba pořadí
        // řádků, ne obsahu.
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < raw.Count; i++)
        {
            string nodeId = raw[i].Id?.Trim() ?? string.Empty;
            if (nodeId.Length == 0)
            {
                throw new ContentLoadException(path, $"Doktrína '{doctrineId}': uzel bez 'id'.");
            }

            if (!order.TryAdd(nodeId, i))
            {
                throw new ContentLoadException(path, $"Doktrína '{doctrineId}': uzel '{nodeId}' je dvakrát.");
            }
        }

        var nodes = new List<DoctrineNodeDef>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            var dto = raw[i];
            string nodeId = dto.Id!.Trim();
            string effect = dto.Effect?.Trim() ?? string.Empty;

            // Tentýž slovník jako Vzestup — jedna soustava násobičů, ne dvě.
            if (!KnownPrestigeEffects.Contains(effect))
            {
                throw new ContentLoadException(
                    path,
                    $"Doktrína '{doctrineId}', uzel '{nodeId}': neznámý efekt '{effect}' "
                    + $"(známé: {string.Join(", ", KnownPrestigeEffects)}).");
            }

            if (dto.Magnitude <= 0)
            {
                throw new ContentLoadException(
                    path, $"Doktrína '{doctrineId}', uzel '{nodeId}': 'magnitude' musí být kladná.");
            }

            if (dto.Cost <= 0)
            {
                throw new ContentLoadException(
                    path, $"Doktrína '{doctrineId}', uzel '{nodeId}': 'cost' musí být kladná.");
            }

            var prerequisites = new List<int>();
            foreach (string requires in dto.Requires ?? new List<string>())
            {
                if (!order.TryGetValue(requires.Trim(), out int index))
                {
                    throw new ContentLoadException(
                        path,
                        $"Doktrína '{doctrineId}', uzel '{nodeId}' vyžaduje neexistující uzel '{requires}'.");
                }

                // Uzel, který vyžaduje sám sebe, by se nedal koupit nikdy —
                // a hráč by celou hru koukal na zamčenou ikonu bez důvodu.
                if (index == i)
                {
                    throw new ContentLoadException(
                        path, $"Doktrína '{doctrineId}', uzel '{nodeId}' vyžaduje sám sebe.");
                }

                prerequisites.Add(index);
            }

            nodes.Add(new DoctrineNodeDef(nodeId, effect, dto.Magnitude, dto.Cost, prerequisites));
        }

        return nodes;
    }

    /// <summary>
    /// Načte anomálie a relikvie. Chybějící soubor není chyba — bez nich
    /// v mapě prostě nic neleží.
    /// </summary>
    private PoiCatalog LoadPointsOfInterest(
        string path, DefRegistry<Resource> resources, BiomeRegistry biomes)
    {
        if (!HasFile(path))
        {
            return PoiCatalog.Empty;
        }

        var file = ReadFile<PoiFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.RegionTiles < 8)
        {
            throw new ContentLoadException(
                path, $"'regionTiles' má být aspoň 8, je {file.RegionTiles} — jinak by byla mapa poseta anomáliemi.");
        }

        if (file.ChancePercent is < 0 or > 100)
        {
            throw new ContentLoadException(path, $"'chancePercent' má být 0–100, je {file.ChancePercent}.");
        }

        var relics = new List<PoiRelicDef>();
        var relicIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Relics ?? new List<PoiRelicDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Relikvie bez 'id'.");
            }

            if (!relicIds.Add(id))
            {
                throw new ContentLoadException(path, $"Relikvie '{id}' je v datech dvakrát.");
            }

            string effect = dto.Effect?.Trim() ?? string.Empty;

            // Tentýž slovník jako Vzestup: relikvie je trvalý bonus, ne vlastní
            // soustava. Překlep by jinak tiše nedělal nic.
            if (!KnownPrestigeEffects.Contains(effect))
            {
                throw new ContentLoadException(
                    path, $"Relikvie '{id}': neznámý efekt '{effect}' (známé: {string.Join(", ", KnownPrestigeEffects)}).");
            }

            if (dto.Magnitude <= 0)
            {
                throw new ContentLoadException(path, $"Relikvie '{id}': 'magnitude' musí být kladná.");
            }

            relics.Add(new PoiRelicDef(id, effect, dto.Magnitude));
        }

        var kinds = new List<PoiDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Kinds ?? new List<PoiKindDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Anomálie bez 'id'.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Anomálie '{id}' je v datech dvakrát.");
            }

            var mask = new bool[biomes.Count];
            foreach (string biomeId in dto.Biomes ?? new List<string>())
            {
                int index = biomes.IndexOf(biomeId.Trim());
                if (index < 0)
                {
                    throw new ContentLoadException(
                        path, $"Anomálie '{id}' odkazuje na neexistující biom '{biomeId}'.");
                }

                mask[index] = true;
            }

            // Anomálie bez biomu by se nikdy nikde neobjevila — a přišlo by se
            // na to až tím, že ji nikdo za celou hru nepotká.
            if (Array.IndexOf(mask, true) < 0)
            {
                throw new ContentLoadException(path, $"Anomálie '{id}' nemá žádný povolený biom.");
            }

            if (dto.DurationSeconds <= 0)
            {
                throw new ContentLoadException(path, $"Anomálie '{id}': 'durationSeconds' musí být kladné.");
            }

            var rewards = new List<PoiRewardDef>();
            foreach (var reward in dto.Rewards ?? new List<PoiRewardDto>())
            {
                if (reward.Weight <= 0)
                {
                    throw new ContentLoadException(
                        path, $"Anomálie '{id}': odměna s vahou {reward.Weight} by nikdy nepadla.");
                }

                int relicIndex = -1;
                if (!string.IsNullOrWhiteSpace(reward.Relic))
                {
                    relicIndex = relics.FindIndex(r => string.Equals(r.Id, reward.Relic.Trim(), StringComparison.Ordinal));
                    if (relicIndex < 0)
                    {
                        throw new ContentLoadException(
                            path, $"Anomálie '{id}' slibuje neexistující relikvii '{reward.Relic}'.");
                    }
                }

                rewards.Add(new PoiRewardDef(
                    reward.Weight,
                    ParseResourceAmounts(path, id, "rewards.resources", reward.Resources, resources),
                    relicIndex));
            }

            if (rewards.Count == 0)
            {
                throw new ContentLoadException(path, $"Anomálie '{id}' nemá žádnou odměnu — nemá smysl tam chodit.");
            }

            kinds.Add(new PoiDef(
                id,
                mask,
                dto.MinDistance,
                ParseResourceAmounts(path, id, "cost", dto.Cost, resources),
                (long)Math.Round(dto.DurationSeconds * Simulation.TicksPerSecond),
                rewards));
        }

        return new PoiCatalog(kinds, relics, file.RegionTiles, file.ChancePercent);
    }

    /// <summary>
    /// Načte scénáře. Chybějící soubor není chyba — bez nich se jen nenabídne
    /// režim, volná hra běží dál.
    /// </summary>
    private ScenarioCatalog LoadScenarios(
        string path,
        BiomeRegistry biomes,
        DefRegistry<Resource> resources,
        DefRegistry<BuildingDef> buildings,
        DefRegistry<TechDef> techs,
        WorldGenCatalog worldGen)
    {
        if (!HasFile(path))
        {
            return ScenarioCatalog.Empty;
        }

        var file = ReadFile<ScenariosFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var scenarios = new List<ScenarioDef>();
        foreach (var dto in file.Scenarios ?? new List<ScenarioDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Scénář bez 'id'.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Scénář '{id}' je v datech dvakrát.");
            }

            // Bez cíle to není scénář, ale jen jinak nastavená volná hra —
            // a hráč by čekal konec, který nikdy nepřijde.
            if (dto.Goal is null)
            {
                throw new ContentLoadException(path, $"Scénář '{id}' nemá cíl ('goal').");
            }

            int preset = -1;
            if (!string.IsNullOrWhiteSpace(dto.Preset))
            {
                preset = IndexOfPreset(worldGen, dto.Preset.Trim());
                if (preset < 0)
                {
                    throw new ContentLoadException(
                        path, $"Scénář '{id}' odkazuje na neexistující preset '{dto.Preset}'.");
                }
            }

            if (dto.TimeLimitSeconds < 0)
            {
                throw new ContentLoadException(
                    path, $"Scénář '{id}': 'timeLimitSeconds' nesmí být záporné.");
            }

            var rules = new List<ScenarioRule>();
            foreach (string name in dto.Rules ?? new List<string>())
            {
                if (!Enum.TryParse<ScenarioRule>(name?.Trim(), ignoreCase: true, out var rule))
                {
                    throw new ContentLoadException(
                        path,
                        $"Scénář '{id}': neznámé pravidlo '{name}' "
                        + $"(známá: {string.Join(", ", Enum.GetNames(typeof(ScenarioRule)))}).");
                }

                rules.Add(rule);
            }

            if (string.Equals(id, ChallengeRewards.AllChallengesId, StringComparison.Ordinal))
            {
                throw new ContentLoadException(
                    path, $"Scénář se nesmí jmenovat '{id}' — to jméno znamená „všechny výzvy“ v 'unlockedBy'.");
            }

            int biome = ParseScenarioBiome(path, id, dto.Biome, rules.Contains(ScenarioRule.SingleBiome), biomes);

            scenarios.Add(new ScenarioDef(
                id,
                dto.Seed,
                preset,
                ParseGameplayOverride(path, id, dto.Gameplay),
                ParseResourceAmounts(path, id, "startingResources", dto.StartingResources, resources),
                ParseCondition(path, $"scénář '{id}' (goal)", dto.Goal, resources, buildings, techs),
                ParseFailCondition(path, id, dto.FailBelow, resources, buildings, techs),
                dto.TimeLimitSeconds,
                rules,
                biome));
        }

        return new ScenarioCatalog(scenarios);
    }

    /// <summary>
    /// Biom pro pravidlo <c>singleBiome</c>. Pravidlo bez biomu i biom bez
    /// pravidla jsou chyba v datech: první by nevědělo, čím svět zaplnit, druhé
    /// by tiše nic nedělalo. Voda jako „jediný biom" nedává smysl — na ní se
    /// nedá stavět.
    /// </summary>
    private static int ParseScenarioBiome(string path, string id, string? biomeId, bool singleBiome, BiomeRegistry biomes)
    {
        bool hasBiome = !string.IsNullOrWhiteSpace(biomeId);
        if (singleBiome != hasBiome)
        {
            throw new ContentLoadException(path, singleBiome
                ? $"Scénář '{id}': pravidlo 'singleBiome' potřebuje pole 'biome'."
                : $"Scénář '{id}': pole 'biome' platí jen s pravidlem 'singleBiome'.");
        }

        if (!hasBiome)
        {
            return -1;
        }

        for (int i = 0; i < biomes.Count; i++)
        {
            if (string.Equals(biomes[i].Id, biomeId!.Trim(), StringComparison.Ordinal))
            {
                if (biomes[i].IsWater)
                {
                    throw new ContentLoadException(path, $"Scénář '{id}': biom '{biomeId}' je voda, souš z něj být nemůže.");
                }

                return i;
            }
        }

        throw new ContentLoadException(path, $"Scénář '{id}' odkazuje na neexistující biom '{biomeId}'.");
    }

    /// <summary>
    /// Podmínka prohry. Vlastní parser, protože se čte obráceně („metrika ≤
    /// práh") a smí mít práh nula — „lidí klesne na nulu" je ta nejběžnější
    /// prohra a <see cref="ParseCondition"/> by ji odmítl.
    /// </summary>
    private GoalCondition? ParseFailCondition(
        string path, string id, GoalConditionDto? dto,
        DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        if (dto is null)
        {
            return null;
        }

        var (kind, param) = ParseMetric(
            path, $"scénář '{id}' (failBelow)", dto.Metric, dto.Resource, dto.Building, dto.Tech,
            resources, buildings, techs);

        if (dto.Target < 0)
        {
            throw new ContentLoadException(
                path, $"Scénář '{id}': 'failBelow.target' nesmí být záporný, je {dto.Target}.");
        }

        return new GoalCondition(kind, param, dto.Target);
    }

    private static GameplayOverride ParseGameplayOverride(string path, string id, GameplayOverrideDto? dto)
    {
        if (dto is null)
        {
            return GameplayOverride.None;
        }

        if (dto.StartingPopulation is < 0)
        {
            throw new ContentLoadException(path, $"Scénář '{id}': 'startingPopulation' nesmí být záporná.");
        }

        if (dto.BaseHousingCapacity is < 0)
        {
            throw new ContentLoadException(path, $"Scénář '{id}': 'baseHousingCapacity' nesmí být záporná.");
        }

        // Záporný růst by znamenal město, které se samo vylidňuje bez ohledu
        // na jídlo — a to už je jiná mechanika, ne jiné číslo.
        if (dto.PopulationGrowthPerSecond is < 0)
        {
            throw new ContentLoadException(path, $"Scénář '{id}': 'populationGrowthPerSecond' nesmí být záporný.");
        }

        if (dto.FoodPerPersonPerSecond is < 0)
        {
            throw new ContentLoadException(path, $"Scénář '{id}': 'foodPerPersonPerSecond' nesmí být záporná.");
        }

        return new GameplayOverride(
            dto.StartingPopulation, dto.BaseHousingCapacity,
            dto.PopulationGrowthPerSecond, dto.FoodPerPersonPerSecond);
    }

    private static int IndexOfPreset(WorldGenCatalog worldGen, string id)
    {
        for (int i = 0; i < worldGen.Presets.Count; i++)
        {
            if (string.Equals(worldGen.Presets[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Načte nastavení zvonohry. Chybějící soubor není chyba — je to ozdoba,
    /// ne mechanika, na které by hra stála.
    /// </summary>
    private CarillonConfig LoadCarillon(string path, DefRegistry<BuildingDef> buildings)
    {
        if (!HasFile(path))
        {
            return CarillonConfig.Disabled;
        }

        var file = ReadFile<CarillonFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (string.IsNullOrWhiteSpace(file.Building))
        {
            throw new ContentLoadException(path, "Zvonohra nemá vyplněnou budovu ('building').");
        }

        if (!buildings.TryIndexOf(file.Building.Trim(), out int buildingIndex))
        {
            throw new ContentLoadException(path, $"Zvonohra odkazuje na neexistující budovu '{file.Building}'.");
        }

        if (file.BaseFrequency is < 20 or > 8000)
        {
            throw new ContentLoadException(
                path, $"Zvonohra: 'baseFrequency' má být 20–8000 Hz, je {file.BaseFrequency}.");
        }

        if (file.NoteSeconds is <= 0 or > 5)
        {
            throw new ContentLoadException(
                path, $"Zvonohra: 'noteSeconds' má být 0–5 s, je {file.NoteSeconds}.");
        }

        // Výchozí melodie je obsah, ne kód: kdyby seděla v kódu, nešla by
        // změnit modem a zvonohra by ve všech hrách začínala stejně.
        var tune = file.DefaultTune ?? new List<int>();
        foreach (int note in tune)
        {
            if (note < Carillon.Rest || note >= Carillon.Degrees)
            {
                throw new ContentLoadException(
                    path,
                    $"Zvonohra: tón {note} je mimo stupnici "
                    + $"({Carillon.Rest} = pauza, jinak 0–{Carillon.Degrees - 1}).");
            }
        }

        return new CarillonConfig(buildingIndex, tune, file.BaseFrequency, file.NoteSeconds);
    }

    /// <summary>
    /// Načte šablony vět kroniky. Chybějící soubor není chyba — kronika je
    /// nadstavba nad časosběrem a hra bez ní běží dál.
    /// </summary>
    private ChronicleCatalog LoadChronicle(string path)
    {
        if (!HasFile(path))
        {
            return ChronicleCatalog.Empty;
        }

        var file = ReadFile<ChronicleFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var lines = new List<ChronicleTemplateDef>();
        foreach (var dto in file.Lines ?? new List<ChronicleTemplateDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Věta kroniky bez 'id'.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Věta kroniky '{id}' je v datech dvakrát.");
            }

            // Okamžik pozná kód, ne data — překlep by jinak znamenal větu,
            // která se nikdy nenapíše, a nic by to nenahlásilo.
            if (!Enum.TryParse<ChronicleMoment>(dto.Moment?.Trim(), ignoreCase: true, out var moment))
            {
                throw new ContentLoadException(
                    path,
                    $"Věta kroniky '{id}': neznámý okamžik '{dto.Moment}' "
                    + $"(známé: {string.Join(", ", Enum.GetNames(typeof(ChronicleMoment)))}).");
            }

            // Spokojenost i špína jsou podíly 0–1. Práh 50 by znamenal větu,
            // která se nikdy nespustí — a to se pozná až po hodinách hraní.
            if (moment is ChronicleMoment.Hardship or ChronicleMoment.Pollution
                && dto.Threshold is < 0 or > 1)
            {
                throw new ContentLoadException(
                    path, $"Věta kroniky '{id}': 'threshold' je podíl 0–1, je {dto.Threshold}.");
            }

            lines.Add(new ChronicleTemplateDef(id, moment, dto.Threshold));
        }

        return new ChronicleCatalog(lines);
    }

    /// <summary>
    /// Načte pravidla obrany. Chybějící soubor není chyba — režim je volitelný
    /// a hra (i starší mody) musí naběhnout bez něj.
    /// </summary>
    private FrontierConfig LoadFrontier(string path)
    {
        if (!HasFile(path))
        {
            return FrontierConfig.Disabled;
        }

        var file = ReadFile<FrontierFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var attackers = new List<AttackerDef>();
        foreach (var dto in file.Attackers ?? new List<AttackerDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Útočník bez 'id'.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Útočník '{id}' je v datech dvakrát.");
            }

            if (dto.Health <= 0)
            {
                throw new ContentLoadException(path, $"Útočník '{id}': 'health' musí být kladné.");
            }

            // Nulová rychlost = útočník, který se nikdy nikam nedostane. Vlna by
            // pak nikdy neskončila a tikala by donekonečna.
            if (dto.Speed <= 0)
            {
                throw new ContentLoadException(path, $"Útočník '{id}': 'speed' musí být kladná, jinak se nikdy nedojde k městu.");
            }

            attackers.Add(new AttackerDef(
                id,
                string.IsNullOrWhiteSpace(dto.Sprite) ? $"attacker.{id}" : dto.Sprite.Trim(),
                dto.Health,
                dto.Speed,
                Math.Max(0, dto.Damage),
                Math.Max(1, dto.AttackIntervalTicks)));
        }

        var waves = new List<IReadOnlyList<WaveEntry>>();
        foreach (var wave in file.Waves ?? new List<List<WaveEntryDto>>())
        {
            var entries = new List<WaveEntry>();
            foreach (var entry in wave)
            {
                int index = attackers.FindIndex(a => string.Equals(a.Id, entry.Attacker?.Trim(), StringComparison.Ordinal));
                if (index < 0)
                {
                    throw new ContentLoadException(path, $"Vlna odkazuje na neexistujícího útočníka '{entry.Attacker}'.");
                }

                if (entry.Count <= 0)
                {
                    throw new ContentLoadException(path, $"Vlna s '{entry.Attacker}': 'count' musí být kladný.");
                }

                entries.Add(new WaveEntry(index, entry.Count));
            }

            if (entries.Count == 0)
            {
                throw new ContentLoadException(path, "Prázdná vlna — nikdo by nepřišel a rozvrh by se tiše posunul.");
            }

            waves.Add(entries);
        }

        if (attackers.Count > 0 && waves.Count == 0)
        {
            throw new ContentLoadException(path, "Jsou definovaní útočníci, ale žádná vlna je nepošle.");
        }

        double growth = file.StrengthGrowth <= 0 ? 1.0 : file.StrengthGrowth;
        if (growth is < 1.0 or > 5.0)
        {
            throw new ContentLoadException(path, $"'strengthGrowth' musí být 1–5, je {growth}.");
        }

        if (waves.Count > 0 && file.WaveIntervalTicks <= 0)
        {
            throw new ContentLoadException(path, "'waveIntervalTicks' musí být kladný, jinak přijdou všechny vlny naráz.");
        }

        // Strop živých útočníků drží tik i paměť v mezích (viz FrontierConfig).
        // Nula nebo obří číslo by ho vyřadily, proto rozsah, ne jen kladnost.
        int maxAlive = file.MaxAttackersAlive ?? FrontierConfig.DefaultMaxAttackersAlive;
        if (maxAlive is < 1 or > 20_000)
        {
            throw new ContentLoadException(path, $"'maxAttackersAlive' musí být 1–20000, je {maxAlive}.");
        }

        return new FrontierConfig(
            Math.Max(0, file.FirstWaveTick),
            file.WaveIntervalTicks,
            growth,
            Math.Max(8, file.SpawnDistance),
            Math.Max(1, file.RepairTicks),
            attackers,
            waves,
            maxAlive);
    }

    /// <summary>
    /// Načte oběžnou dráhu. Chybějící soubor není chyba — vrstva je volitelná
    /// a hra (i starší mody) musí naběhnout bez ní.
    /// </summary>
    private OrbitCatalog LoadOrbit(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings)
    {
        if (!HasFile(path))
        {
            return OrbitCatalog.Empty;
        }

        var file = ReadFile<OrbitFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var satellites = new List<SatelliteDef>();
        foreach (var dto in file.Satellites ?? new List<SatelliteDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Družice bez 'id'.");
            }

            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Družice '{id}' je v datech dvakrát.");
            }

            string effect = dto.Effect?.Trim() ?? string.Empty;

            // Družice sahají na tytéž násobiče jako Vzestup a Velké dílo, takže
            // i slovník je společný — jinak by překlep tiše nedělal nic a hráč
            // by platil miliardy za družici bez efektu.
            if (!KnownPrestigeEffects.Contains(effect))
            {
                throw new ContentLoadException(
                    path, $"Družice '{id}': neznámý efekt '{effect}' (známé: {string.Join(", ", KnownPrestigeEffects)}).");
            }

            if (dto.Magnitude <= 0)
            {
                throw new ContentLoadException(path, $"Družice '{id}': 'magnitude' musí být kladná.");
            }

            var cost = ParseResourceAmounts(path, id, "cost", dto.Cost, resources);
            if (cost.Count == 0)
            {
                throw new ContentLoadException(path, $"Družice '{id}' nic nestojí — koncová meta zadarmo není meta.");
            }

            if (dto.MaxCount <= 0)
            {
                throw new ContentLoadException(path, $"Družice '{id}': 'maxCount' musí být aspoň 1.");
            }

            if (dto.BuildTicks <= 0)
            {
                throw new ContentLoadException(path, $"Družice '{id}': 'buildTicks' musí být kladné — start má trvat.");
            }

            double growth = dto.CostGrowth <= 0 ? 1.0 : dto.CostGrowth;
            if (growth is < 1.0 or > 10.0)
            {
                throw new ContentLoadException(path, $"Družice '{id}': 'costGrowth' musí být 1–10, je {growth}.");
            }

            satellites.Add(new SatelliteDef(
                id,
                string.IsNullOrWhiteSpace(dto.Sprite) ? $"orbit.{id}" : dto.Sprite.Trim(),
                cost,
                growth,
                dto.BuildTicks,
                effect,
                dto.Magnitude,
                dto.MaxCount,
                Math.Clamp(dto.Altitude, 0.1, 1.0),
                dto.Speed));
        }

        int launchSite = -1;
        if (!string.IsNullOrWhiteSpace(file.LaunchBuilding)
            && !buildings.TryIndexOf(file.LaunchBuilding.Trim(), out launchSite))
        {
            throw new ContentLoadException(
                path, $"Orbita odkazuje na neexistující kosmodrom '{file.LaunchBuilding}'.");
        }

        return new OrbitCatalog(satellites, launchSite);
    }

    private GrandWorkConfig LoadGrandWork(
        string path,
        DefRegistry<Resource> resources,
        DefRegistry<BuildingDef> buildings,
        DefRegistry<TechDef> techs)
    {
        if (!HasFile(path))
        {
            return new GrandWorkConfig(Array.Empty<GrandWorkStage>(), 1.0, 0);
        }

        var file = ReadFile<GrandWorkFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        double growth = file.CostGrowth <= 0 ? 1.5 : file.CostGrowth;
        if (growth is < 1.0 or > 10.0)
        {
            throw new ContentLoadException(path, $"'costGrowth' musí být 1–10, je {growth}.");
        }

        var stages = new List<GrandWorkStage>();
        foreach (var dto in file.Stages ?? new List<GrandWorkStageDto>())
        {
            string effect = dto.Effect?.Trim() ?? string.Empty;
            if (effect.Length == 0)
            {
                throw new ContentLoadException(path, "Stupeň Velkého díla bez 'effect'.");
            }

            // Stupně sahají na tytéž násobiče jako Vzestup, takže i slovník je
            // společný — jinak by překlep v efektu tiše nedělal nic.
            if (!KnownPrestigeEffects.Contains(effect))
            {
                throw new ContentLoadException(
                    path, $"Stupeň Velkého díla: neznámý efekt '{effect}' (známé: {string.Join(", ", KnownPrestigeEffects)}).");
            }

            if (dto.Magnitude <= 0)
            {
                throw new ContentLoadException(path, $"Stupeň s efektem '{effect}': 'magnitude' musí být kladná.");
            }

            var cost = ParseResourceAmounts(path, effect, "cost", dto.Cost, resources);
            if (cost.Count == 0)
            {
                throw new ContentLoadException(path, $"Stupeň s efektem '{effect}' nic nestojí — sink bez ceny nic neodebere.");
            }

            stages.Add(new GrandWorkStage(cost, effect, dto.Magnitude));
        }

        // Odkazy na výzkum a stavbu jsou ODKAZY: překlep by znamenal dílo, které
        // se nikdy neodemkne, a nikdo by nepoznal proč (CLAUDE.md: fail-fast).
        int unlockTech = -1;
        if (!string.IsNullOrWhiteSpace(file.UnlockTech) && !techs.TryIndexOf(file.UnlockTech.Trim(), out unlockTech))
        {
            throw new ContentLoadException(path, $"Velké dílo odemyká neexistující technologie '{file.UnlockTech}'.");
        }

        int building = -1;
        if (!string.IsNullOrWhiteSpace(file.Building) && !buildings.TryIndexOf(file.Building.Trim(), out building))
        {
            throw new ContentLoadException(path, $"Velké dílo se staví v neexistující budově '{file.Building}'.");
        }

        return new GrandWorkConfig(
            stages, growth, Math.Max(0, file.UnlockAscensionLevel), unlockTech, building);
    }

    private FaithCatalog LoadFaith(string path, DefRegistry<Resource> resources)
    {
        if (!HasFile(path))
        {
            return FaithCatalog.Empty;
        }

        var file = ReadFile<FaithFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (string.IsNullOrWhiteSpace(file.FaithResource)
            || !resources.TryIndexOf(file.FaithResource.Trim(), out int faithIndex))
        {
            throw new ContentLoadException(
                path, $"'faithResource' odkazuje na neexistující surovinu '{file.FaithResource}'.");
        }

        var prayers = new List<PrayerDef>();
        foreach (var dto in file.Prayers ?? new List<PrayerDto>())
        {
            string id = dto.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                throw new ContentLoadException(path, "Modlitba bez 'id'.");
            }

            if (dto.BaseChance is <= 0 or > 1)
            {
                throw new ContentLoadException(path, $"Modlitba '{id}': 'baseChance' musí být 0–1, je {dto.BaseChance}.");
            }

            if (dto.BaseCost <= 0)
            {
                throw new ContentLoadException(path, $"Modlitba '{id}': 'baseCost' musí být kladný.");
            }

            // Účinek se NEvaliduje proti seznamu — behavior-ID hook, data smí
            // předběhnout kód (neznámý účinek = nevyslyšená modlitba).
            prayers.Add(new PrayerDef(
                id, dto.Effect?.Trim() ?? string.Empty, dto.BaseCost, dto.BaseChance,
                dto.ChanceFalloff, dto.Magnitude, Math.Max(0, dto.Radius)));
        }

        return new FaithCatalog(
            faithIndex, new DefRegistry<PrayerDef>(prayers, p => p.Id, "modlitba", allowEmpty: true));
    }

    // ----- roční období -----

    /// <summary>
    /// Načte kalendář ročních období. Volitelný soubor — bez něj hra běží
    /// v jednom nekonečném létě jako dřív.
    /// </summary>
    private SeasonCalendar LoadSeasons(string path, DefRegistry<Resource> resources)
    {
        if (!HasFile(path))
        {
            return SeasonCalendar.Disabled;
        }

        var file = ReadFile<SeasonsFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Seasons ?? new List<SeasonDto>();
        if (dtos.Count == 0)
        {
            return SeasonCalendar.Disabled;
        }

        if (file.DaysPerSeason <= 0)
        {
            throw new ContentLoadException(path, $"'daysPerSeason' musí být kladný, je {file.DaysPerSeason}.");
        }

        // Palivo je povinné, jen když se v některém období topí — jinak by data
        // slibovala mechaniku, kterou nemají čím zaplatit.
        int fuelIndex = -1;
        if (!string.IsNullOrWhiteSpace(file.FuelResource))
        {
            if (!resources.TryIndexOf(file.FuelResource.Trim(), out fuelIndex))
            {
                throw new ContentLoadException(path, $"'fuelResource' odkazuje na neexistující surovinu '{file.FuelResource}'.");
            }
        }

        var seasons = new List<SeasonDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Období na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID období '{id}'.");
            }

            CheckSeasonMultiplier(path, id, "foodProductionMult", dto.FoodProductionMult);
            CheckSeasonMultiplier(path, id, "harvestMult", dto.HarvestMult);
            CheckSeasonMultiplier(path, id, "growthMult", dto.GrowthMult);
            CheckSeasonMultiplier(path, id, "coldGrowthMult", dto.ColdGrowthMult);

            if (dto.FuelPerPersonPerSecond < 0)
            {
                throw new ContentLoadException(path, $"Období '{id}': 'fuelPerPersonPerSecond' nesmí být záporná.");
            }

            if (dto.FuelPerPersonPerSecond > 0 && fuelIndex < 0)
            {
                throw new ContentLoadException(path,
                    $"Období '{id}' topí, ale soubor nemá 'fuelResource' — není čím.");
            }

            if (dto.TintAlpha is < 0 or > 1)
            {
                throw new ContentLoadException(path, $"Období '{id}': 'tintAlpha' musí být 0–1, je {dto.TintAlpha}.");
            }

            var tint = dto.TintAlpha > 0
                ? ParseColor(path, dto.TintColor, $"Období '{id}' ('tintColor')")
                : new RgbColor(0, 0, 0);

            if (dto.MoteDensity is < 0 or > 1)
            {
                throw new ContentLoadException(path,
                    $"Období '{id}': 'moteDensity' musí být 0–1, je {dto.MoteDensity}.");
            }

            if (dto.MoteDensity > 0 && string.IsNullOrWhiteSpace(dto.MoteColor))
            {
                throw new ContentLoadException(path,
                    $"Období '{id}' má 'moteDensity', ale ne 'moteColor' — neviditelné listí nikdo neuvidí.");
            }

            if (dto.GroundTintStrength > 0 && string.IsNullOrWhiteSpace(dto.GroundTint))
            {
                throw new ContentLoadException(path,
                    $"Období '{id}' má 'groundTintStrength', ale ne 'groundTint' — není čím zem přebarvit.");
            }

            var groundTint = string.IsNullOrWhiteSpace(dto.GroundTint)
                ? (RgbColor?)null
                : ParseColor(path, dto.GroundTint, $"Období '{id}' ('groundTint')");

            var moteColor = string.IsNullOrWhiteSpace(dto.MoteColor)
                ? (RgbColor?)null
                : ParseColor(path, dto.MoteColor, $"Období '{id}' ('moteColor')");

            // Délka dne: aspoň kousek světla i v polární noci a kousek tmy
            // v létě — úplná tma by vypnula zrcadla i den-noc cyklus rendru.
            if (dto.Daylight is < 0.05 or > 0.95)
            {
                throw new ContentLoadException(path, $"Období '{id}': 'daylight' musí být 0,05–0,95, je {dto.Daylight}.");
            }

            seasons.Add(new SeasonDef(
                id, tint, dto.TintAlpha,
                dto.FoodProductionMult, dto.HarvestMult, dto.GrowthMult,
                dto.FuelPerPersonPerSecond, dto.ColdGrowthMult,
                Math.Clamp(dto.SnowCover, 0, 1),
                moteColor, dto.MoteDensity, Math.Clamp(dto.MoteFall, 0, 1),
                groundTint, Math.Clamp(dto.GroundTintStrength, 0, 1), Math.Clamp(dto.GroundSnow, 0, 1),
                dto.Daylight, ParseSeasonNetworkDemand(path, id, dto.NetworkDemand)));
        }

        return new SeasonCalendar(seasons, file.DaysPerSeason, fuelIndex);
    }

    /// <summary>
    /// Poptávka po sítích v období (zima na Mrazu chce víc tepla): jen sítě
    /// světa (proud má svá pravidla), násobič 0,1–10. Indexováno jako katalog sítí.
    /// </summary>
    private IReadOnlyList<double>? ParseSeasonNetworkDemand(string path, string id, Dictionary<string, double>? dto)
    {
        if (dto is not { Count: > 0 })
        {
            return null;
        }

        var mults = new double[_networkTypes.Count + 1];
        Array.Fill(mults, 1.0);
        foreach (var (network, mult) in dto)
        {
            int index = -1;
            for (int i = 0; i < _networkTypes.Count; i++)
            {
                if (_networkTypes[i].Id == network)
                {
                    index = i + 1; // index 0 je elektřina
                }
            }

            if (index < 0)
            {
                throw new ContentLoadException(path, $"Období '{id}': 'networkDemand' odkazuje na neexistující síť '{network}'.");
            }

            if (mult is < 0.1 or > 10)
            {
                throw new ContentLoadException(path, $"Období '{id}': 'networkDemand.{network}' musí být 0,1–10, je {mult}.");
            }

            mults[index] = mult;
        }

        return mults;
    }

    /// <summary>
    /// Násobič období musí být kladný. Nula by znamenala „úplně vypnuto", což je
    /// tvrdý trest — a ten hra zásadně nedělá (soft pressure).
    /// </summary>
    private static void CheckSeasonMultiplier(string path, string id, string field, double value)
    {
        if (value is <= 0 or > 10)
        {
            throw new ContentLoadException(path, $"Období '{id}': '{field}' musí být větší než 0 a nejvýš 10, je {value}.");
        }
    }

    // ----- milníky -----

    /// <summary>Načte milníky postupu. Volitelný soubor — bez něj se nic neslaví.</summary>
    private IReadOnlyList<MilestoneDef> LoadMilestones(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        if (!HasFile(path))
        {
            return Array.Empty<MilestoneDef>();
        }

        var file = ReadFile<MilestoneFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Milestones ?? new List<MilestoneDto>();
        var result = new List<MilestoneDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Milník na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID milníku '{id}'.");
            }

            if (dto.Condition is null)
            {
                throw new ContentLoadException(path, $"Milník '{id}' nemá 'condition'.");
            }

            result.Add(new MilestoneDef(id, ParseCondition(path, $"milník '{id}'", dto.Condition, resources, buildings, techs)));
        }

        return result;
    }

    // ----- volby -----

    /// <summary>
    /// Načte volební programy. Volitelný soubor — bez něj hra běží bez voleb.
    /// </summary>
    private ElectionConfig LoadElections(string path)
    {
        if (!HasFile(path))
        {
            return ElectionConfig.Disabled;
        }

        var file = ReadFile<ElectionFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Candidates ?? new List<ElectionCandidateDto>();
        var result = new List<ElectionCandidateDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Volební program na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID volebního programu '{id}'.");
            }

            if (dto.Magnitude is <= 0 or > 10)
            {
                throw new ContentLoadException(path, $"Program '{id}': 'magnitude' musí být 0–10, je {dto.Magnitude}.");
            }

            result.Add(new ElectionCandidateDef(id, ParseElectionEffect(path, id, dto.Effect), dto.Magnitude));
        }

        if (result.Count == 0)
        {
            return ElectionConfig.Disabled;
        }

        if (file.TermDays < 1)
        {
            throw new ContentLoadException(path, $"'termDays' musí být aspoň 1, je {file.TermDays}.");
        }

        if (file.BallotSize < 2 || file.BallotSize > result.Count)
        {
            throw new ContentLoadException(
                path, $"'ballotSize' musí být 2–{result.Count} (počet programů), je {file.BallotSize}.");
        }

        return new ElectionConfig(result, file.TermDays, file.BallotSize);
    }

    private static ElectionEffect ParseElectionEffect(string path, string id, string? effect) =>
        (effect ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "production" => ElectionEffect.Production,
            "growth" => ElectionEffect.Growth,
            "harvest" => ElectionEffect.Harvest,
            "research" => ElectionEffect.Research,
            "happiness" => ElectionEffect.Happiness,
            _ => throw new ContentLoadException(path, $"Program '{id}': neznámý 'effect' '{effect}'."),
        };

    // ----- denní výzvy -----

    /// <summary>
    /// Načte fond denních výzev. Volitelný soubor — bez něj hra běží bez výzev.
    /// </summary>
    /// <summary>
    /// Pojmenovaní obyvatelé a jejich prosby. Soubor je volitelný — bez něj se
    /// nikdo neozve a hraje se jako dřív.
    /// </summary>
    private CitizenCatalog LoadCitizens(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        if (!HasFile(path))
        {
            return CitizenCatalog.Empty;
        }

        var file = ReadFile<CitizensFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var firstNames = file.FirstNames ?? new List<string>();
        var surnames = file.Surnames ?? new List<string>();
        var dtos = file.Requests ?? new List<CitizenRequestDto>();
        if (dtos.Count == 0)
        {
            return CitizenCatalog.Empty;
        }

        // Prosby bez jmen by byly anonymní — a to je přesně to, co tahle
        // mechanika měla odstranit.
        if (firstNames.Count == 0 || surnames.Count == 0)
        {
            throw new ContentLoadException(path,
                "Obyvatelé mají prosby, ale chybí jim jména ('firstNames' nebo 'surnames').");
        }

        if (file.GapSeconds < 5)
        {
            throw new ContentLoadException(path,
                $"'gapSeconds' musí být aspoň 5, je {file.GapSeconds} — jinak by se lidé ozývali bez přestání.");
        }

        var result = new List<CitizenRequestDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Prosba obyvatele na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID prosby '{id}'.");
            }

            if (!buildings.TryIndexOf(dto.Building ?? string.Empty, out int buildingIndex))
            {
                throw new ContentLoadException(path,
                    $"Prosba '{id}' chce budovu '{dto.Building}', která neexistuje.");
            }

            var cost = ParseResourceAmounts(path, id, "cost", dto.Cost, resources);
            if (cost.Count == 0)
            {
                throw new ContentLoadException(path,
                    $"Prosba '{id}' nic nestojí — pak to není prosba, ale dárek.");
            }

            if (dto.DurationSeconds < 10 || dto.DurationSeconds > 3600)
            {
                throw new ContentLoadException(path,
                    $"Prosba '{id}': 'durationSeconds' musí být 10–3600, je {dto.DurationSeconds}.");
            }

            var requirement = dto.Requires is null
                ? (GoalCondition?)null
                : ParseCondition(path, $"prosba '{id}'", dto.Requires, resources, buildings, techs);

            result.Add(new CitizenRequestDef(id, buildingIndex, cost, dto.DurationSeconds, requirement));
        }

        return new CitizenCatalog(
            firstNames, surnames,
            new DefRegistry<CitizenRequestDef>(result, r => r.Id, "prosba obyvatele"),
            file.GapSeconds);
    }

    /// <summary>
    /// Stupně sídel. Soubor je volitelný — bez něj sídla stupně nemají a hraje
    /// se jako dřív. Pořadí v souboru je pořadím hierarchie, takže se hlídá, že
    /// prahy rostou: sestupný žebříček by tiše znamenal, že vyšší stupeň nikdy
    /// nenastane.
    /// </summary>
    private SettlementRankLadder LoadSettlementRanks(string path)
    {
        if (!HasFile(path))
        {
            return SettlementRankLadder.Empty;
        }

        var file = ReadFile<SettlementRanksFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Ranks ?? new List<SettlementRankDto>();
        if (dtos.Count == 0)
        {
            return SettlementRankLadder.Empty;
        }

        var result = new List<SettlementRankDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        int previousThreshold = 0;
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Stupeň sídla na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID stupně sídla '{id}'.");
            }

            if (dto.MinBuildings < 1)
            {
                throw new ContentLoadException(path,
                    $"Stupeň '{id}': 'minBuildings' musí být aspoň 1, je {dto.MinBuildings}.");
            }

            if (i > 0 && dto.MinBuildings <= previousThreshold)
            {
                throw new ContentLoadException(path,
                    $"Stupeň '{id}' má práh {dto.MinBuildings}, což není víc než předchozí ({previousThreshold}) — " +
                    "žebříček musí růst, jinak se na vyšší stupeň nikdy nedojde.");
            }

            previousThreshold = dto.MinBuildings;
            result.Add(new SettlementRankDef(id, dto.MinBuildings));
        }

        return new SettlementRankLadder(result);
    }

    /// <summary>
    /// Druhy čtvrtí. Soubor je volitelný — bez něj se shluky budov nijak
    /// nerozpoznávají a hraje se jako dřív.
    /// </summary>
    private DistrictCatalog LoadDistricts(string path, DefRegistry<BuildingDef> buildings)
    {
        if (!HasFile(path))
        {
            return DistrictCatalog.Empty;
        }

        var file = ReadFile<DistrictsFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Districts ?? new List<DistrictTypeDto>();
        if (dtos.Count == 0)
        {
            return DistrictCatalog.Empty;
        }

        // Kategorie nejsou samostatná data, jsou to řetězce na budovách. Ověřit,
        // že aspoň jedna budova takovou kategorii má, je jediný způsob, jak
        // odhalit překlep dřív, než se čtvrť tiše nikdy nevytvoří.
        var knownCategories = new HashSet<string>(buildings.All.Select(b => b.Category), StringComparer.Ordinal);

        var result = new List<DistrictTypeDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Čtvrť na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID čtvrti '{id}'.");
            }

            var categories = dto.Categories ?? Array.Empty<string>();
            if (categories.Length == 0)
            {
                throw new ContentLoadException(path, $"Čtvrť '{id}' nemá 'categories' — nemá z čeho vzniknout.");
            }

            foreach (string category in categories)
            {
                // Překlep v kategorii chytí načtení Domoviny (čtvrti sdílí všechny
                // světy). Kolonie kategorii mít nemusí — na Duně pomníky nejsou
                // a občanská čtvrť tam prostě vznikne z ostatních budov.
                if (!knownCategories.Contains(category) && _worldId == WorldScope.HomeId)
                {
                    throw new ContentLoadException(path,
                        $"Čtvrť '{id}' čeká kategorii '{category}', kterou nemá žádná budova.");
                }
            }

            // Čtvrť o jedné budově není čtvrť; o padesáti se nikdy nesejde.
            if (dto.MinBuildings is < 2 or > 50)
            {
                throw new ContentLoadException(path,
                    $"Čtvrť '{id}': 'minBuildings' musí být 2–50, je {dto.MinBuildings}.");
            }

            if (dto.ClusterDistance is < 1 or > 20)
            {
                throw new ContentLoadException(path,
                    $"Čtvrť '{id}': 'clusterDistance' musí být 1–20, je {dto.ClusterDistance}.");
            }

            if (dto.SynergyPerBuilding < 0 || dto.SynergyMax < 0)
            {
                throw new ContentLoadException(path,
                    $"Čtvrť '{id}': synergie nesmí být záporná — čtvrť má odměňovat, ne trestat.");
            }

            // Bonus bez stropu se dá škálovat donekonečna jedním obřím blokem.
            if (dto.SynergyMax > 5)
            {
                throw new ContentLoadException(path,
                    $"Čtvrť '{id}': 'synergyMax' musí být nejvýš 5, je {dto.SynergyMax}.");
            }

            if (dto.PollutionMult is < 1 or > 5)
            {
                throw new ContentLoadException(path,
                    $"Čtvrť '{id}': 'pollutionMult' musí být 1–5, je {dto.PollutionMult}.");
            }

            var color = ParseColor(path, dto.MapColor, $"čtvrť '{id}'");
            if (dto.PropDensity is < 0 or > 1)
            {
                throw new ContentLoadException(path,
                    $"Čtvrť '{id}': 'propDensity' musí být 0–1, je {dto.PropDensity}.");
            }

            if (dto.PropDensity > 0 && string.IsNullOrWhiteSpace(dto.Prop))
            {
                throw new ContentLoadException(path,
                    $"Čtvrť '{id}' má 'propDensity', ale ne 'prop' — není co po zemi rozsypat.");
            }

            result.Add(new DistrictTypeDef(
                id, categories, dto.MinBuildings, dto.ClusterDistance,
                dto.SynergyPerBuilding, dto.SynergyMax, dto.PollutionMult, color,
                string.IsNullOrWhiteSpace(dto.Prop) ? null : dto.Prop.Trim(), dto.PropDensity));
        }

        var types = new DefRegistry<DistrictTypeDef>(result, d => d.Id, "druh čtvrti");
        return new DistrictCatalog(types, ParseDistrictStyles(path, file.Styles, types));
    }

    /// <summary>
    /// Styly čtvrtí. Druhy čtvrtí, kterým styl patří, musí existovat; odměnu
    /// (<c>unlockedBy</c>) ověří <see cref="CheckRewardUnlocks"/> až po načtení
    /// úkolů a výzev.
    /// </summary>
    private static IReadOnlyList<DistrictStyleDef> ParseDistrictStyles(
        string path, List<DistrictStyleDto>? dtos, DefRegistry<DistrictTypeDef> types)
    {
        var styles = new List<DistrictStyleDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in dtos ?? new List<DistrictStyleDto>())
        {
            string id = RequireId(path, dto.Id, $"Styl čtvrti na pozici {styles.Count}");
            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Styl čtvrti '{id}' je v datech dvakrát.");
            }

            var allowed = new List<int>();
            foreach (string typeId in dto.Districts ?? Array.Empty<string>())
            {
                if (!types.TryIndexOf(typeId.Trim(), out int type))
                {
                    throw new ContentLoadException(path, $"Styl čtvrti '{id}' odkazuje na neexistující druh čtvrti '{typeId}'.");
                }

                allowed.Add(type);
            }

            styles.Add(new DistrictStyleDef(
                id,
                ParseColor(path, dto.MapColor, $"styl čtvrti '{id}' (mapColor)"),
                ParseColor(path, dto.Tint, $"styl čtvrti '{id}' (tint)"),
                dto.NightColor is null ? null : ParseColor(path, dto.NightColor, $"styl čtvrti '{id}' (nightColor)"),
                ParseUnlockedBy(path, $"Styl čtvrti '{id}'", dto.UnlockedBy),
                allowed));
        }

        return styles;
    }

    /// <summary>
    /// Nástěnka zakázek. Soubor je volitelný — bez něj se hraje jako dřív, jen
    /// bez krátkých objednávek.
    /// </summary>
    private ContractCatalog LoadContracts(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        if (!HasFile(path))
        {
            return ContractCatalog.Empty;
        }

        var file = ReadFile<ContractsFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Contracts ?? new List<ContractDto>();
        var result = new List<ContractDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Zakázka na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID zakázky '{id}'.");
            }

            if (!resources.TryIndexOf(dto.Resource ?? string.Empty, out int demandIndex))
            {
                throw new ContentLoadException(path,
                    $"Zakázka '{id}' chce surovinu '{dto.Resource}', která neexistuje.");
            }

            if (dto.Amount < 1)
            {
                throw new ContentLoadException(path,
                    $"Zakázka '{id}': 'amount' musí být aspoň 1, je {dto.Amount}.");
            }

            var reward = ParseResourceAmounts(path, id, "reward", dto.Reward, resources);
            if (reward.Count == 0)
            {
                throw new ContentLoadException(path, $"Zakázka '{id}' nemá odměnu — pak nemá proč existovat.");
            }

            // Zakázka placená tím, co si objednala, je jen složitý způsob, jak
            // nedat nic. Tohle je tichá chyba obsahu, ne „skoro správně".
            if (reward.Count == 1 && reward[0].ResourceIndex == demandIndex)
            {
                throw new ContentLoadException(path,
                    $"Zakázka '{id}' platí toutéž surovinou, kterou chce — to hráči nic nedá.");
            }

            if (dto.DurationSeconds < 5 || dto.DurationSeconds > 3600)
            {
                throw new ContentLoadException(path,
                    $"Zakázka '{id}': 'durationSeconds' musí být 5–3600, je {dto.DurationSeconds}.");
            }

            var requirement = dto.Requires is null
                ? (GoalCondition?)null
                : ParseCondition(path, $"zakázka '{id}'", dto.Requires, resources, buildings, techs);

            // Body Odkazu se neškálují a jsou vzácné — desítky za jednu zakázku
            // by znehodnotily celý Odkaz. Nad 10 je to překlep.
            if (dto.LegacyPoints is < 0 or > 10)
            {
                throw new ContentLoadException(path,
                    $"Zakázka '{id}': 'legacyPoints' musí být 0–10, je {dto.LegacyPoints}.");
            }

            result.Add(new ContractDef(
                id, demandIndex, dto.Amount, reward, dto.DurationSeconds, requirement, dto.LegacyPoints));
        }

        var boardDto = file.Board;
        if (result.Count == 0 || boardDto is null)
        {
            return ContractCatalog.Empty;
        }

        if (boardDto.Slots is < 1 or > 12)
        {
            throw new ContentLoadException(path, $"'board.slots' musí být 1–12, je {boardDto.Slots}.");
        }

        if (boardDto.RestockSeconds < 1)
        {
            throw new ContentLoadException(path,
                $"'board.restockSeconds' musí být aspoň 1, je {boardDto.RestockSeconds}.");
        }

        // Růst pod 1 by nabídky s hraním zmenšoval; nad 1.5 by za deset zakázek
        // vyletěly do nesmyslů. Obojí je překlep, ne záměr.
        if (boardDto.ScaleGrowth is < 1.0 or > 1.5)
        {
            throw new ContentLoadException(path,
                $"'board.scaleGrowth' musí být 1.0–1.5, je {boardDto.ScaleGrowth}.");
        }

        if (boardDto.MaxScale < 1.0)
        {
            throw new ContentLoadException(path, $"'board.maxScale' musí být aspoň 1, je {boardDto.MaxScale}.");
        }

        // Měkký růst nad stropem: pod 1 by nabídka zase klesala, nad scaleGrowth
        // by „strop" zrychlil místo zpomalil.
        double softGrowth = boardDto.SoftGrowth ?? 1.0;
        if (softGrowth < 1.0 || softGrowth > boardDto.ScaleGrowth)
        {
            throw new ContentLoadException(path,
                $"'board.softGrowth' musí být 1.0–scaleGrowth ({boardDto.ScaleGrowth}), je {softGrowth}.");
        }

        var board = new ContractBoardConfig(
            boardDto.Slots, boardDto.RestockSeconds, boardDto.ScaleGrowth, boardDto.MaxScale, softGrowth);
        return new ContractCatalog(board, new DefRegistry<ContractDef>(result, c => c.Id, "zakázka"));
    }

    private ChallengeCatalog LoadChallenges(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        if (!HasFile(path))
        {
            return ChallengeCatalog.Empty;
        }

        var file = ReadFile<ChallengeFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Challenges ?? new List<ChallengeDto>();
        var result = new List<ChallengeDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Výzva na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID výzvy '{id}'.");
            }

            if (dto.Condition is null)
            {
                throw new ContentLoadException(path, $"Výzva '{id}' nemá 'condition'.");
            }

            var condition = ParseCondition(path, $"výzva '{id}'", dto.Condition, resources, buildings, techs);
            var reward = ParseResourceAmounts(path, id, "reward", dto.Reward, resources);
            if (reward.Count == 0)
            {
                throw new ContentLoadException(path, $"Výzva '{id}' nemá odměnu — pak nemá proč existovat.");
            }

            result.Add(new ChallengeDef(id, condition, reward));
        }

        if (result.Count > 0 && file.DailyCount is < 1)
        {
            throw new ContentLoadException(path, $"'dailyCount' musí být aspoň 1, je {file.DailyCount}.");
        }

        if (file.DailyCount > result.Count)
        {
            throw new ContentLoadException(
                path, $"'dailyCount' ({file.DailyCount}) je víc než výzev ve fondu ({result.Count}).");
        }

        return new ChallengeCatalog(result, file.DailyCount);
    }

    // ----- průvodce prvními kroky -----

    /// <summary>
    /// Načte kroky průvodce. Pořadí v souboru JE pořadí kroků (v savu se drží
    /// index), takže se nesmí přehazovat — proto se validuje jen unikátnost ID
    /// a to, že cíl „ukaž mi" existuje.
    /// </summary>
    private IReadOnlyList<TutorialStepDef> LoadTutorial(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        // Průvodce je volitelný — bez souboru se hra prostě spustí bez vedení.
        if (!HasFile(path))
        {
            return Array.Empty<TutorialStepDef>();
        }

        var file = ReadFile<TutorialFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Steps ?? new List<TutorialStepDto>();
        var result = new List<TutorialStepDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Krok průvodce na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID kroku průvodce '{id}'.");
            }

            if (dto.Condition is null)
            {
                throw new ContentLoadException(path, $"Krok průvodce '{id}' nemá 'condition' (kdy je hotový).");
            }

            var condition = ParseCondition(path, $"krok průvodce '{id}'", dto.Condition, resources, buildings, techs);
            result.Add(new TutorialStepDef(id, condition, ParseFocus(path, id, dto.Focus, buildings, resources)));
        }

        return result;
    }

    private static FocusHint ParseFocus(
        string path, string ownerId, FocusHintDto? dto, DefRegistry<BuildingDef> buildings, DefRegistry<Resource> resources)
    {
        if (dto is null)
        {
            return FocusHint.None;
        }

        string target = dto.Target?.Trim() ?? string.Empty;
        switch ((dto.Kind ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "":
            case "none":
                return FocusHint.None;

            case "map":
                return new FocusHint(FocusKind.Map, -1, string.Empty);

            case "build":
                if (dto.Building is null || !buildings.TryIndexOf(dto.Building.Trim(), out int buildingIndex))
                {
                    throw new ContentLoadException(path, $"Krok průvodce '{ownerId}': 'focus.building' odkazuje na neexistující budovu '{dto.Building}'.");
                }

                return new FocusHint(FocusKind.Build, buildingIndex, string.Empty);

            case "harvest":
                if (!resources.TryIndexOf(target, out _))
                {
                    throw new ContentLoadException(path, $"Krok průvodce '{ownerId}': 'focus.target' u 'harvest' musí být surovina, je '{target}'.");
                }

                return new FocusHint(FocusKind.Harvest, -1, target);

            case "tool":
            case "screen":
                if (target.Length == 0)
                {
                    throw new ContentLoadException(path, $"Krok průvodce '{ownerId}': 'focus.target' musí říct, co otevřít.");
                }

                var kind = dto.Kind!.Trim().Equals("tool", StringComparison.OrdinalIgnoreCase) ? FocusKind.Tool : FocusKind.Screen;
                return new FocusHint(kind, -1, target);

            default:
                throw new ContentLoadException(path, $"Krok průvodce '{ownerId}': neznámý 'focus.kind' '{dto.Kind}'.");
        }
    }

    // ----- éry -----

    private DefRegistry<EraDef> LoadEras(string path)
    {
        var file = ReadFile<ErasFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Eras ?? new List<EraDto>();
        var result = new List<EraDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var seenOrders = new HashSet<int>();
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Éra na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID éry '{id}'.");
            }

            if (dto.Order is < 0 or > 100)
            {
                throw new ContentLoadException(path, $"Éra '{id}': 'order' musí být 0–100, je {dto.Order}.");
            }

            if (!seenOrders.Add(dto.Order))
            {
                throw new ContentLoadException(path, $"Éra '{id}': pořadí {dto.Order} už má jiná éra.");
            }

            // UnlockTech se ZÁMĚRNĚ nevaliduje (řeší se za běhu) — jde tak éry
            // definovat dřív, než jejich technologie vzniknou.
            result.Add(new EraDef(id, dto.Order, dto.UnlockTech?.Trim() ?? string.Empty));
        }

        return new DefRegistry<EraDef>(result, e => e.Id, "éra", allowEmpty: true);
    }

    // ----- zóny (automatizace) -----

    private DefRegistry<ZoneTypeDef> LoadZoneTypes(string path, DefRegistry<BuildingDef> buildings)
    {
        // Zóny jsou volitelný obsah — bez souboru je registr prázdný (žádná automatizace zón).
        if (!HasFile(path))
        {
            return new DefRegistry<ZoneTypeDef>(Array.Empty<ZoneTypeDef>(), z => z.Id, "typ zóny", allowEmpty: true);
        }

        var file = ReadFile<ZonesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Zones ?? new List<ZoneTypeDto>();
        var result = new List<ZoneTypeDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Typ zóny na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID typu zóny '{id}'.");
            }

            var color = ParseColor(path, dto.MapColor, $"Zóna '{id}'");

            if (dto.Buildings is not { Count: > 0 })
            {
                throw new ContentLoadException(path, $"Zóna '{id}' nemá vyplněný seznam 'buildings' (čím se zaplňuje).");
            }

            var buildingIndices = new List<int>(dto.Buildings.Count);
            foreach (var buildingId in dto.Buildings)
            {
                if (buildingId is null || !buildings.TryIndexOf(buildingId.Trim(), out int buildingIndex))
                {
                    throw new ContentLoadException(path, $"Zóna '{id}' odkazuje v 'buildings' na neexistující budovu '{buildingId}'.");
                }

                buildingIndices.Add(buildingIndex);
            }

            result.Add(new ZoneTypeDef(id, color, buildingIndices));
        }

        return new DefRegistry<ZoneTypeDef>(result, z => z.Id, "typ zóny", allowEmpty: true);
    }

    private DefRegistry<GrowthPolicyDef> LoadPolicies(string path)
    {
        // Politiky jsou volitelný obsah — bez souboru je registr prázdný (žádná stupeň-4 automatizace).
        if (!HasFile(path))
        {
            return new DefRegistry<GrowthPolicyDef>(Array.Empty<GrowthPolicyDef>(), p => p.Id, "politika", allowEmpty: true);
        }

        var file = ReadFile<PoliciesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Policies ?? new List<PolicyDto>();
        var result = new List<GrowthPolicyDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Politika na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID politiky '{id}'.");
            }

            if (string.IsNullOrWhiteSpace(dto.Effect))
            {
                throw new ContentLoadException(path, $"Politika '{id}' nemá vyplněný 'effect' (behavior-ID).");
            }

            // Efekt se ZÁMĚRNĚ nevaliduje proti seznamu — neznámý se za běhu tiše ignoruje
            // (data smí předběhnout kód, konzistentní s behavior-ID hooky).
            result.Add(new GrowthPolicyDef(
                id, dto.Effect.Trim(), dto.Magnitude, ParseUnlockedBy(path, $"Politika '{id}'", dto.UnlockedBy)));
        }

        return new DefRegistry<GrowthPolicyDef>(result, p => p.Id, "politika", allowEmpty: true);
    }

    // ----- odemykatelné funkce -----

    private DefRegistry<FeatureDef> LoadFeatures(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        // Volitelný obsah — bez souboru je vše dostupné od začátku (žádné gatování).
        if (!HasFile(path))
        {
            return new DefRegistry<FeatureDef>(Array.Empty<FeatureDef>(), f => f.Id, "funkce", allowEmpty: true);
        }

        var file = ReadFile<FeaturesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Features ?? new List<FeatureDto>();
        var result = new List<FeatureDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Funkce na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID funkce '{id}'.");
            }

            if (dto.Unlock is null)
            {
                throw new ContentLoadException(path, $"Funkce '{id}' nemá vyplněnou podmínku 'unlock'.");
            }

            var condition = ParseCondition(path, $"Funkce '{id}'", dto.Unlock, resources, buildings, techs);
            result.Add(new FeatureDef(id, condition));
        }

        return new DefRegistry<FeatureDef>(result, f => f.Id, "funkce", allowEmpty: true);
    }

    // ----- přetváření krajiny -----

    /// <summary>
    /// Přečte soubor teraformace, nebo vrátí <c>null</c>, když chybí — volitelný
    /// obsah; bez něj se krajina prostě přetvářet nedá.
    /// </summary>
    private TerraformFileDto? ReadTerraformFile(string path) =>
        HasFile(path) ? ReadFile<TerraformFileDto>(path) : null;

    /// <summary>
    /// ID zásahů v pořadí, v jakém dostanou index. Budovy, které terén mění
    /// samy, se na ně odkazují dřív, než se registr vůbec sestaví.
    /// </summary>
    private static IReadOnlyList<string> TerraformIds(string path, TerraformFileDto? file)
    {
        var ids = new List<string>();
        foreach (var (dto, i) in (file?.Terraform ?? new List<TerraformDto>()).Select((d, i) => (d, i)))
        {
            ids.Add(RequireId(path, dto.Id, $"Terraformace na pozici {i}"));
        }

        return ids;
    }

    private DefRegistry<TerraformDef> LoadTerraform(
        string path, TerraformFileDto? file, BiomeRegistry biomes,
        DefRegistry<Resource> resources, DefRegistry<TechDef> techs)
    {
        if (file is null)
        {
            return new DefRegistry<TerraformDef>(Array.Empty<TerraformDef>(), t => t.Id, "terraformace", allowEmpty: true);
        }

        CheckSchemaVersion(path, file.SchemaVersion);

        var result = new List<TerraformDef>();
        foreach (var (dto, i) in (file.Terraform ?? new List<TerraformDto>()).Select((d, i) => (d, i)))
        {
            string id = RequireId(path, dto.Id, $"Terraformace na pozici {i}");
            if (dto.To is null || !biomes.TryIndexOf(dto.To.Trim(), out int target))
            {
                throw new ContentLoadException(path, $"Terraformace '{id}' odkazuje na neexistující biom '{dto.To}' v 'to'.");
            }

            // Cílem SMÍ být voda. Dřív to loader zakazoval („utopila by město"),
            // jenže tím zakázal i tvorbu jezer, řek a moří — a hráč má mít nad
            // světem plnou kontrolu. Město hlídá simulace: pod budovou ani
            // cestou se nekope, takže se voda pustí jen na volnou dlaždici.
            var sources = new List<int>();
            foreach (string? from in dto.From ?? Array.Empty<string>())
            {
                if (from is null || !biomes.TryIndexOf(from.Trim(), out int source))
                {
                    throw new ContentLoadException(path, $"Terraformace '{id}' odkazuje na neexistující biom '{from}' ve 'from'.");
                }

                sources.Add(source);
            }

            var cost = ParseResourceAmounts(path, id, "cost", dto.Cost, resources);
            if (cost.Count == 0)
            {
                throw new ContentLoadException(path, $"Terraformace '{id}' musí něco stát — zadarmo by přetvořila celý svět.");
            }

            int unlockTech = -1;
            if (!string.IsNullOrWhiteSpace(dto.UnlockTech) && !techs.TryIndexOf(dto.UnlockTech.Trim(), out unlockTech))
            {
                throw new ContentLoadException(path, $"Terraformace '{id}' odkazuje na neexistující technologii '{dto.UnlockTech}'.");
            }

            result.Add(new TerraformDef(id, target, sources, cost, unlockTech));
        }

        return new DefRegistry<TerraformDef>(result, t => t.Id, "terraformace", allowEmpty: true);
    }

    // ----- ambientní kulisa -----

    private IReadOnlyList<AmbienceDef> LoadAmbience(
        string path, BiomeRegistry biomes, DefRegistry<WeatherDef> weather)
    {
        // Volitelný obsah — bez souboru hraje jen hudba, hra běží dál.
        if (!HasFile(path))
        {
            return Array.Empty<AmbienceDef>();
        }

        var file = ReadFile<AmbienceFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var result = new List<AmbienceDef>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (dto, i) in (file.Ambience ?? new List<AmbienceDto>()).Select((a, i) => (a, i)))
        {
            string id = RequireId(path, dto.Id, $"Kulisa na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID kulisy '{id}'.");
            }

            var biomeIndices = ResolveIndices(path, id, "biomes", dto.Biomes, biomes, "biom");
            var weatherIndices = ResolveIndices(path, id, "weather", dto.Weather, weather, "počasí");

            if (dto.NoiseLevel is < 0 or > 1 || dto.ToneLevel is < 0 or > 1 || dto.Volume is < 0 or > 1)
            {
                throw new ContentLoadException(path, $"Kulisa '{id}': 'noiseLevel', 'toneLevel' i 'volume' musí být 0–1.");
            }

            if (dto.ToneHz is < 0 or > 20000 || dto.PulseHz is < 0 or > 20)
            {
                throw new ContentLoadException(path, $"Kulisa '{id}': 'toneHz' musí být 0–20000 a 'pulseHz' 0–20.");
            }

            result.Add(new AmbienceDef(
                id, biomeIndices, weatherIndices,
                dto.NoiseLevel, dto.ToneHz, dto.ToneLevel, dto.PulseHz, dto.Volume));
        }

        return result;
    }

    /// <summary>Přeloží seznam ID na indexy registru; prázdný seznam = bez omezení.</summary>
    private static IReadOnlyList<int> ResolveIndices<T>(
        string path, string owner, string field, string[]? ids, DefRegistry<T> registry, string kind)
        where T : class
    {
        if (ids is null || ids.Length == 0)
        {
            return Array.Empty<int>();
        }

        var indices = new List<int>(ids.Length);
        foreach (string? id in ids)
        {
            if (id is null || !registry.TryIndexOf(id.Trim(), out int index))
            {
                throw new ContentLoadException(path, $"Kulisa '{owner}' odkazuje v '{field}' na neexistující {kind} '{id}'.");
            }

            indices.Add(index);
        }

        return indices;
    }

    // ----- UFO (živá mapa) -----

    /// <summary>Behavior-ID zásahů UFO — překlep v datech spadne hned při startu.</summary>
    private static readonly HashSet<string> KnownUfoBehaviors = new(StringComparer.Ordinal)
    {
        "abduct", "demolish", "plant", "terraform", "gift", "none",
    };

    private UfoConfig LoadUfo(string path)
    {
        // Volitelný obsah — bez souboru UFO ve hře prostě není.
        if (!HasFile(path))
        {
            return UfoConfig.Disabled;
        }

        var file = ReadFile<UfoFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);
        if (file.Ufo is null)
        {
            return UfoConfig.Disabled;
        }

        var dto = file.Ufo;
        if (dto.WindowSeconds is < 1 or > 86400)
        {
            throw new ContentLoadException(path, $"'ufo.windowSeconds' musí být 1–86400, je {dto.WindowSeconds}.");
        }

        if (dto.Chance is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'ufo.chance' musí být 0–1, je {dto.Chance}.");
        }

        if (dto.VisitSeconds < 0 || dto.VisitSeconds > dto.WindowSeconds)
        {
            throw new ContentLoadException(path, "'ufo.visitSeconds' musí být 0 až 'windowSeconds' (návštěva se nesmí překrývat s další).");
        }

        if (dto.Radius is < 0 or > 10000)
        {
            throw new ContentLoadException(path, $"'ufo.radius' musí být 0–10000, je {dto.Radius}.");
        }

        var actions = new List<UfoActionDef>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (action, i) in (dto.Actions ?? new List<UfoActionDto>()).Select((a, i) => (a, i)))
        {
            string id = RequireId(path, action.Id, $"Zásah UFO na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID zásahu UFO '{id}'.");
            }

            string behavior = (action.Behavior ?? string.Empty).Trim();
            if (!KnownUfoBehaviors.Contains(behavior))
            {
                throw new ContentLoadException(path,
                    $"Zásah UFO '{id}': neznámé chování '{behavior}' (známé: {string.Join(", ", KnownUfoBehaviors)}).");
            }

            if (action.Weight <= 0)
            {
                throw new ContentLoadException(path, $"Zásah UFO '{id}': 'weight' musí být kladná, je {action.Weight}.");
            }

            actions.Add(new UfoActionDef(id, behavior, action.Weight, action.Magnitude));
        }

        return new UfoConfig(dto.WindowSeconds, dto.Chance, dto.VisitSeconds, dto.Radius, actions);
    }

    // ----- landmarky (živá mapa) -----

    private DefRegistry<LandmarkDef> LoadLandmarks(string path, BiomeRegistry biomes, DefRegistry<Resource> resources)
    {
        // Landmarky jsou volitelný obsah — bez souboru je mapa jen bez bodů zájmu.
        if (!HasFile(path))
        {
            return new DefRegistry<LandmarkDef>(Array.Empty<LandmarkDef>(), l => l.Id, "landmark", allowEmpty: true);
        }

        var file = ReadFile<LandmarksFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Landmarks ?? new List<LandmarkDto>();
        var result = new List<LandmarkDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Landmark na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID landmarku '{id}'.");
            }

            if (dto.Biomes is not { Length: > 0 })
            {
                throw new ContentLoadException(path, $"Landmark '{id}' nemá vyplněné 'biomes'.");
            }

            var mask = new bool[biomes.Count];
            foreach (var biomeId in dto.Biomes)
            {
                if (biomeId is null || !biomes.TryIndexOf(biomeId.Trim(), out int biomeIndex))
                {
                    throw new ContentLoadException(path, $"Landmark '{id}' odkazuje na neexistující biom '{biomeId}'.");
                }

                mask[biomeIndex] = true;
            }

            if (dto.Rarity is < 1 or > 1_000_000)
            {
                throw new ContentLoadException(path, $"Landmark '{id}': 'rarity' musí být 1–1000000, je {dto.Rarity}.");
            }

            if (dto.Size is < 1 or > 64)
            {
                throw new ContentLoadException(path, $"Landmark '{id}': 'size' musí být 1–64, je {dto.Size}.");
            }

            var color = ParseColor(path, dto.MapColor, $"Landmark '{id}'");
            ClickYield? yield = null;
            if (dto.ClickYield is { } cy)
            {
                if (cy.Resource is null || !resources.TryIndexOf(cy.Resource.Trim(), out int resourceIndex))
                {
                    throw new ContentLoadException(path, $"Landmark '{id}' odkazuje na neexistující surovinu '{cy.Resource}'.");
                }

                if (cy.Amount < 1)
                {
                    throw new ContentLoadException(path, $"Landmark '{id}': 'clickYield.amount' musí být kladný.");
                }

                yield = new ClickYield(resourceIndex, cy.Amount);
            }

            // Půdorys 0 v datech znamená „nezadáno" → jedna dlaždice. Větší
            // landmark (vrak, ruiny) tak jde nafouknout bez zásahu do kódu.
            int footprint = dto.Footprint <= 0 ? 1 : dto.Footprint;
            if (footprint > 3)
            {
                throw new ContentLoadException(path, $"Landmark '{id}': 'footprint' smí být 1–3, je {footprint}.");
            }

            result.Add(new LandmarkDef(
                id, mask, color, dto.Size, dto.Rarity, yield, dto.Sprite?.Trim(), footprint));
        }

        return new DefRegistry<LandmarkDef>(result, l => l.Id, "landmark", allowEmpty: true);
    }

    // ----- počasí (živá mapa) -----

    private DefRegistry<WeatherDef> LoadWeather(string path, BiomeRegistry biomes)
    {
        // Počasí je volitelný obsah — bez souboru je registr prázdný (mapa bez počasí).
        if (!HasFile(path))
        {
            return new DefRegistry<WeatherDef>(Array.Empty<WeatherDef>(), w => w.Id, "počasí", allowEmpty: true);
        }

        var file = ReadFile<WeatherFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Weather ?? new List<WeatherDto>();
        var result = new List<WeatherDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Počasí na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID počasí '{id}'.");
            }

            if (dto.Biomes is not { Length: > 0 })
            {
                throw new ContentLoadException(path, $"Počasí '{id}' nemá vyplněné 'biomes'.");
            }

            var mask = new bool[biomes.Count];
            foreach (var biomeId in dto.Biomes)
            {
                if (biomeId is null || !biomes.TryIndexOf(biomeId.Trim(), out int biomeIndex))
                {
                    throw new ContentLoadException(path, $"Počasí '{id}' odkazuje na neexistující biom '{biomeId}'.");
                }

                mask[biomeIndex] = true;
            }

            // Nula je dovolená: takové počasí nepřijde samo, jen s přírodním
            // jevem (písečná bouře na Duně přichází podle rozvrhu bouří).
            if (dto.Weight < 0)
            {
                throw new ContentLoadException(path, $"Počasí '{id}': 'weight' nesmí být záporná, je {dto.Weight}.");
            }

            if (dto.DurationSeconds is <= 0 or > 3600)
            {
                throw new ContentLoadException(path, $"Počasí '{id}': 'durationSeconds' musí být 0–3600, je {dto.DurationSeconds}.");
            }

            // Výchozí 1.0 = bez vlivu; extrémní jev smí flow jen SNÍŽIT, nikdy nezničit.
            double productionMult = dto.ProductionMult <= 0 ? 1.0 : dto.ProductionMult;
            if (productionMult is < 0.1 or > 1.0)
            {
                throw new ContentLoadException(
                    path, $"Počasí '{id}': 'productionMult' musí být 0.1–1.0 (počasí flow jen zpomaluje), je {productionMult}.");
            }

            if (dto.TintAlpha is < 0 or > 1)
            {
                throw new ContentLoadException(path, $"Počasí '{id}': 'tintAlpha' musí být 0–1, je {dto.TintAlpha}.");
            }

            var tint = ParseColor(path, dto.Tint, $"Počasí '{id}'");
            result.Add(new WeatherDef(
                id, mask, dto.Extreme, productionMult, dto.DurationSeconds, dto.Weight,
                tint, dto.TintAlpha, string.IsNullOrWhiteSpace(dto.Particle) ? "none" : dto.Particle.Trim()));
        }

        return new DefRegistry<WeatherDef>(result, w => w.Id, "počasí", allowEmpty: true);
    }

    // ----- stupně měřítka (Vzestup) -----

    private DefRegistry<AscensionTierDef> LoadAscensionTiers(string path, DefRegistry<BuildingDef> buildings)
    {
        // Stupně měřítka jsou volitelný obsah — bez souboru je registr prázdný (žádný strop).
        if (!HasFile(path))
        {
            return new DefRegistry<AscensionTierDef>(Array.Empty<AscensionTierDef>(), t => t.Id, "stupeň měřítka", allowEmpty: true);
        }

        var file = ReadFile<AscensionTiersFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Tiers ?? new List<AscensionTierDto>();
        var result = new List<AscensionTierDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var seenOrders = new HashSet<int>();
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Stupeň měřítka na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID stupně měřítka '{id}'.");
            }

            if (dto.Order is < 0 or > 100)
            {
                throw new ContentLoadException(path, $"Stupeň '{id}': 'order' musí být 0–100, je {dto.Order}.");
            }

            if (!seenOrders.Add(dto.Order))
            {
                throw new ContentLoadException(path, $"Stupeň '{id}': pořadí {dto.Order} už má jiný stupeň.");
            }

            if (dto.PopulationCap <= 0)
            {
                throw new ContentLoadException(path, $"Stupeň '{id}': 'populationCap' musí být kladný, je {dto.PopulationCap}.");
            }

            var unlocked = new List<int>();
            foreach (var buildingId in dto.Unlocks ?? new List<string>())
            {
                if (buildingId is null || !buildings.TryIndexOf(buildingId.Trim(), out int buildingIndex))
                {
                    throw new ContentLoadException(path, $"Stupeň '{id}' odkazuje v 'unlocks' na neexistující budovu '{buildingId}'.");
                }

                unlocked.Add(buildingIndex);
            }

            result.Add(new AscensionTierDef(id, dto.Order, dto.PopulationCap, unlocked));
        }

        return new DefRegistry<AscensionTierDef>(result, t => t.Id, "stupeň měřítka", allowEmpty: true);
    }

    // ----- biomy -----

    private BiomeRegistry LoadBiomes(string path, DefRegistry<Resource> resources)
    {
        var file = ReadFile<BiomesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.Biomes is not { Count: > 0 })
        {
            throw new ContentLoadException(path, "Soubor neobsahuje žádný biom.");
        }

        if (file.Biomes.Count > BiomeRegistry.MaxBiomes)
        {
            throw new ContentLoadException(path, $"Příliš mnoho biomů ({file.Biomes.Count}), maximum je {BiomeRegistry.MaxBiomes}.");
        }

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var biomes = new List<Biome>(file.Biomes.Count);
        for (int i = 0; i < file.Biomes.Count; i++)
        {
            var biome = ValidateBiome(path, file.Biomes[i], i, resources);
            if (!seenIds.Add(biome.Id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID biomu '{biome.Id}'.");
            }

            biomes.Add(biome);
        }

        ValidateWaterDepthCoverage(path, biomes);
        return new BiomeRegistry(biomes);
    }

    private static Biome ValidateBiome(string path, BiomeDto dto, int index, DefRegistry<Resource> resources)
    {
        string id = RequireId(path, dto.Id, $"Biom na pozici {index}");
        var color = ParseColor(path, dto.MapColor, $"Biom '{id}'");

        if (dto.ColorVariation is < 0 or > 0.5)
        {
            throw new ContentLoadException(path, $"Biom '{id}': 'colorVariation' musí být v rozsahu 0–0.5, je {dto.ColorVariation}.");
        }

        ValueRange depth = ValueRange.Full;
        ValueRange elevation = ValueRange.Full;
        ValueRange moisture = ValueRange.Full;

        // Teplota platí pro vodu i pevninu — teplé moře má útesy, studené zamrzá.
        ValueRange temperature = ParseRange(path, id, "temperatureRange", dto.TemperatureRange, required: false);

        if (dto.IsWater)
        {
            depth = ParseRange(path, id, "depthRange", dto.DepthRange, required: true);
        }
        else
        {
            elevation = ParseRange(path, id, "elevationRange", dto.ElevationRange, required: true);
            moisture = ParseRange(path, id, "moistureRange", dto.MoistureRange, required: false);
        }

        ClickYield? clickYield = null;
        if (dto.ClickYield is not null)
        {
            if (dto.ClickYield.Resource is null || !resources.TryIndexOf(dto.ClickYield.Resource.Trim(), out int resourceIndex))
            {
                throw new ContentLoadException(path, $"Biom '{id}': 'clickYield' odkazuje na neexistující surovinu '{dto.ClickYield.Resource}'.");
            }

            if (dto.ClickYield.Amount is < 1 or > 1000)
            {
                throw new ContentLoadException(path, $"Biom '{id}': 'clickYield.amount' musí být 1–1000, je {dto.ClickYield.Amount}.");
            }

            if (dto.ClickYield.Charges is < 0 or > 10_000)
            {
                throw new ContentLoadException(path, $"Biom '{id}': 'clickYield.charges' musí být 0–10000, je {dto.ClickYield.Charges}.");
            }

            if (dto.ClickYield.RegrowSeconds is < 0 or > 100_000)
            {
                throw new ContentLoadException(path, $"Biom '{id}': 'clickYield.regrowSeconds' musí být 0–100000.");
            }

            // Dorůstání bez vyčerpatelnosti nedává smysl — uzel, který nezmizí,
            // nemá co dorůstat. Tichá past v datech, ne drobnost.
            if (dto.ClickYield.RegrowSeconds > 0 && dto.ClickYield.Charges <= 0)
            {
                throw new ContentLoadException(path,
                    $"Biom '{id}': 'clickYield.regrowSeconds' bez 'charges' — uzel se nevyčerpá, tak nemá co dorůstat.");
            }

            clickYield = new ClickYield(
                resourceIndex, dto.ClickYield.Amount, dto.ClickYield.Charges, dto.ClickYield.RegrowSeconds);
        }

        // Výchozí 1.0 = neutrální biom. Rozsah drží identitu biomů v rozumných mezích
        // (biom smí ekonomiku naklonit, ne rozbít).
        double productionMult = dto.ProductionMult <= 0 ? 1.0 : dto.ProductionMult;
        if (productionMult is < 0.25 or > 3.0)
        {
            throw new ContentLoadException(path, $"Biom '{id}': 'productionMult' musí být 0.25–3.0, je {productionMult}.");
        }

        if (dto.Rocky && dto.IsWater)
        {
            throw new ContentLoadException(path,
                $"Biom '{id}': 'rocky' nedává smysl u vodního biomu — hladina je vodorovná, skála se pod ní nikdy neukáže.");
        }

        if (dto.Void && (dto.IsWater || clickYield is not null))
        {
            throw new ContentLoadException(path,
                $"Biom '{id}': 'void' (bez země) nemůže být voda ani mít výnos kliknutím — v oblacích není co sebrat.");
        }

        return new Biome(id, color, (float)dto.ColorVariation, dto.IsWater,
            depth, elevation, moisture, temperature, clickYield, productionMult, dto.Natural ?? true,
            dto.Rocky, dto.Void);
    }

    private static ValueRange ParseRange(string path, string biomeId, string field, double[]? values, bool required)
    {
        if (values is null)
        {
            return required
                ? throw new ContentLoadException(path, $"Biom '{biomeId}' nemá vyplněné pole '{field}'.")
                : ValueRange.Full;
        }

        if (values.Length != 2)
        {
            throw new ContentLoadException(path, $"Biom '{biomeId}': pole '{field}' musí mít přesně 2 hodnoty [min, max].");
        }

        double min = values[0], max = values[1];
        if (min < 0 || max > 1 || min > max)
        {
            throw new ContentLoadException(path, $"Biom '{biomeId}': '{field}' = [{min}, {max}] musí splňovat 0 ≤ min ≤ max ≤ 1.");
        }

        return new ValueRange((float)min, (float)max);
    }

    /// <summary>
    /// Vodní biomy musí hloubkami pokrýt celý interval 0–1, jinak by generátor pro některou
    /// hloubku neměl co vybrat. Kontroluje se tady, aby díra v datech spadla při startu.
    /// </summary>
    private static void ValidateWaterDepthCoverage(string path, List<Biome> biomes)
    {
        var water = biomes.Where(b => b.IsWater).OrderBy(b => b.DepthRange.Min).ToList();
        if (water.Count == 0)
        {
            throw new ContentLoadException(path, "Chybí vodní biom (isWater = true) — moře by nemělo jak vypadat.");
        }

        const float epsilon = 0.0001f;
        if (water[0].DepthRange.Min > epsilon)
        {
            throw new ContentLoadException(path, $"Hloubky vodních biomů nepokrývají mělčinu: nejnižší 'depthRange' začíná na {water[0].DepthRange.Min}, musí od 0.");
        }

        float covered = water[0].DepthRange.Max;
        foreach (var biome in water.Skip(1))
        {
            if (biome.DepthRange.Min > covered + epsilon)
            {
                throw new ContentLoadException(path, $"Díra v pokrytí hloubek vodních biomů mezi {covered} a {biome.DepthRange.Min} (biom '{biome.Id}').");
            }

            covered = MathF.Max(covered, biome.DepthRange.Max);
        }

        if (covered < 1f - epsilon)
        {
            throw new ContentLoadException(path, $"Hloubky vodních biomů pokrývají jen 0–{covered}, hlubina až do 1 chybí.");
        }
    }

    // ----- suroviny -----

    private DefRegistry<Resource> LoadResources(string path)
    {
        var file = ReadFile<ResourcesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.Resources is not { Count: > 0 })
        {
            throw new ContentLoadException(path, "Soubor neobsahuje žádnou surovinu.");
        }

        var resources = new List<Resource>(file.Resources.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < file.Resources.Count; i++)
        {
            var dto = file.Resources[i];
            string id = RequireId(path, dto.Id, $"Surovina na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID suroviny '{id}'.");
            }

            var color = ParseColor(path, dto.MapColor, $"Surovina '{id}'");
            if (dto.StartAmount < 0)
            {
                throw new ContentLoadException(path, $"Surovina '{id}': 'startAmount' nesmí být záporný, je {dto.StartAmount}.");
            }

            if (dto.BaseStorage <= 0)
            {
                throw new ContentLoadException(path, $"Surovina '{id}': 'baseStorage' musí být kladný, je {dto.BaseStorage}.");
            }

            if (dto.StartAmount > dto.BaseStorage)
            {
                throw new ContentLoadException(path, $"Surovina '{id}': 'startAmount' ({dto.StartAmount}) se nevejde do 'baseStorage' ({dto.BaseStorage}).");
            }

            resources.Add(new Resource(id, color, dto.StartAmount, dto.BaseStorage, dto.ImportOnly));
        }

        return new DefRegistry<Resource>(resources, r => r.Id, "surovina");
    }

    // ----- budovy -----

    private DefRegistry<BuildingDef> LoadBuildings(
        string path, BiomeRegistry biomes, DefRegistry<Resource> resources, SettlementRankLadder ranks,
        IReadOnlyList<string> terraformIds)
    {
        var file = ReadFile<BuildingsFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.Buildings is not { Count: > 0 })
        {
            throw new ContentLoadException(path, "Soubor neobsahuje žádnou budovu.");
        }

        // Dvouprůchodově: nejdřív ID → index (kvůli 'upgradesTo', které míří na jinou budovu).
        var idToIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < file.Buildings.Count; i++)
        {
            string id = RequireId(path, file.Buildings[i].Id, $"Budova na pozici {i}");
            if (!idToIndex.TryAdd(id, i))
            {
                throw new ContentLoadException(path, $"Duplicitní ID budovy '{id}'.");
            }
        }

        var buildings = new List<BuildingDef>(file.Buildings.Count);
        for (int i = 0; i < file.Buildings.Count; i++)
        {
            buildings.Add(ValidateBuilding(
                path, file.Buildings[i], i, biomes, resources, idToIndex, ranks, terraformIds));
        }

        // Vylepšení smí půdorys ZVĚTŠIT, ale nikdy zmenšit — kontrola po sestavení.
        //
        // Růst dává smysl: nejvyšší stupeň bydlení je arkologie 3×3 a bylo by
        // divné, kdyby zabírala jednu dlaždici jako chalupa. Simulace před
        // vylepšením ověří, že jsou nové dlaždice volné (viz HasRoomToGrow).
        //
        // Zmenšení naopak nedává smysl žádný a tiše by rozbilo mapu obsazenosti:
        // dlaždice, které budova opustí, by v ní zůstaly zabrané navždy.
        foreach (var building in buildings)
        {
            if (building.HasUpgrade)
            {
                var target = buildings[building.UpgradesToIndex];
                if (target.FootprintWidth < building.FootprintWidth
                    || target.FootprintHeight < building.FootprintHeight)
                {
                    throw new ContentLoadException(path, $"Budova '{building.Id}': vylepšení '{target.Id}' má menší půdorys (vylepšením se budova nesmí zmenšit).");
                }
            }

            // Sloučení dává smysl jen pro 1×1 → 2×2: blok čtyř budov zabírá přesně
            // dvě dlaždice na stranu, takže cíl musí sednout na stejné místo.
            if (building.CanMergeIntoBigger)
            {
                var target = buildings[building.MergesToIndex];
                if (building.FootprintWidth != 1 || building.FootprintHeight != 1)
                {
                    throw new ContentLoadException(path, $"Budova '{building.Id}' má 'mergesTo', ale není 1×1 — slučovat jde jen bloky 2×2 z jednodlaždicových budov.");
                }

                if (target.FootprintWidth != 2 || target.FootprintHeight != 2)
                {
                    throw new ContentLoadException(path, $"Budova '{building.Id}': cíl sloučení '{target.Id}' musí být 2×2, je {target.FootprintWidth}×{target.FootprintHeight}.");
                }
            }
        }

        return new DefRegistry<BuildingDef>(buildings, b => b.Id, "budova");
    }

    private BuildingDef ValidateBuilding(
        string path, BuildingDto dto, int index, BiomeRegistry biomes, DefRegistry<Resource> resources,
        Dictionary<string, int> idToIndex, SettlementRankLadder ranks, IReadOnlyList<string> terraformIds)
    {
        string id = RequireId(path, dto.Id, $"Budova na pozici {index}");
        var color = ParseColor(path, dto.MapColor, $"Budova '{id}'");
        string category = string.IsNullOrWhiteSpace(dto.Category) ? "other" : dto.Category.Trim();

        if (dto.Footprint is not { Length: 2 } || dto.Footprint[0] < 1 || dto.Footprint[1] < 1
            || dto.Footprint[0] > 8 || dto.Footprint[1] > 8)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'footprint' musí být [šířka, výška] v rozsahu 1–8.");
        }

        // Strop je pojistka proti překlepu (přidaná nula), ne návrhové pravidlo.
        // Sto stačilo, dokud největší stavbou byla huť; megastruktura o sedmi
        // dlaždicích na stranu zaměstná víc lidí než celá vesnice.
        if (dto.WorkerSlots is < 0 or > 500)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'workerSlots' musí být 0–500, je {dto.WorkerSlots}.");
        }

        // Strop je pojistka proti překlepu (přidaná nula), ne návrhové pravidlo.
        // Městská věž ubytuje víc lidí, než měla celá hra v době, kdy tenhle
        // limit vznikl.
        if (dto.HousingCapacity is < 0 or > 100_000)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'housingCapacity' musí být 0–100000, je {dto.HousingCapacity}.");
        }

        var buildCost = ParseResourceAmounts(path, id, "buildCost", dto.BuildCost, resources);
        if (buildCost.Count == 0)
        {
            throw new ContentLoadException(path, $"Budova '{id}' nemá vyplněnou cenu 'buildCost'.");
        }

        Recipe? recipe = null;
        if (dto.Recipe is not null)
        {
            var inputs = ParseResourceAmounts(path, id, "recipe.input", dto.Recipe.Input, resources);
            var outputs = ParseResourceAmounts(path, id, "recipe.output", dto.Recipe.Output, resources);

            // Recept bez výstupu dává smysl jen u zdroje sítě, který pálí palivo
            // (rašelinová pec hřeje, dokud má rašelinu). Jinde je to chyba dat:
            // budova by jen tiše spotřebovávala.
            bool burnsFuel = inputs.Count > 0
                && (dto.PowerSupply > 0 || (dto.Networks?.Values.Any(use => use.Supply > 0) ?? false));
            if (outputs.Count == 0 && !burnsFuel)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': recept musí mít aspoň jeden výstup (bez výstupu jen zdroj sítě, který pálí palivo).");
            }

            if (dto.Recipe.TimeTicks is < 1 or > 100_000)
            {
                throw new ContentLoadException(path, $"Budova '{id}': 'recipe.timeTicks' musí být 1–100000, je {dto.Recipe.TimeTicks}.");
            }

            recipe = new Recipe(inputs, outputs, dto.Recipe.TimeTicks);
        }

        if (dto.AllowedBiomes is not { Length: > 0 })
        {
            throw new ContentLoadException(path, $"Budova '{id}' nemá vyplněné 'allowedBiomes'.");
        }

        // Voda a souš se v jedné budově nemíchají. Vodní biomy jsou od té doby,
        // co existuje podmořská vrstva, legitimní stavební plocha — ale budova,
        // která smí „na louku i na dno", by nedávala smysl ani ve hře, ani
        // v kódu: podmořská se pozná právě tím, že jinam nesmí (BuildingDef).
        var mask = new bool[biomes.Count];
        bool sawWater = false;
        bool sawLand = false;
        foreach (var biomeId in dto.AllowedBiomes)
        {
            if (biomeId is null || !biomes.TryIndexOf(biomeId.Trim(), out int biomeIndex))
            {
                throw new ContentLoadException(path, $"Budova '{id}' odkazuje v 'allowedBiomes' na neexistující biom '{biomeId}'.");
            }

            if (biomes[biomeIndex].IsWater)
            {
                sawWater = true;
            }
            else
            {
                sawLand = true;
            }

            if (sawWater && sawLand)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}' má v 'allowedBiomes' vodní i pevninské biomy. Buď stojí na souši, nebo na dně — obojí naráz ne.");
            }

            mask[biomeIndex] = true;
        }

        var storageBonus = ParseResourceAmounts(path, id, "storage", dto.Storage, resources);

        int upgradesToIndex = -1;
        IReadOnlyList<ResourceAmount> upgradeCost = Array.Empty<ResourceAmount>();
        if (!string.IsNullOrWhiteSpace(dto.UpgradesTo))
        {
            if (!idToIndex.TryGetValue(dto.UpgradesTo.Trim(), out upgradesToIndex))
            {
                throw new ContentLoadException(path, $"Budova '{id}' odkazuje ve 'upgradesTo' na neexistující budovu '{dto.UpgradesTo}'.");
            }

            if (upgradesToIndex == index)
            {
                throw new ContentLoadException(path, $"Budova '{id}' se nemůže vylepšit sama na sebe.");
            }

            upgradeCost = ParseResourceAmounts(path, id, "upgradeCost", dto.UpgradeCost, resources);
            if (upgradeCost.Count == 0)
            {
                throw new ContentLoadException(path, $"Budova '{id}' má 'upgradesTo', ale chybí 'upgradeCost'.");
            }
        }

        if (dto.PowerSupply is < 0 or > 1_000_000 || dto.PowerDemand is < 0 or > 1_000_000)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'powerSupply' i 'powerDemand' musí být 0–1000000.");
        }

        if (dto.ServiceValue is < 0 or > 1_000_000)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'serviceValue' musí být 0–1000000, je {dto.ServiceValue}.");
        }

        var pollution = ParseBuildingPollution(path, id, dto.Pollution);

        // Údržba musí mít protihodnotu, jinak je to jen daň za nic. Legitimní
        // důvody: budova obsluhuje lidi (serviceValue), čistí okolí (čističku taky
        // nemá smysl postavit a zapomenout na ni), hlídá obzor — pátrací stanice
        // nic nevyrábí a přesto se vyplatí ji držet v provozu — nebo plaví dřevo
        // po řece, což taky nic nevyrábí a přesto to dopravu šetří.
        var upkeep = ParseResourceAmounts(path, id, "upkeep", dto.Upkeep, resources);
        if (upkeep.Count > 0 && dto.ServiceValue <= 0 && pollution?.IsCleaner != true
            && dto.ScoutRadius <= 0 && dto.Raft is null)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' má 'upkeep', ale nulový 'serviceValue', nic nečistí a nic nehlídá — "
                + "platila by se údržba za nic.");
        }

        // Sloučení bloku 2×2: cíl se řeší přes ID → index stejně jako vylepšení.
        // Technologie se sem NEuvádí — cíl se odemyká běžným 'unlocks' v tech.json
        // a slučovat jde, až když je odemčený. Jeden mechanismus místo dvou.
        int mergesToIndex = -1;
        var mergeCost = Array.Empty<ResourceAmount>() as IReadOnlyList<ResourceAmount>;
        if (!string.IsNullOrWhiteSpace(dto.MergesTo))
        {
            if (!idToIndex.TryGetValue(dto.MergesTo.Trim(), out mergesToIndex))
            {
                throw new ContentLoadException(path, $"Budova '{id}' odkazuje v 'mergesTo' na neexistující budovu '{dto.MergesTo}'.");
            }

            if (mergesToIndex == index)
            {
                throw new ContentLoadException(path, $"Budova '{id}' se nemůže sloučit sama na sebe.");
            }

            mergeCost = ParseResourceAmounts(path, id, "mergeCost", dto.MergeCost, resources);
        }

        var adjacency = ParseAdjacency(path, id, dto.Adjacency, recipe, biomes);

        if (dto.TerrainHarvestRadius is < 0 or > 32)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'terrainHarvestRadius' musí být 0–32, je {dto.TerrainHarvestRadius}.");
        }

        // Těžit z krajiny může jen budova, která něco vyrábí bez dovezených vstupů.
        // Jinak by data slibovala mechaniku, která se nemá čeho chytit.
        if (dto.TerrainHarvestRadius > 0 && recipe is null)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' má 'terrainHarvestRadius', ale nic nevyrábí — nemá co z krajiny brát.");
        }

        // Dohled: příliš velký okruh by jednou budovou odhalil půl světa a mlha
        // by přestala být důvod někam jít.
        if (dto.ScoutRadius is < 0 or > 120)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'scoutRadius' musí být 0–120, je {dto.ScoutRadius}.");
        }

        // Reforestace: příliš velký okruh by z jedné školky udělal nekonečný les
        // a těžba by přestala mít cenu.
        if (dto.ReforestRadius is < 0 or > 24)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'reforestRadius' musí být 0–24, je {dto.ReforestRadius}.");
        }

        // Doba stavby: strop je tu proto, aby překlep v datech neudělal budovu,
        // která se staví déle, než kdo kdy bude hrát.
        if (dto.BuildTicks is < 0 or > 1_000_000)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'buildTicks' musí být 0–1000000, je {dto.BuildTicks}.");
        }

        // Projekt se staví vkládáním, ne časem: jeho „doba stavby" je jen měřítko
        // postupu a dopočítá se ze stupňů. Zadaná doba by lhala.
        var project = ParseProject(path, id, dto.Project, resources, biomes);
        if (project is not null && dto.BuildTicks != 0)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' je projekt (staví se vkládáním po stupních) — 'buildTicks' vynech, dopočítá se.");
        }

        int buildTicks = project?.TotalUnits ?? dto.BuildTicks;

        int terraformAction = ParseTerraformAction(path, id, dto, terraformIds);

        // Fáze stavby: obsah, ne mechanika. Validují se přísně, protože chyba
        // se jinak projeví až tím, že se div desítky minut kreslí špatně —
        // a to nikdo nespojí s daty.
        IReadOnlyList<BuildStage>? stages = null;
        if (dto.Stages is { Count: > 0 })
        {
            if (buildTicks <= 0)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}' má 'stages', ale staví se okamžitě ('buildTicks' je 0) — fáze by nikdo neviděl.");
            }

            var parsed = new List<BuildStage>(dto.Stages.Count);
            double previous = double.NegativeInfinity;
            foreach (var stage in dto.Stages)
            {
                if (stage.AtProgress is < 0 or > 1)
                {
                    throw new ContentLoadException(path,
                        $"Budova '{id}': 'stages.atProgress' musí být 0–1, je {stage.AtProgress}.");
                }

                if (stage.AtProgress <= previous)
                {
                    throw new ContentLoadException(path,
                        $"Budova '{id}': fáze stavby musí být vzestupné, {stage.AtProgress} přišlo po {previous}.");
                }

                if (string.IsNullOrWhiteSpace(stage.Sprite))
                {
                    throw new ContentLoadException(path, $"Budova '{id}': fáze stavby bez 'sprite'.");
                }

                previous = stage.AtProgress;
                parsed.Add(new BuildStage(stage.AtProgress, stage.Sprite.Trim()));
            }

            if (parsed[0].AtProgress > 0)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': první fáze musí začínat na 0, jinak by se od položení nekreslilo nic.");
            }

            stages = parsed;
        }

        DefenseRule? defense = null;
        if (dto.Defense is { } defenseDto)
        {
            // Věž bez dostřelu nebo bez poškození vypadá v datech jako obrana
            // a nikdy nic neudělá — přesně ten druh tiché chyby, kterou
            // fail-fast existuje chytat.
            if (defenseDto.Range <= 0 || defenseDto.Damage <= 0)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': 'defense' musí mít kladný 'range' i 'damage', jinak se nebrání.");
            }

            defense = new DefenseRule(defenseDto.Range, defenseDto.Damage, Math.Max(1, defenseDto.IntervalTicks));
        }

        // Podmořská = smí stát jen na vodě. Odvozuje se, nezadává (viz BuildingDef).
        bool subsea = IsWaterOnly(mask, biomes);
        if (subsea && dto.SubseaAnchor)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' je podmořská a zároveň 'subseaAnchor' — kotva musí stát na břehu, jinak nemá co otevírat.");
        }

        return new BuildingDef(
            id, category, color, dto.Footprint[0], dto.Footprint[1],
            dto.WorkerSlots, dto.HousingCapacity, buildCost, recipe, mask,
            storageBonus, dto.AutoBuild, dto.Buildable ?? true, upgradesToIndex, upgradeCost,
            dto.PowerSupply, dto.PowerDemand, dto.RequiresAdjacentWater,
            dto.ServiceValue, upkeep, mergesToIndex, mergeCost, adjacency, buildTicks,
            dto.TerrainHarvestRadius, pollution, ParseMinSettlementRank(path, id, dto.MinSettlementRank, ranks),
            ParseMilestones(path, id, dto.Milestones),
            ParseSpectacle(path, id, dto.Spectacle),
            dto.ReforestRadius,
            dto.ScoutRadius,
            terraformAction,
            dto.TerraformRadius,
            Math.Clamp(dto.Paving ?? 1.0, 0.0, 1.0),
            subsea,
            dto.SubseaAnchor,
            defense,
            stages,
            ParseRaft(path, id, dto.Raft, resources),
            ParseBuildingSound(path, id, dto.Sound),
            ReadVisualHeight(path, id, dto.VisualHeight),
            ParseUnlockedBy(path, $"Budova '{id}'", dto.UnlockedBy),
            ParseLook(path, id, dto.Look),
            project,
            ParseNetworks(path, id, dto.Networks),
            ParseSupplyTime(path, id, dto.SupplyTime),
            ParseShelters(path, id, dto.Shelter),
            ReadTradeCapacity(path, id, dto.TradeCapacity),
            dto.Stilted,
            ReadFerryReach(path, id, dto.FerryReach),
            ParseLavaRole(path, id, dto.Lava),
            dto.Forecasts,
            ParseFloraRole(path, id, dto.Flora));
    }

    /// <summary>Co budova dělá s lávou: nic, <c>wall</c> (hráz), <c>channel</c> (kanál).</summary>
    private static LavaRole ParseLavaRole(string path, string id, string? value) => value?.Trim() switch
    {
        null or "" => LavaRole.None,
        "wall" => LavaRole.Wall,
        "channel" => LavaRole.Channel,
        _ => throw new ContentLoadException(path, $"Budova '{id}': neznámé 'lava' '{value}' (wall, channel)."),
    };

    private static FloraRole ParseFloraRole(string path, string id, string? value) => value?.Trim() switch
    {
        null or "" => FloraRole.None,
        "pruner" => FloraRole.Pruner,
        "barrier" => FloraRole.Barrier,
        _ => throw new ContentLoadException(path, $"Budova '{id}': neznámé 'flora' '{value}' (pruner, barrier)."),
    };

    /// <summary>Dosah přístaviště trajektu: 0 = není přístaviště, nejvýš 24 dlaždic.</summary>
    private static int ReadFerryReach(string path, string id, int reach)
    {
        if (reach is < 0 or > 24)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'ferryReach' musí být 0–24, je {reach}.");
        }

        return reach;
    }

    /// <summary>Kapacita přístavu (jednotek za sekundu): 0 = není přístav, nejvýš milion.</summary>
    private static double ReadTradeCapacity(string path, string id, double capacity)
    {
        if (capacity is < 0 or > 1_000_000 || double.IsNaN(capacity))
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'tradeCapacity' musí být 0–1 000 000, je {capacity}.");
        }

        return capacity;
    }

    /// <summary>ID přírodních jevů světa v pořadí souboru (viz <see cref="LoadHazards"/>).</summary>
    private IReadOnlyList<string> _hazardIds = Array.Empty<string>();

    /// <summary>Před čím budova chrání: jev světa a poloměr (1–32 dlaždic).</summary>
    private IReadOnlyList<Shelter>? ParseShelters(string path, string id, Dictionary<string, int>? dto)
    {
        if (dto is not { Count: > 0 })
        {
            return null;
        }

        var result = new List<Shelter>(dto.Count);
        foreach (var (hazardId, radius) in dto)
        {
            int index = -1;
            for (int i = 0; i < _hazardIds.Count; i++)
            {
                if (_hazardIds[i] == hazardId)
                {
                    index = i;
                }
            }

            if (index < 0)
            {
                throw new ContentLoadException(path, $"Budova '{id}' chrání před neexistujícím jevem '{hazardId}'.");
            }

            if (radius is < 1 or > 32)
            {
                throw new ContentLoadException(path, $"Budova '{id}': ochrana před '{hazardId}' musí mít poloměr 1–32, má {radius}.");
            }

            result.Add(new Shelter(index, radius));
        }

        return result;
    }

    /// <summary>
    /// Přírodní jevy světa (svety-design.md 7.3). Soubor mají jen světy, které
    /// jevy mají; Domovina žádné. Rozvrh musí dávat smysl: bouře kratší než
    /// rozestup, varování před ní, zasypání na rozumnou dobu.
    /// </summary>
    private static HazardCatalog LoadHazards(string path, HazardsFileDto? file, DefRegistry<WeatherDef> weather, BiomeRegistry biomes)
    {
        if (file is null)
        {
            return HazardCatalog.Empty;
        }

        CheckSchemaVersion(path, file.SchemaVersion);
        var result = new List<HazardDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Hazards ?? new List<HazardDto>())
        {
            string id = RequireId(path, dto.Id, $"Přírodní jev na pozici {result.Count}");
            if (!seen.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID přírodního jevu '{id}'.");
            }

            string owner = $"Jev '{id}'";
            var behavior = dto.Behavior?.Trim() switch
            {
                "weather_burial" => HazardBehavior.WeatherBurial,
                "tides" => HazardBehavior.Tides,
                "eruptions" => HazardBehavior.Eruptions,
                "flora_spread" => HazardBehavior.FloraSpread,
                _ => throw new ContentLoadException(path,
                    $"{owner}: neznámé chování '{dto.Behavior}' (známé: weather_burial, tides, eruptions, flora_spread)."),
            };

            if (behavior == HazardBehavior.FloraSpread)
            {
                result.Add(new HazardDef(id, behavior, null, Flora: ParseFlora(path, owner, dto, biomes)));
                continue;
            }

            if (behavior == HazardBehavior.Tides)
            {
                result.Add(new HazardDef(id, behavior, null, ParseTide(path, owner, dto, biomes)));
                continue;
            }

            if (behavior == HazardBehavior.Eruptions)
            {
                result.Add(new HazardDef(id, behavior, null, Eruption: ParseEruption(path, owner, dto, biomes, weather)));
                continue;
            }

            if (dto.CoastTiles is < 0 or > 8)
            {
                throw new ContentLoadException(path, $"{owner}: 'coastTiles' musí být 0–8, je {dto.CoastTiles}.");
            }

            if (dto.IntervalSeconds < 60 || dto.FirstAfterSeconds < 0)
            {
                throw new ContentLoadException(path, $"{owner}: 'intervalSeconds' musí být aspoň 60 a 'firstAfterSeconds' nezáporné.");
            }

            if (dto.SweepSeconds <= 0 || dto.SweepSeconds + dto.WarningSeconds >= dto.IntervalSeconds * (1 - dto.IntervalJitter))
            {
                throw new ContentLoadException(path,
                    $"{owner}: bouře i s varováním ('sweepSeconds' + 'warningSeconds') se musí vejít do rozestupu, jinak by se překrývaly.");
            }

            if (dto.IntervalJitter is < 0 or > 0.9 || dto.WarningSeconds < 0)
            {
                throw new ContentLoadException(path, $"{owner}: 'intervalJitter' musí být 0–0,9 a 'warningSeconds' nezáporné.");
            }

            if (dto.BandTiles is < 2 or > 400 || dto.BurySeconds is < 1 or > 3600 || dto.SolarDim is < 0 or > 1 || dto.MinBuildings < 0)
            {
                throw new ContentLoadException(path,
                    $"{owner}: 'bandTiles' 2–400, 'burySeconds' 1–3600, 'solarDim' 0–1, 'minBuildings' nezáporné.");
            }

            int weatherIndex = -1;
            if (dto.Weather is not null && !weather.TryIndexOf(dto.Weather, out weatherIndex))
            {
                throw new ContentLoadException(path, $"{owner}: počasí '{dto.Weather}' neexistuje.");
            }

            var look = dto.Look?.Trim() switch
            {
                null or "" or "mound" => BurialLook.Mound,
                "storm" => BurialLook.Storm,
                _ => throw new ContentLoadException(path, $"{owner}: neznámý 'look' '{dto.Look}' (známé: mound, storm)."),
            };

            result.Add(new HazardDef(id, behavior, new BurialRule(
                dto.FirstAfterSeconds, dto.IntervalSeconds, dto.IntervalJitter, dto.WarningSeconds, dto.SweepSeconds,
                dto.BandTiles, dto.BurySeconds, weatherIndex, dto.SolarDim, dto.MinBuildings, dto.CoastTiles,
                dto.MoundColor is null ? null : ParseColor(path, dto.MoundColor, $"{owner} ('moundColor')"), look)));
        }

        if (result.Count(h => h.Behavior == HazardBehavior.Tides) > 1)
        {
            throw new ContentLoadException(path, "Svět smí mít nejvýš jeden příliv (hladina moře je jedna).");
        }

        if (result.Count(h => h.Behavior == HazardBehavior.Eruptions) > 1)
        {
            throw new ContentLoadException(path, "Svět smí mít nejvýš jedny erupce (průduchy sdílí jeden rozvrh).");
        }

        if (result.Count(h => h.Behavior == HazardBehavior.FloraSpread) > 1)
        {
            throw new ContentLoadException(path, "Svět smí mít nejvýš jedno šíření flóry (flóra je jedna).");
        }

        return new HazardCatalog(result);
    }

    /// <summary>
    /// Šíření flóry: tepy aspoň po 10 s, hnízdo a flóra jsou existující biomy
    /// souše, flóra roste jen na vyjmenované biomy souše, šance 0–1, dosah
    /// 8–200 dlaždic, obalení 1–3 600 s.
    /// </summary>
    private static FloraRule ParseFlora(string path, string owner, HazardDto dto, BiomeRegistry biomes)
    {
        if (dto.IntervalSeconds < 10 || dto.FirstAfterSeconds < 0 || dto.WarningSeconds < 0
            || dto.WarningSeconds + FloraRule.PulseSeconds >= dto.IntervalSeconds)
        {
            throw new ContentLoadException(path,
                $"{owner}: 'intervalSeconds' aspoň 10, 'firstAfterSeconds' a 'warningSeconds' nezáporné a tep s varováním se vejde do rozestupu.");
        }

        if (dto.SpreadChance is <= 0 or > 1 || dto.ActiveRadius is < 8 or > 200 || dto.WrapSeconds is < 1 or > 3600 || dto.MinBuildings < 0
            || dto.CalmGreenShare is < 0 or > 1)
        {
            throw new ContentLoadException(path,
                $"{owner}: 'spreadChance' (0, 1], 'activeRadius' 8–200, 'wrapSeconds' 1–3600, 'minBuildings' nezáporné, 'calmGreenShare' 0–1.");
        }

        int Land(string field, string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || !biomes.TryIndexOf(value.Trim(), out int index)
                || biomes[index].IsWater || biomes[index].HasNoGround)
            {
                throw new ContentLoadException(path, $"{owner}: '{field}' '{value}' musí být existující biom souše.");
            }

            return index;
        }

        int nest = Land("nestBiome", dto.NestBiome);
        int bloom = Land("bloomBiome", dto.BloomBiome);
        if (dto.SpreadOn is not { Count: > 0 })
        {
            throw new ContentLoadException(path, $"{owner}: chybí 'spreadOn' — na čem flóra roste.");
        }

        var spreadOn = new bool[biomes.Count];
        foreach (string id in dto.SpreadOn)
        {
            spreadOn[Land("spreadOn", id)] = true;
        }

        if (spreadOn[bloom] || spreadOn[nest])
        {
            throw new ContentLoadException(path, $"{owner}: 'spreadOn' nesmí obsahovat flóru ani hnízdo — ty už flórou jsou.");
        }

        return new FloraRule(dto.FirstAfterSeconds, dto.IntervalSeconds, dto.WarningSeconds, nest, bloom, spreadOn,
            dto.SpreadChance, dto.ActiveRadius, dto.WrapSeconds, dto.MinBuildings, dto.CalmGreenShare);
    }

    /// <summary>
    /// Erupce: rozvrh jako u bouře (erupce i s varováním se vejde do rozestupu),
    /// průduch a ztuhlá láva jsou existující biomy (ztuhlá láva je souš), dráha
    /// 4–200 dlaždic, výpadek 1–3 600 s.
    /// </summary>
    private static EruptionRule ParseEruption(string path, string owner, HazardDto dto, BiomeRegistry biomes, DefRegistry<WeatherDef> weather)
    {
        if (dto.IntervalSeconds < 60 || dto.FirstAfterSeconds < 0 || dto.IntervalJitter is < 0 or > 0.9 || dto.WarningSeconds < 0)
        {
            throw new ContentLoadException(path,
                $"{owner}: 'intervalSeconds' aspoň 60, 'firstAfterSeconds' a 'warningSeconds' nezáporné, 'intervalJitter' 0–0,9.");
        }

        if (dto.FlowSeconds <= 0 || dto.FlowSeconds + dto.WarningSeconds >= dto.IntervalSeconds * (1 - dto.IntervalJitter))
        {
            throw new ContentLoadException(path,
                $"{owner}: erupce i s varováním ('flowSeconds' + 'warningSeconds') se musí vejít do rozestupu.");
        }

        if (dto.FlowLength is < 4 or > 200 || dto.LavaSeconds is < 1 or > 3600 || dto.SearchRadius is < 8 or > 200
            || dto.SolarDim is < 0 or > 1 || dto.MinBuildings < 0)
        {
            throw new ContentLoadException(path,
                $"{owner}: 'flowLength' 4–200, 'lavaSeconds' 1–3600, 'searchRadius' 8–200, 'solarDim' 0–1, 'minBuildings' nezáporné.");
        }

        if (string.IsNullOrWhiteSpace(dto.VentBiome) || !biomes.TryIndexOf(dto.VentBiome.Trim(), out int vent))
        {
            throw new ContentLoadException(path, $"{owner}: 'ventBiome' '{dto.VentBiome}' neexistuje.");
        }

        if (string.IsNullOrWhiteSpace(dto.CrustBiome) || !biomes.TryIndexOf(dto.CrustBiome.Trim(), out int crust) || biomes[crust].IsWater)
        {
            throw new ContentLoadException(path, $"{owner}: 'crustBiome' '{dto.CrustBiome}' musí být existující souš (ztuhlá láva).");
        }

        int weatherIndex = -1;
        if (dto.Weather is not null && !weather.TryIndexOf(dto.Weather, out weatherIndex))
        {
            throw new ContentLoadException(path, $"{owner}: počasí '{dto.Weather}' neexistuje.");
        }

        return new EruptionRule(
            dto.FirstAfterSeconds, dto.IntervalSeconds, dto.IntervalJitter, dto.WarningSeconds, dto.FlowSeconds,
            dto.FlowLength, dto.LavaSeconds, vent, crust, dto.SearchRadius, weatherIndex, dto.SolarDim, dto.MinBuildings);
    }

    /// <summary>
    /// Příliv: perioda 60–7 200 s, zaplavovaný biom je souš (voda už pod vodou
    /// je) a rozsah výšek vůči hladině moře je rostoucí dvojice v ±0,3.
    /// </summary>
    private static TideRule ParseTide(string path, string owner, HazardDto dto, BiomeRegistry biomes)
    {
        if (dto.PeriodSeconds is < 60 or > 7200)
        {
            throw new ContentLoadException(path, $"{owner}: 'periodSeconds' musí být 60–7 200, je {dto.PeriodSeconds}.");
        }

        if (string.IsNullOrWhiteSpace(dto.FloodBiome) || !biomes.TryIndexOf(dto.FloodBiome.Trim(), out int biome))
        {
            throw new ContentLoadException(path, $"{owner}: 'floodBiome' '{dto.FloodBiome}' neexistuje.");
        }

        if (biomes[biome].IsWater)
        {
            throw new ContentLoadException(path, $"{owner}: 'floodBiome' '{dto.FloodBiome}' je voda — příliv zaplavuje souš.");
        }

        if (dto.FloodRange is not { Count: 2 } range || range[0] >= range[1] || range[0] < -0.3 || range[1] > 0.3)
        {
            throw new ContentLoadException(path, $"{owner}: 'floodRange' musí být [nízko, vysoko] vůči hladině moře v rozmezí ±0,3.");
        }

        return new TideRule(dto.PeriodSeconds, biome, range[0], range[1]);
    }

    /// <summary>
    /// Hlášky přírodních jevů ve všech jazycích — a směry, odkud jev přichází
    /// („od západu"), když svět nějaký jev má.
    /// </summary>
    private static void CheckHazardNames(string langDirectory, DefRegistry<LanguageDef> languages, HazardCatalog hazards)
    {
        if (hazards.Count == 0)
        {
            return;
        }

        var keys = hazards.Hazards.SelectMany(h => h.TextKeys)
            .Concat(Enumerable.Range(0, 8).Select(d => $"hazard.from.{d}"))
            .Concat(new[] { "hazard.calm", "hazard.buried" });
        foreach (var language in languages.All)
        {
            foreach (string key in keys)
            {
                if (!language.Strings.ContainsKey(key))
                {
                    throw new ContentLoadException(langDirectory, $"Jazyk '{language.Id}' nemá klíč '{key}' (přírodní jevy).");
                }
            }
        }
    }

    /// <summary>Kdy budova dodává do sítí (<c>always</c>, <c>day</c>, <c>night</c>).</summary>
    private static SupplyTime ParseSupplyTime(string path, string id, string? value) => value?.Trim() switch
    {
        null or "" or "always" => SupplyTime.Always,
        "day" => SupplyTime.Day,
        "night" => SupplyTime.Night,
        "storm" => SupplyTime.Storm,
        _ => throw new ContentLoadException(path, $"Budova '{id}': neznámé 'supplyTime' '{value}' (always, day, night, storm)."),
    };

    /// <summary>
    /// Stavba po stupních. Každý stupeň musí něco stát (stupeň zadarmo by se
    /// „postavil" sám kliknutím) a efekt dokončení musí kód znát.
    /// </summary>
    private static ProjectRule? ParseProject(
        string path, string id, ProjectDto? dto, DefRegistry<Resource> resources, BiomeRegistry biomes)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.Stages is not { Count: > 0 } || dto.Stages.Count > 50)
        {
            throw new ContentLoadException(path, $"Budova '{id}': projekt musí mít 1–50 stupňů ('project.stages').");
        }

        var stages = new List<ProjectStage>(dto.Stages.Count);
        for (int i = 0; i < dto.Stages.Count; i++)
        {
            var cost = ParseResourceAmounts(path, id, $"project.stages[{i}].cost", dto.Stages[i].Cost, resources);
            if (cost.Count == 0)
            {
                throw new ContentLoadException(path, $"Budova '{id}': stupeň projektu {i + 1} nic nestojí.");
            }

            stages.Add(new ProjectStage(cost));
        }

        string? effect = string.IsNullOrWhiteSpace(dto.OnComplete) ? null : dto.OnComplete.Trim();
        if (effect is not null && !ProjectRule.KnownEffects.Contains(effect))
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': neznámý efekt dokončení projektu '{dto.OnComplete}' "
                + $"(známé: {string.Join(", ", ProjectRule.KnownEffects)}).");
        }

        string? stageEffect = string.IsNullOrWhiteSpace(dto.OnStage) ? null : dto.OnStage.Trim();
        int radius = 0, toBiome = -1;
        if (stageEffect is not null)
        {
            if (!ProjectRule.KnownStageEffects.Contains(stageEffect))
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': neznámý efekt stupně projektu '{dto.OnStage}' "
                    + $"(známé: {string.Join(", ", ProjectRule.KnownStageEffects)}).");
            }

            // Vysušení potřebuje dosah i cíl: bez dosahu by nevysušilo nic, bez
            // cíle by nevědělo, čím vodu nahradit — a voda za vodu není vysušení.
            if (dto.Radius is < 1 or > 40)
            {
                throw new ContentLoadException(path, $"Budova '{id}': 'project.radius' musí být 1–40, je {dto.Radius}.");
            }

            if (string.IsNullOrWhiteSpace(dto.ToBiome) || !biomes.TryIndexOf(dto.ToBiome.Trim(), out toBiome)
                || biomes[toBiome].IsWater)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': 'project.toBiome' musí být existující suchozemský biom, je '{dto.ToBiome}'.");
            }

            radius = dto.Radius;
        }

        return new ProjectRule(stages, effect, stageEffect, radius, toBiome);
    }

    /// <summary>
    /// O kolik dlaždic budova přerůstá svůj půdorys nahoru po obrazovce.
    ///
    /// <para>Strop je pojistka proti překlepu: budova vysoká dvacet dlaždic by
    /// zakryla půl obrazovky a vypadalo by to jako chyba vykreslování, ne jako
    /// mrakodrap. Nula (nezadáno) znamená „kreslí se přesně na půdorys".</para>
    /// </summary>
    private static int ReadVisualHeight(string path, string id, int value)
    {
        if (value is < 0 or > 8)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'visualHeight' musí být 0–8 dlaždic, je {value}.");
        }

        return value;
    }

    /// <summary>
    /// Zvuk okolí budovy. <c>null</c> u většiny — město, ve kterém zní všechno,
    /// zní jako kaše.
    /// </summary>
    private static BuildingSound? ParseBuildingSound(string path, string id, BuildingSoundDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        // Druh zná kód, ne data: zvuky se syntetizují, takže „cesta k souboru"
        // by ukazovala na nic. Překlep by znamenal budovu, která tiše mlčí.
        if (!Enum.TryParse<SoundLoop>(dto.Loop?.Trim(), ignoreCase: true, out var loop))
        {
            throw new ContentLoadException(
                path,
                $"Budova '{id}': neznámý zvuk '{dto.Loop}' "
                + $"(známé: {string.Join(", ", Enum.GetNames(typeof(SoundLoop)))}).");
        }

        // Nulový dosah nebo hlasitost = budova, která se tváří, že zní, a mlčí.
        if (dto.RadiusTiles <= 0)
        {
            throw new ContentLoadException(path, $"Budova '{id}': 'sound.radiusTiles' musí být kladné.");
        }

        if (dto.Volume is <= 0 or > 1)
        {
            throw new ContentLoadException(
                path, $"Budova '{id}': 'sound.volume' má být 0–1, je {dto.Volume}.");
        }

        return new BuildingSound(loop, dto.RadiusTiles, dto.Volume);
    }

    /// <summary>
    /// Plavení dřeva. <c>null</c> u drtivé většiny budov — dřevo po řece plaví
    /// splav a vytahují ho česle, nic jiného.
    /// </summary>
    private static RaftRule? ParseRaft(
        string path, string id, RaftDto? dto, DefRegistry<Resource> resources)
    {
        if (dto is null)
        {
            return null;
        }

        if (!dto.Drops && !dto.Catches)
        {
            throw new ContentLoadException(
                path, $"Budova '{id}': blok 'raft' nic nedělá — chybí 'drops' i 'catches'.");
        }

        // Jedna budova obojí ne: splav, který si vlastní klády hned vytáhne,
        // by dělal kolečko na místě a hráč by z toho měl jen bonus zadarmo.
        if (dto.Drops && dto.Catches)
        {
            throw new ContentLoadException(
                path, $"Budova '{id}': 'raft' nesmí zároveň pouštět i chytat — bylo by to kolečko na místě.");
        }

        int resourceIndex = -1;
        if (dto.Drops)
        {
            if (string.IsNullOrWhiteSpace(dto.Resource)
                || !resources.TryIndexOf(dto.Resource.Trim(), out resourceIndex))
            {
                throw new ContentLoadException(
                    path, $"Budova '{id}': 'raft.resource' odkazuje na neexistující surovinu '{dto.Resource}'.");
            }

            if (dto.Amount <= 0)
            {
                throw new ContentLoadException(path, $"Budova '{id}': 'raft.amount' musí být kladné.");
            }

            if (dto.IntervalTicks <= 0)
            {
                throw new ContentLoadException(path, $"Budova '{id}': 'raft.intervalTicks' musí být kladné.");
            }
        }

        // Násobič pod 1 by znamenal, že se plavením dřevo ztrácí — pak by řeku
        // nikdo nepoužil a mechanika by ve hře byla jen jako past.
        if (dto.Catches && dto.CatchMultiplier < 1.0)
        {
            throw new ContentLoadException(
                path,
                $"Budova '{id}': 'raft.catchMultiplier' musí být aspoň 1, je {dto.CatchMultiplier} "
                + "— jinak se plavením dřevo ztrácí.");
        }

        return new RaftRule(
            dto.Drops, dto.Catches, resourceIndex, dto.Amount, dto.IntervalTicks,
            dto.Catches ? dto.CatchMultiplier : 0);
    }

    /// <summary>
    /// Smí budova stát <b>jen</b> na vodě? Prázdná maska (budova bez omezení)
    /// se za podmořskou nepovažuje — ta smí všude, což je něco jiného.
    /// </summary>
    private static bool IsWaterOnly(bool[] mask, BiomeRegistry biomes)
    {
        bool any = false;
        for (int i = 0; i < mask.Length && i < biomes.Count; i++)
        {
            if (!mask[i])
            {
                continue;
            }

            if (!biomes[i].IsWater)
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    /// <summary>
    /// Zásah, který budova provádí sama. Chybí-li v datech, budova terén nemění.
    ///
    /// <para>Fail-fast na obě půlky: odkaz na neexistující zásah i „mám akci,
    /// ale nulový dosah" znamenají budovu, která se tváří, že něco umí,
    /// a nikdy nic neudělá.</para>
    /// </summary>
    private static int ParseTerraformAction(
        string path, string id, BuildingDto dto, IReadOnlyList<string> terraformIds)
    {
        if (string.IsNullOrWhiteSpace(dto.TerraformAction))
        {
            if (dto.TerraformRadius > 0)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}' má 'terraformRadius', ale žádnou 'terraformAction' — nic by nedělala.");
            }

            return -1;
        }

        string action = dto.TerraformAction.Trim();
        int found = -1;
        for (int i = 0; i < terraformIds.Count; i++)
        {
            if (string.Equals(terraformIds[i], action, StringComparison.Ordinal))
            {
                found = i;
                break;
            }
        }

        if (found < 0)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' odkazuje na neexistující teraformaci '{action}'.");
        }

        // Příliš velký okruh by z jedné stanice udělal celoplošné přetvoření mapy.
        if (dto.TerraformRadius is < 1 or > 24)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'terraformRadius' musí být 1–24, je {dto.TerraformRadius}.");
        }

        return found;
    }

    /// <summary>
    /// Podívaná megastruktury. Blok je volitelný; neznámý efekt je tichá chyba
    /// obsahu — budova by se tvářila, že něco umí, a nikdy nic neudělala.
    /// </summary>
    private static BuildingSpectacle? ParseSpectacle(string path, string id, BuildingSpectacleDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        var effect = dto.Effect?.Trim().ToLowerInvariant() switch
        {
            "rocket_launch" => SpectacleEffect.RocketLaunch,
            "particle_beam" => SpectacleEffect.ParticleBeam,
            "ring_pulse" => SpectacleEffect.RingPulse,
            "forge_flare" => SpectacleEffect.ForgeFlare,
            "spire_beacon" => SpectacleEffect.SpireBeacon,
            _ => throw new ContentLoadException(path,
                $"Budova '{id}': 'spectacle.effect' zná jen rocket_launch, particle_beam, ring_pulse, "
                + $"forge_flare a spire_beacon, je '{dto.Effect}'."),
        };

        // Příliš častá podívaná přestane být podívanou a stane se blikáním.
        if (dto.IntervalSeconds is < 1 or > 3600)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'spectacle.intervalSeconds' musí být 1–3600, je {dto.IntervalSeconds}.");
        }

        return new BuildingSpectacle(effect, dto.IntervalSeconds);
    }

    /// <summary>
    /// Milníky za počet budov. Blok je volitelný; když v datech je, musí dávat
    /// smysl — milník „každou nultou budovu" nebo s nulovým bonusem je tichá
    /// chyba obsahu, ne „skoro správně" (fail-fast, CLAUDE.md).
    /// </summary>
    private static BuildingMilestones? ParseMilestones(string path, string id, BuildingMilestonesDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.Every is < 1 or > 10_000)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'milestones.every' musí být 1–10000, je {dto.Every}.");
        }

        if (dto.BonusPerStep <= 0 || dto.BonusPerStep > 5)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'milestones.bonusPerStep' musí být větší než 0 a nejvýš 5, je {dto.BonusPerStep}.");
        }

        // Bez stropu by šla výroba škálovat donekonečna jedním typem budovy.
        if (dto.MaxSteps is < 1 or > 100)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'milestones.maxSteps' musí být 1–100, je {dto.MaxSteps}.");
        }

        return new BuildingMilestones(dto.Every, dto.BonusPerStep, dto.MaxSteps);
    }

    /// <summary>
    /// Přeloží požadovaný stupeň sídla z ID na index. Neznámé ID je tichá chyba
    /// obsahu — budova by se dala postavit kdekoli, i když data slibují opak.
    /// </summary>
    private static int ParseMinSettlementRank(string path, string id, string? rankId, SettlementRankLadder ranks)
    {
        if (string.IsNullOrWhiteSpace(rankId))
        {
            return -1;
        }

        int index = ranks.IndexOf(rankId.Trim());
        if (index < 0)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' vyžaduje stupeň sídla '{rankId}', který v settlement-ranks.json neexistuje.");
        }

        return index;
    }

    /// <summary>
    /// Dopad budovy na okolí. Blok je volitelný (drtivá většina budov okolí neřeší),
    /// ale když v datech je, musí něco dělat — prázdný slib je tichá chyba obsahu.
    /// </summary>
    private static PollutionOutput? ParseBuildingPollution(string path, string id, BuildingPollutionDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        var output = new PollutionOutput(dto.Air, dto.Water, dto.Soil);
        if (output.IsNeutral)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' má blok 'pollution', ale samé nuly — buď ho vyplň, nebo smaž.");
        }

        // Strop je proti překlepu v datech: budova, která za sekundu vyrobí tisíc
        // jednotek špíny, by mapu zamořila dřív, než ji hráč stihne uvidět.
        foreach (double value in new[] { dto.Air, dto.Water, dto.Soil })
        {
            if (Math.Abs(value) > 100)
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': hodnoty v 'pollution' musí být v rozsahu −100 až 100, je {value}.");
            }
        }

        return output;
    }

    /// <summary>
    /// Načte pravidlo bonusu za okolí. Blok je volitelný; když ale v datech je,
    /// musí dávat smysl — bonus bez výroby ani bonus s nulovým stropem není
    /// „skoro správně", je to tichá chyba obsahu (fail-fast, CLAUDE.md).
    /// </summary>
    private static AdjacencyRule? ParseAdjacency(
        string path, string id, AdjacencyDto? dto, Recipe? recipe, BiomeRegistry biomes)
    {
        if (dto is null)
        {
            return null;
        }

        if (recipe is null)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}' má 'adjacency', ale nic nevyrábí — bonus za okolí by se neprojevil.");
        }

        var biomeMask = ParseBiomeMask(path, $"Budova '{id}' v 'adjacency'", dto.Biomes, biomes);

        if (dto.Radius is < 1 or > 8)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'adjacency.radius' musí být 1–8, je {dto.Radius}.");
        }

        if (dto.PerTile <= 0 || dto.PerTile > 1)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'adjacency.perTile' musí být větší než 0 a nejvýš 1, je {dto.PerTile}.");
        }

        if (dto.Max <= 0 || dto.Max > 10)
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': 'adjacency.max' musí být větší než 0 a nejvýš 10, je {dto.Max}.");
        }

        return new AdjacencyRule(biomeMask, dto.Radius, dto.PerTile, dto.Max);
    }

    // ----- tech tree -----

    private DefRegistry<TechDef> LoadTech(string path, DefRegistry<BuildingDef> buildings, DefRegistry<Resource> resources)
    {
        // Tech tree je volitelný — bez souboru je registr prázdný a vše je odemčené.
        if (!HasFile(path))
        {
            return new DefRegistry<TechDef>(Array.Empty<TechDef>(), t => t.Id, "technologie", allowEmpty: true);
        }

        var file = ReadFile<TechFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Techs ?? new List<TechDto>();
        var idToIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            string id = RequireId(path, dtos[i].Id, $"Technologie na pozici {i}");
            if (!idToIndex.TryAdd(id, i))
            {
                throw new ContentLoadException(path, $"Duplicitní ID technologie '{id}'.");
            }
        }

        var techs = new List<TechDef>(dtos.Count);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = dto.Id!.Trim();

            var cost = ParseResourceAmounts(path, id, "cost", dto.Cost, resources);
            if (cost.Count == 0)
            {
                throw new ContentLoadException(path, $"Technologie '{id}' nemá vyplněnou cenu 'cost'.");
            }

            var prereqs = new List<int>();
            foreach (var prereqId in dto.Prerequisites ?? Array.Empty<string>())
            {
                if (prereqId is null || !idToIndex.TryGetValue(prereqId.Trim(), out int prereqIndex))
                {
                    throw new ContentLoadException(path, $"Technologie '{id}' odkazuje na neexistující prerekvizitu '{prereqId}'.");
                }

                if (prereqIndex == i)
                {
                    throw new ContentLoadException(path, $"Technologie '{id}' nemůže být svou vlastní prerekvizitou.");
                }

                prereqs.Add(prereqIndex);
            }

            var unlocks = new List<int>();
            foreach (var buildingId in dto.Unlocks ?? Array.Empty<string>())
            {
                if (buildingId is null || !buildings.TryIndexOf(buildingId.Trim(), out int buildingIndex))
                {
                    throw new ContentLoadException(path, $"Technologie '{id}' odemyká neexistující budovu '{buildingId}'.");
                }

                unlocks.Add(buildingIndex);
            }

            // Cíl efektu je naopak ODKAZ — překlep v názvu suroviny by znamenal
            // vylepšení, které tiše nedělá nic (CLAUDE.md: fail-fast).
            int targetResource = -1;
            if (!string.IsNullOrWhiteSpace(dto.TargetResource)
                && !resources.TryIndexOf(dto.TargetResource.Trim(), out targetResource))
            {
                throw new ContentLoadException(
                    path, $"Technologie '{id}' míří na neexistující surovinu '{dto.TargetResource}'.");
            }

            string effect = dto.Effect?.Trim() ?? string.Empty;
            int maxLevel = dto.MaxLevel <= 0 ? 1 : dto.MaxLevel;
            if (maxLevel > 20)
            {
                throw new ContentLoadException(path,
                    $"Technologie '{id}': 'maxLevel' je {maxLevel} — přes dvacet úrovní je jen klikání navíc.");
            }

            // Opakovat se dá jen bonus. Kdyby šlo opakovat odemčení budovy, druhá
            // úroveň by nedělala vůbec nic a hráč by za ni zaplatil.
            if (maxLevel > 1 && effect.Length == 0)
            {
                throw new ContentLoadException(path,
                    $"Technologie '{id}' má 'maxLevel' {maxLevel}, ale žádný 'effect' — další úrovně by nic nedělaly.");
            }

            // Efekt se NEvaliduje proti seznamu — neznámý se za běhu tiše ignoruje
            // (behavior-ID hook, data smí předběhnout kód).
            techs.Add(new TechDef(
                id, cost, prereqs, unlocks, effect, dto.Magnitude, targetResource, maxLevel));
        }

        return new DefRegistry<TechDef>(techs, t => t.Id, "technologie", allowEmpty: true);
    }

    // ----- Vzestup (prestige) -----

    /// <summary>
    /// Behavior-ID trvalých bonusů (Vzestup i pasivní efekty technologií). Seznam je
    /// tu proto, aby překlep v datech spadl hned při startu, ne aby se za hodinu
    /// hraní tiše nic nedělo. Přidání nového efektu = zápis sem + větev v
    /// <c>Simulation.RecomputeBonuses</c>.
    /// </summary>
    private static readonly HashSet<string> KnownPrestigeEffects = new(StringComparer.Ordinal)
    {
        "production_mult", "harvest_mult", "growth_mult", "housing_mult", "storage_mult", "start_resources", "offline_mult",
        "crit_chance", "jackpot_chance", "discovery_luck", "festival_power", "research_discount", "autobuild_speed",
        "combo_power", "research_speed",

        // Světy galaxie (svety-design.md 2.6): vylepšení Vzestupu, která sahají
        // na pravidlo světa — síť (voda, teplo, vztlak) a přírodní jevy.
        "network_supply", "network_demand", "network_range", "hazard_resistance",
    };

    /// <summary>
    /// Efekty Odkazu: všechno co Vzestup, plus dva navíc, které míří na
    /// <b>samotné vzestupování</b>. Ty dva jsou důvod, proč druhá vrstva vůbec
    /// existuje — kdyby uměla jen „ještě víc výroby", byl by Odkaz jen dražší
    /// Vzestup a hráč by neměl důvod ho udělat.
    /// </summary>
    private static readonly HashSet<string> KnownLegacyEffects =
        new(KnownPrestigeEffects, StringComparer.Ordinal)
        {
            "ascension_points_mult", "ascension_discount",

            // Automatický výzkum patří výhradně sem: v první hře je klikání ve
            // stromu součást hry, teprve po několika Vzestupech z něj zbyde
            // rutina, kterou má smysl automatizovat.
            "auto_research",

            // Dědictví: tyhle tři ruší část samotného resetu. Do Vzestupu
            // nepatří — ten reset provádí, takže by si protiřečil.
            "keep_techs", "keep_buildings", "keep_map",
            "keep_roads", "keep_resources", "keep_wonders", "keep_history",
        };

    private (PrestigeConfig Config, DefRegistry<PrestigeUpgradeDef> Upgrades) LoadPrestige(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        var file = ReadFile<PrestigeFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.Ascension?.Requirement is null || file.Ascension.Points is null)
        {
            throw new ContentLoadException(path, "Chybí blok 'ascension' s 'requirement' a 'points'.");
        }

        var requirement = ParseCondition(path, "ascension.requirement", file.Ascension.Requirement, resources, buildings, techs);
        var points = file.Ascension.Points;
        if (points.Divisor < 1)
        {
            throw new ContentLoadException(path, $"'ascension.points.divisor' musí být ≥ 1, je {points.Divisor}.");
        }

        var (pointsMetric, pointsParam) = ParseMetric(
            path, "ascension.points", points.Metric, points.Resource, building: null, tech: null, resources, buildings, techs);

        var upgrades = ParsePermanentUpgrades(
            path, file.Upgrades, KnownPrestigeEffects, keyPrefix: "prestige", what: "Upgrade Vzestupu", resources);

        // Bez zadaného růstu se práh nemění (zpětně kompatibilní starší data).
        double requirementGrowth = file.Ascension.RequirementGrowth <= 0 ? 1.0 : file.Ascension.RequirementGrowth;
        if (requirementGrowth is < 1.0 or > 100.0)
        {
            throw new ContentLoadException(path, $"'ascension.requirementGrowth' musí být 1–100, je {requirementGrowth}.");
        }

        // Nezadaná mocnina = lineárně (stará data).
        double pointsExponent = points.Exponent <= 0 ? 1.0 : points.Exponent;
        if (pointsExponent is < 0.1 or > 2.0)
        {
            throw new ContentLoadException(path, $"'ascension.points.exponent' musí být 0,1–2, je {pointsExponent}.");
        }

        var config = new PrestigeConfig(
            requirement, pointsMetric, pointsParam, points.Divisor, requirementGrowth, pointsExponent);
        return (config, new DefRegistry<PrestigeUpgradeDef>(upgrades, u => u.Id, "upgrade Vzestupu", allowEmpty: true));
    }

    /// <summary>
    /// Načte trvalé upgrady jedné prestižní vrstvy. Vzestup i Odkaz mají přesně
    /// stejný tvar dat (efekt, síla, cena, prereky, opakovatelnost) a liší se jen
    /// slovníkem povolených efektů a jmenným prostorem textů — proto jedna metoda
    /// a ne dvě skoro stejné kopie.
    /// </summary>
    private List<PrestigeUpgradeDef> ParsePermanentUpgrades(
        string path,
        List<PrestigeUpgradeDto>? dtoList,
        HashSet<string> knownEffects,
        string keyPrefix,
        string what,
        DefRegistry<Resource> resources)
    {
        var dtos = dtoList ?? new List<PrestigeUpgradeDto>();
        var idToIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            string id = RequireId(path, dtos[i].Id, $"{what} na pozici {i}");
            if (!idToIndex.TryAdd(id, i))
            {
                throw new ContentLoadException(path, $"Duplicitní ID: '{id}'.");
            }
        }

        var upgrades = new List<PrestigeUpgradeDef>(dtos.Count);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = dto.Id!.Trim();
            string effect = (dto.Effect ?? string.Empty).Trim();
            if (!knownEffects.Contains(effect))
            {
                throw new ContentLoadException(path, $"Upgrade '{id}': neznámý efekt '{dto.Effect}' (známé: {string.Join(", ", knownEffects)}).");
            }

            if (dto.Magnitude is <= 0 or > 100)
            {
                throw new ContentLoadException(path, $"Upgrade '{id}': 'magnitude' musí být v (0, 100], je {dto.Magnitude}.");
            }

            if (dto.Cost is < 1 or > 100_000)
            {
                throw new ContentLoadException(path, $"Upgrade '{id}': 'cost' musí být 1–100000, je {dto.Cost}.");
            }

            var prereqs = new List<int>();
            foreach (var prereqId in dto.Prerequisites ?? Array.Empty<string>())
            {
                if (prereqId is null || !idToIndex.TryGetValue(prereqId.Trim(), out int prereqIndex))
                {
                    throw new ContentLoadException(path, $"Upgrade '{id}' odkazuje na neexistující prerekvizitu '{prereqId}'.");
                }

                if (prereqIndex == i)
                {
                    throw new ContentLoadException(path, $"Upgrade '{id}' nemůže být svou vlastní prerekvizitou.");
                }

                prereqs.Add(prereqIndex);
            }

            // Nezadané maximum = jednorázový upgrade (zpětná kompatibilita se
            // staršími daty, kde opakování neexistovalo).
            int maxLevel = dto.MaxLevel <= 0 ? 1 : dto.MaxLevel;
            if (maxLevel > 1000)
            {
                throw new ContentLoadException(path, $"Upgrade '{id}': 'maxLevel' smí být nejvýš 1000, je {maxLevel}.");
            }

            double costGrowth = dto.CostGrowth <= 0 ? 1.0 : dto.CostGrowth;
            if (costGrowth is < 1.0 or > 10.0)
            {
                throw new ContentLoadException(path, $"Upgrade '{id}': 'costGrowth' musí být 1–10, je {costGrowth}.");
            }

            // Cílit jde jen výrobu: „+8 % skla" dává smysl, „+8 % růstu skla" ne.
            int target = -1;
            if (dto.TargetResource is not null)
            {
                if (effect != "production_mult" || !resources.TryIndexOf(dto.TargetResource.Trim(), out target))
                {
                    throw new ContentLoadException(path,
                        $"Upgrade '{id}': 'targetResource' musí být existující surovina a jde jen s efektem production_mult.");
                }
            }

            upgrades.Add(new PrestigeUpgradeDef(id, effect, dto.Magnitude, dto.Cost, prereqs, maxLevel, costGrowth, keyPrefix, target));
        }

        return upgrades;
    }

    /// <summary>
    /// Načte Odkaz. Chybějící soubor <b>není chyba</b> — je to volitelná vrstva
    /// a hra bez ní běží dál (stejně jako Velké dílo nebo víra).
    /// </summary>
    private (LegacyConfig Config, DefRegistry<PrestigeUpgradeDef> Upgrades) LoadLegacy(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        var empty = new DefRegistry<PrestigeUpgradeDef>(
            Array.Empty<PrestigeUpgradeDef>(), u => u.Id, "upgrade Odkazu", allowEmpty: true);
        if (!HasFile(path))
        {
            return (LegacyConfig.Disabled, empty);
        }

        var file = ReadFile<LegacyFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.Leave?.Requirement is null || file.Leave.Points is null)
        {
            throw new ContentLoadException(path, "Chybí blok 'leave' s 'requirement' a 'points'.");
        }

        var requirement = ParseCondition(path, "leave.requirement", file.Leave.Requirement, resources, buildings, techs);
        var points = file.Leave.Points;
        if (points.Divisor < 1)
        {
            throw new ContentLoadException(path, $"'leave.points.divisor' musí být ≥ 1, je {points.Divisor}.");
        }

        var (pointsMetric, pointsParam) = ParseMetric(
            path, "leave.points", points.Metric, points.Resource, building: null, tech: null, resources, buildings, techs);

        double requirementGrowth = file.Leave.RequirementGrowth <= 0 ? 1.0 : file.Leave.RequirementGrowth;
        if (requirementGrowth is < 1.0 or > 100.0)
        {
            throw new ContentLoadException(path, $"'leave.requirementGrowth' musí být 1–100, je {requirementGrowth}.");
        }

        // Na rozdíl od Vzestupu se tu povoluje mocnina > 1: metrika (počet
        // Vzestupů) roste s časem mnohem pomaleji než populace.
        double pointsExponent = points.Exponent <= 0 ? 1.0 : points.Exponent;
        if (pointsExponent is < 0.1 or > 4.0)
        {
            throw new ContentLoadException(path, $"'leave.points.exponent' musí být 0,1–4, je {pointsExponent}.");
        }

        var upgrades = ParsePermanentUpgrades(
            path, file.Upgrades, KnownLegacyEffects, keyPrefix: "legacy", what: "Upgrade Odkazu", resources);

        var config = new LegacyConfig(
            requirement, requirementGrowth, pointsMetric, pointsParam, points.Divisor, pointsExponent);
        return (config, new DefRegistry<PrestigeUpgradeDef>(upgrades, u => u.Id, "upgrade Odkazu", allowEmpty: true));
    }

    // ----- úkoly (quests) -----

    private (DefRegistry<QuestDef> Quests, DynamicQuestConfig Dynamic) LoadQuests(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        var file = ReadFile<QuestFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Quests ?? new List<QuestDto>();
        var quests = new List<QuestDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Úkol na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID úkolu '{id}'.");
            }

            if (dto.Condition is null)
            {
                throw new ContentLoadException(path, $"Úkol '{id}' nemá 'condition'.");
            }

            var condition = ParseCondition(path, $"úkol '{id}'", dto.Condition, resources, buildings, techs);
            var reward = ParseResourceAmounts(path, id, "reward", dto.Reward, resources);
            GoalCondition? retire = dto.RetireWhen is null
                ? null
                : ParseCondition(path, $"úkol '{id}' (retireWhen)", dto.RetireWhen, resources, buildings, techs);
            GoalCondition? active = dto.ActiveWhen is null
                ? null
                : ParseCondition(path, $"úkol '{id}' (activeWhen)", dto.ActiveWhen, resources, buildings, techs);
            var group = (dto.Group ?? "start").Trim().ToLowerInvariant() switch
            {
                "start" => QuestGroup.Start,
                "late" => QuestGroup.Late,
                "star" => QuestGroup.Star,
                "master" => QuestGroup.StarMaster,
                _ => throw new ContentLoadException(path, $"Úkol '{id}': neznámá skupina '{dto.Group}' (povoleno: start, late, star, master)."),
            };
            quests.Add(new QuestDef(id, condition, reward, retire, active, group));
        }

        if (file.Dynamic?.Condition is null)
        {
            throw new ContentLoadException(path, "Chybí blok 'dynamic' s 'condition' (dynamické úkoly).");
        }

        var dynCondition = ParseCondition(path, "dynamic", file.Dynamic.Condition, resources, buildings, techs);
        if (file.Dynamic.TargetGrowth <= 1.0)
        {
            throw new ContentLoadException(path, $"'dynamic.targetGrowth' musí být > 1, je {file.Dynamic.TargetGrowth}.");
        }

        if (file.Dynamic.RewardGrowth < 1.0)
        {
            throw new ContentLoadException(path, $"'dynamic.rewardGrowth' musí být ≥ 1, je {file.Dynamic.RewardGrowth}.");
        }

        var dynReward = ParseResourceAmounts(path, "dynamic", "reward", file.Dynamic.Reward, resources);
        var dynamic = new DynamicQuestConfig(dynCondition, file.Dynamic.TargetGrowth, dynReward, file.Dynamic.RewardGrowth);
        return (new DefRegistry<QuestDef>(quests, q => q.Id, "úkol", allowEmpty: true), dynamic);
    }

    // ----- achievementy -----

    private DefRegistry<AchievementDef> LoadAchievements(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        var file = ReadFile<AchievementFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Achievements ?? new List<AchievementDto>();
        var result = new List<AchievementDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Achievement na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID achievementu '{id}'.");
            }

            if (dto.Condition is null)
            {
                throw new ContentLoadException(path, $"Achievement '{id}' nemá 'condition'.");
            }

            var condition = ParseCondition(path, $"achievement '{id}'", dto.Condition, resources, buildings, techs, allowAccount: true);
            result.Add(new AchievementDef(id, condition, dto.Hidden, string.IsNullOrWhiteSpace(dto.Icon) ? null : dto.Icon.Trim()));
        }

        return new DefRegistry<AchievementDef>(result, a => a.Id, "achievement", allowEmpty: true);
    }

    // ----- události -----

    private DefRegistry<EventDef> LoadEvents(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs)
    {
        var file = ReadFile<EventFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var dtos = file.Events ?? new List<EventDto>();
        var result = new List<EventDef>(dtos.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < dtos.Count; i++)
        {
            var dto = dtos[i];
            string id = RequireId(path, dto.Id, $"Událost na pozici {i}");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID události '{id}'.");
            }

            if (dto.Choices is not { Count: >= 1 })
            {
                throw new ContentLoadException(path, $"Událost '{id}' musí mít aspoň jednu volbu.");
            }

            var choices = new List<EventChoiceDef>(dto.Choices.Count);
            var seenChoiceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var choiceDto in dto.Choices)
            {
                string choiceId = RequireId(path, choiceDto.Id, $"Volba události '{id}'");
                if (!seenChoiceIds.Add(choiceId))
                {
                    throw new ContentLoadException(path, $"Událost '{id}': duplicitní ID volby '{choiceId}'.");
                }

                var cost = ParseResourceAmounts(path, id, $"{choiceId}.cost", choiceDto.Cost, resources);
                var gain = ParseResourceAmounts(path, id, $"{choiceId}.gain", choiceDto.Gain, resources);
                var effect = ParseEventEffect(path, $"{id}.{choiceId}", choiceDto.Effect, resources);
                choices.Add(new EventChoiceDef($"event.{id}.{choiceId}", cost, gain, effect));
            }

            // Podmínka je volitelná — bez ní je událost dostupná od začátku.
            GoalCondition? requirement = dto.Requires is null
                ? null
                : ParseCondition(path, $"událost '{id}'", dto.Requires, resources, buildings, techs);

            result.Add(new EventDef(id, choices, requirement));
        }

        return new DefRegistry<EventDef>(result, e => e.Id, "událost", allowEmpty: true);
    }

    /// <summary>
    /// Dočasný efekt volby. Druh je behavior-ID (výroba / růst); u výroby smí
    /// být surovina, bez ní platí pro všechny. Meze drží efekt měkký: nejhůř
    /// desetina výroby, nejdéle hodina.
    /// </summary>
    private static EventEffectDef? ParseEventEffect(
        string path, string owner, EventEffectDto? dto, DefRegistry<Resource> resources)
    {
        if (dto is null)
        {
            return null;
        }

        var kind = dto.Kind switch
        {
            "production" => EventEffectKind.Production,
            "growth" => EventEffectKind.Growth,
            _ => throw new ContentLoadException(path,
                $"Událost '{owner}': neznámý druh efektu '{dto.Kind}' (povolené: production, growth)."),
        };

        int resource = -1;
        if (!string.IsNullOrEmpty(dto.Resource))
        {
            if (kind != EventEffectKind.Production)
            {
                throw new ContentLoadException(path, $"Událost '{owner}': surovinu smí mít jen efekt 'production'.");
            }

            if (!resources.TryIndexOf(dto.Resource, out resource))
            {
                throw new ContentLoadException(path, $"Událost '{owner}': neznámá surovina efektu '{dto.Resource}'.");
            }
        }

        if (dto.Multiplier is < 0.1 or > 5)
        {
            throw new ContentLoadException(path, $"Událost '{owner}': 'multiplier' musí být 0.1–5, je {dto.Multiplier}.");
        }

        if (dto.Seconds is < 1 or > 3600)
        {
            throw new ContentLoadException(path, $"Událost '{owner}': 'seconds' musí být 1–3600, je {dto.Seconds}.");
        }

        return new EventEffectDef(kind, resource, dto.Multiplier, dto.Seconds);
    }

    /// <summary>
    /// Přeloží podmínku (metrika + práh + odkaz) z JSON na typovaný <see cref="GoalCondition"/>.
    /// Sdílené: Vzestup, úkoly, achievementy. Data říkají „co", kód „jak" — žádná logika v JSON.
    /// </summary>
    /// <param name="allowAccount">
    /// Smí podmínka sahat na metriky účtu (<see cref="MetricKinds.IsAccount"/>)?
    /// Jen achievementy — úkol, zakázka nebo Vzestup by jinak závisely na tom,
    /// kdo hraje, ne na tom, co je ve světě.
    /// </param>
    private GoalCondition ParseCondition(
        string path, string owner, GoalConditionDto dto,
        DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs,
        bool allowAccount = false)
    {
        var (kind, param) = ParseMetric(path, owner, dto.Metric, dto.Resource, dto.Building, dto.Tech, resources, buildings, techs, dto.Rank);
        if (MetricKinds.IsAccount(kind) && !allowAccount)
        {
            throw new ContentLoadException(path, $"{owner}: metrika '{dto.Metric}' patří účtu hráče — smí ji mít jen achievement.");
        }

        // Výzkum je binární (0/1) — bez explicitního prahu se bere 1.
        long target = kind == MetricKind.ResearchedTech && dto.Target <= 0 ? 1 : dto.Target;
        if (target < 1)
        {
            throw new ContentLoadException(path, $"{owner}: 'target' musí být ≥ 1, je {dto.Target}.");
        }

        return new GoalCondition(kind, param, target);
    }

    /// <summary>Žebříček hodností sídel — metrika „settlements" na něj odkazuje jménem.</summary>
    private SettlementRankLadder _settlementRanks = SettlementRankLadder.Empty;

    private (MetricKind Kind, int Param) ParseMetric(
        string path, string owner, string? metric, string? resource, string? building, string? tech,
        DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings, DefRegistry<TechDef> techs,
        string? rank = null)
    {
        switch ((metric ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "population": return (MetricKind.Population, -1);
            case "housing": return (MetricKind.HousingCapacity, -1);
            case "buildings": return (MetricKind.TotalBuildings, -1);
            case "ascension": return (MetricKind.AscensionLevel, -1);
            case "day": return (MetricKind.DayNumber, -1);
            case "planted": return (MetricKind.PlantedNodes, -1);
            case "terraformed": return (MetricKind.TerraformedTiles, -1);
            case "merged": return (MetricKind.MergedBuildings, -1);
            case "wonders": return (MetricKind.WondersCompleted, -1);
            case "prayers": return (MetricKind.Prayers, -1);
            case "cities": return (MetricKind.CitiesJoined, -1);
            case "explored": return (MetricKind.Explored, -1);
            case "harvested": return (MetricKind.Harvested, ResolveRef(path, owner, "resource", resource, resources));
            case "resource": return (MetricKind.ResourceStock, ResolveRef(path, owner, "resource", resource, resources));
            case "building": return (MetricKind.BuildingOfType, ResolveRef(path, owner, "building", building, buildings));
            case "research": return (MetricKind.ResearchedTech, ResolveRef(path, owner, "tech", tech, techs));
            case "settlements": return (MetricKind.SettlementsOfRank, ResolveRank(path, owner, rank));
            case "megastructures": return (MetricKind.Megastructures, -1);
            case "grandwork": return (MetricKind.GrandWorkStage, -1);
            case "satellites": return (MetricKind.Satellites, -1);
            case "contracts": return (MetricKind.ContractsCompleted, -1);
            case "airquality": return (MetricKind.AirQuality, -1);
            case "waves": return (MetricKind.DefenceWaves, -1);
            case "calmhazards": return (MetricKind.CalmHazards, -1);
            case "warmwinters": return (MetricKind.WarmWinters, -1);
            case "lavaland": return (MetricKind.LavaLand, -1);
            case "colonies": return (MetricKind.Colonies, -1);
            case "galaxystars": return (MetricKind.GalaxyStars, -1);
            case "masterstars": return (MetricKind.MasterStars, -1);
            case "traderoutes": return (MetricKind.TradeRoutes, -1);
            case "challengeswon": return (MetricKind.ChallengesWon, -1);
            case "project":
                return (MetricKind.ProjectsCompleted,
                    string.IsNullOrWhiteSpace(building) ? -1 : ResolveRef(path, owner, "building", building, buildings));
            default: throw new ContentLoadException(path, $"{owner}: neznámá metrika '{metric}'.");
        }
    }

    private int ResolveRank(string path, string owner, string? rank)
    {
        var ranks = _settlementRanks.Ranks;
        for (int i = 0; i < ranks.Count; i++)
        {
            if (string.Equals(ranks[i].Id, rank?.Trim(), StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new ContentLoadException(path, $"{owner}: metrika 'settlements' vyžaduje platné 'rank', ale '{rank}' neexistuje.");
    }

    private static int ResolveRef<T>(string path, string owner, string field, string? id, DefRegistry<T> registry)
        where T : class
    {
        if (id is null || !registry.TryIndexOf(id.Trim(), out int index))
        {
            throw new ContentLoadException(path, $"{owner}: metrika vyžaduje platné '{field}', ale '{id}' neexistuje.");
        }

        return index;
    }

    private static IReadOnlyList<ResourceAmount> ParseResourceAmounts(
        string path, string ownerId, string field, Dictionary<string, int>? amounts, DefRegistry<Resource> resources)
    {
        if (amounts is null || amounts.Count == 0)
        {
            return Array.Empty<ResourceAmount>();
        }

        var result = new List<ResourceAmount>(amounts.Count);
        foreach (var (resourceId, amount) in amounts)
        {
            if (!resources.TryIndexOf(resourceId, out int resourceIndex))
            {
                throw new ContentLoadException(path, $"Budova '{ownerId}': '{field}' odkazuje na neexistující surovinu '{resourceId}'.");
            }

            if (amount <= 0)
            {
                throw new ContentLoadException(path, $"Budova '{ownerId}': '{field}.{resourceId}' musí být kladné, je {amount}.");
            }

            result.Add(new ResourceAmount(resourceIndex, amount));
        }

        return result;
    }

    // ----- gameplay -----

    private GameplayConfig LoadGameplay(
        string path, DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings,
        DefRegistry<TechDef> techs)
    {
        var file = ReadFile<GameplayFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.StartingPopulation is < 0 or > 1_000_000)
        {
            throw new ContentLoadException(path, $"'startingPopulation' musí být 0–1000000, je {file.StartingPopulation}.");
        }

        if (file.BaseHousingCapacity is < 0 or > 1_000_000)
        {
            throw new ContentLoadException(path, $"'baseHousingCapacity' musí být 0–1000000, je {file.BaseHousingCapacity}.");
        }

        if (file.PopulationGrowthPerSecond is <= 0 or > 1_000)
        {
            throw new ContentLoadException(path, $"'populationGrowthPerSecond' musí být kladný, je {file.PopulationGrowthPerSecond}.");
        }

        if (file.FoodPerPersonPerSecond is < 0 or > 1_000)
        {
            throw new ContentLoadException(path, $"'foodPerPersonPerSecond' nesmí být záporný, je {file.FoodPerPersonPerSecond}.");
        }

        // Podíl volného bydlení za sekundu; nad jedna by se za sekundu nastěhovalo
        // víc lidí, než je volných míst.
        if (file.PopulationFillRate is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'populationFillRate' musí být 0–1, je {file.PopulationFillRate}.");
        }

        if (string.IsNullOrWhiteSpace(file.FoodResource))
        {
            throw new ContentLoadException(path, "Chybí 'foodResource' — která surovina je jídlo.");
        }

        // Startovní budovy: překlep v ID by znamenal prázdnou mapu bez vysvětlení,
        // proto se odkaz ověří hned při načtení (CLAUDE.md: fail-fast).
        var startingBuildings = new List<int>();
        foreach (string id in file.StartingBuildings ?? Array.Empty<string>())
        {
            if (!buildings.TryIndexOf(id.Trim(), out int buildingIndex))
            {
                throw new ContentLoadException(
                    path, $"'startingBuildings' odkazuje na neexistující budovu '{id}'.");
            }

            startingBuildings.Add(buildingIndex);
        }

        if (!resources.TryIndexOf(file.FoodResource.Trim(), out int foodIndex))
        {
            throw new ContentLoadException(path, $"'foodResource' odkazuje na neexistující surovinu '{file.FoodResource}'.");
        }

        if (file.AutoBuild is null)
        {
            throw new ContentLoadException(path, "Chybí blok 'autoBuild' (interval, radius, headroom automatického růstu).");
        }

        if (file.AutoBuild.IntervalTicks is < 1 or > 100_000)
        {
            throw new ContentLoadException(path, $"'autoBuild.intervalTicks' musí být 1–100000, je {file.AutoBuild.IntervalTicks}.");
        }

        if (file.AutoBuild.SearchRadius is < 1 or > 64)
        {
            throw new ContentLoadException(path, $"'autoBuild.searchRadius' musí být 1–64, je {file.AutoBuild.SearchRadius}.");
        }

        if (file.AutoBuild.PopulationHeadroom is < 0 or > 10_000)
        {
            throw new ContentLoadException(path, $"'autoBuild.populationHeadroom' musí být 0–10000, je {file.AutoBuild.PopulationHeadroom}.");
        }

        if (file.Roads is null)
        {
            throw new ContentLoadException(path, "Chybí blok 'roads' (barva a dosah auto-silnic).");
        }

        var roadColor = ParseColor(path, file.Roads.MapColor, "Blok 'roads'");
        if (file.Roads.MaxSearchDistance is < 1 or > 1000)
        {
            throw new ContentLoadException(path, $"'roads.maxSearchDistance' musí být 1–1000, je {file.Roads.MaxSearchDistance}.");
        }

        if (file.Roads.MaxBridgeSpan is < 0 or > 64)
        {
            throw new ContentLoadException(path, $"'roads.maxBridgeSpan' musí být 0–64, je {file.Roads.MaxBridgeSpan}.");
        }

        // Nezadaná hodnota = silnice bez mechanického dopadu (zpětně kompatibilní).
        double disconnectedMult = file.Roads.DisconnectedProductionMult <= 0
            ? 1.0
            : file.Roads.DisconnectedProductionMult;
        if (disconnectedMult > 1.0)
        {
            throw new ContentLoadException(path,
                $"'roads.disconnectedProductionMult' musí být 0–1 (napojení nesmí výrobu snižovat), je {disconnectedMult}.");
        }

        var roadSurfaces = ReadRoadSurfaces(path, file.Roads.Surfaces);

        if (file.Settlements is null)
        {
            throw new ContentLoadException(path, "Chybí blok 'settlements' (detekce osad).");
        }

        if (file.Settlements.MinBuildings is < 2 or > 1000)
        {
            throw new ContentLoadException(path, $"'settlements.minBuildings' musí být 2–1000, je {file.Settlements.MinBuildings}.");
        }

        if (file.Settlements.ClusterDistance is < 1 or > 64)
        {
            throw new ContentLoadException(path, $"'settlements.clusterDistance' musí být 1–64, je {file.Settlements.ClusterDistance}.");
        }

        if (file.Settlements.UpdateIntervalTicks is < 1 or > 100_000)
        {
            throw new ContentLoadException(path, $"'settlements.updateIntervalTicks' musí být 1–100000, je {file.Settlements.UpdateIntervalTicks}.");
        }

        if (file.DayNight is null)
        {
            throw new ContentLoadException(path, "Chybí blok 'dayNight' (denní/noční cyklus).");
        }

        if (file.DayNight.DayLengthSeconds is < 10 or > 86_400)
        {
            throw new ContentLoadException(path, $"'dayNight.dayLengthSeconds' musí být 10–86400, je {file.DayNight.DayLengthSeconds}.");
        }

        if (file.DayNight.StartTimeOfDay is < 0 or >= 1)
        {
            throw new ContentLoadException(path, $"'dayNight.startTimeOfDay' musí být v [0, 1), je {file.DayNight.StartTimeOfDay}.");
        }

        var nightColor = ParseColor(path, file.DayNight.NightColor, "Blok 'dayNight' (nightColor)");
        var duskColor = ParseColor(path, file.DayNight.DuskColor, "Blok 'dayNight' (duskColor)");
        if (file.DayNight.NightAlpha is < 0 or > 1 || file.DayNight.DuskAlpha is < 0 or > 1)
        {
            throw new ContentLoadException(path, "'dayNight.nightAlpha' i 'duskAlpha' musí být 0–1.");
        }

        // Slavnost a kritický sběr jsou volitelné bloky s rozumnými výchozími hodnotami.
        var boost = file.Boost is null
            ? new BoostConfig(30, 120, 2.0)
            : new BoostConfig(file.Boost.DurationSeconds, file.Boost.CooldownSeconds, file.Boost.Multiplier);
        if (boost.DurationSeconds is < 1 or > 3600 || boost.CooldownSeconds < boost.DurationSeconds || boost.Multiplier is <= 1 or > 100)
        {
            throw new ContentLoadException(path, "'boost' musí mít 1≤duration≤cooldown a multiplier v (1, 100].");
        }

        var harvest = file.Harvest is null
            ? new HarvestConfig(0.12, 5.0)
            : new HarvestConfig(file.Harvest.CritChance, file.Harvest.CritMultiplier,
                file.Harvest.JackpotMultiplier <= 0 ? 25.0 : file.Harvest.JackpotMultiplier);
        if (harvest.CritChance is < 0 or > 1 || harvest.CritMultiplier is < 1 or > 1000)
        {
            throw new ContentLoadException(path, "'harvest.critChance' musí být 0–1 a 'critMultiplier' 1–1000.");
        }

        if (harvest.JackpotMultiplier is < 1 or > 10000)
        {
            throw new ContentLoadException(path, $"'harvest.jackpotMultiplier' musí být 1–10000, je {harvest.JackpotMultiplier}.");
        }

        var dailyReward = new DailyRewardConfig(
            ParseResourceAmounts(path, "gameplay", "dailyReward.reward", file.DailyReward?.Reward, resources),
            file.DailyReward is { StreakCap: > 0 } ? file.DailyReward.StreakCap : 7);

        var planting = ParsePlanting(path, file.Planting, resources, techs);

        var demo = file.Demo is null
            ? DemoConfig.Default
            : new DemoConfig(
                file.Demo.PopulationCap,
                file.Demo.AscensionRequirement,
                file.Demo.TechCount,
                file.Demo.Techs ?? Array.Empty<string>());

        if (file.Demo is not null)
        {
            // Fail-fast: překlep v mezích ukázky se jinak projeví až tím, že
            // demo pustí dál, než mělo — a to nikdo nepozná při startu.
            if (demo.PopulationCap < 1)
            {
                throw new ContentLoadException(
                    path, $"demo.populationCap musí být aspoň 1, je {demo.PopulationCap}.");
            }

            if (demo.TechCount < 1)
            {
                throw new ContentLoadException(
                    path, $"demo.techCount musí být aspoň 1, je {demo.TechCount}.");
            }

            // Jmenovitý seznam se ověřuje proti stromu hned při startu. Překlep
            // v ID by jinak ukázku tiše ochudil o jednu technologii a nikdo by
            // se to nedozvěděl — demo by prostě bylo o kus kratší.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in demo.TechIds)
            {
                if (techs.IndexOf(id) < 0)
                {
                    throw new ContentLoadException(
                        path, $"demo.techs odkazuje na neznámou technologii '{id}'.");
                }

                if (!seen.Add(id))
                {
                    throw new ContentLoadException(
                        path, $"demo.techs uvádí '{id}' dvakrát.");
                }
            }
        }

        // Zlaté úlovky: bez bloku zůstane jeden bezejmenný třpyt jako dřív,
        // takže starý gameplay.json (i z modu) načte beze změny.
        var golden = ReadGolden(file.Golden, path);
        var subsea = ReadSubsea(file.Subsea, path);
        var power = ReadPower(file.Power, path);

        return new GameplayConfig(
            file.StartingPopulation,
            startingBuildings,
            file.BaseHousingCapacity,
            file.PopulationGrowthPerSecond,
            file.FoodPerPersonPerSecond,
            foodIndex,
            new AutoBuildConfig(file.AutoBuild.IntervalTicks, file.AutoBuild.SearchRadius, file.AutoBuild.PopulationHeadroom),
            new RoadConfig(roadColor, file.Roads.MaxSearchDistance, file.Roads.MaxBridgeSpan, disconnectedMult, roadSurfaces),
            new SettlementConfig(file.Settlements.MinBuildings, file.Settlements.ClusterDistance, file.Settlements.UpdateIntervalTicks),
            new DayNightConfig(
                file.DayNight.DayLengthSeconds,
                file.DayNight.StartTimeOfDay,
                nightColor,
                duskColor,
                file.DayNight.NightAlpha,
                file.DayNight.DuskAlpha),
            boost,
            harvest,
            dailyReward,
            planting,
            ParseHappiness(path, file.Happiness),
            ParseStaffing(path, file.Staffing),
            ParseHaul(path, file.Haul),
            ParseTools(path, file.Tools, resources),
            ParseCombo(path, file.Combo),
            ParsePollution(path, file.Pollution),
            ParseBulkBuild(path, file.BulkBuild),
            ParseLaser(path, file.Laser),
            ParseHistory(path, file.History),
            ParseResearch(path, file.Research),
            demo,
            golden,
            subsea,
            power,
            file.PopulationFillRate ?? 0.0,
            ParseOnboarding(path, file.Onboarding, file.DayNight.StartTimeOfDay, resources, buildings),
            ParseGovernor(path, file.Governor, resources),
            ParseChallengeRules(path, file.ChallengeRules));
    }

    /// <summary>
    /// Čísla pravidel výzev. Chybějící pole = výchozí hodnota; nesmyslná hodnota
    /// (moře nad horami, zlevnění „noci" nad den) spadne hned při startu.
    /// </summary>
    private static ChallengeRulesConfig? ParseChallengeRules(string path, ChallengeRulesDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        var d = ChallengeRulesConfig.Default;
        var config = new ChallengeRulesConfig(
            dto.FloodSeaLevelRise ?? d.FloodSeaLevelRise,
            dto.OasisChunkTiles ?? d.OasisChunkTiles,
            dto.OasisShare ?? d.OasisShare,
            dto.DefenceFirstWaveTick ?? d.DefenceFirstWaveTick,
            dto.DefenceWaveIntervalMult ?? d.DefenceWaveIntervalMult,
            dto.HighUpkeepMult ?? d.HighUpkeepMult,
            dto.NightFoodMult ?? d.NightFoodMult,
            dto.NightTimeOfDay ?? d.NightTimeOfDay);

        void Check(bool ok, string message)
        {
            if (!ok)
            {
                throw new ContentLoadException(path, $"challengeRules: {message}");
            }
        }

        Check(config.FloodSeaLevelRise is >= 0 and < 0.5, $"'floodSeaLevelRise' musí být 0–0,5, je {config.FloodSeaLevelRise}.");
        Check(config.OasisChunkTiles is >= 2 and <= 64, $"'oasisChunkTiles' musí být 2–64, je {config.OasisChunkTiles}.");
        Check(config.OasisShare is > 0 and <= 1, $"'oasisShare' musí být v (0, 1], je {config.OasisShare}.");
        Check(config.DefenceFirstWaveTick >= 0, $"'defenceFirstWaveTick' nesmí být záporné, je {config.DefenceFirstWaveTick}.");
        Check(config.DefenceWaveIntervalMult is > 0 and <= 1, $"'defenceWaveIntervalMult' musí být v (0, 1], je {config.DefenceWaveIntervalMult}.");
        Check(config.HighUpkeepMult >= 1, $"'highUpkeepMult' musí být aspoň 1, je {config.HighUpkeepMult}.");
        Check(config.NightFoodMult is > 0 and <= 1, $"'nightFoodMult' musí být v (0, 1], je {config.NightFoodMult}.");
        Check(config.NightTimeOfDay is >= 0 and < 1, $"'nightTimeOfDay' musí být 0–1, je {config.NightTimeOfDay}.");
        return config;
    }

    /// <summary>
    /// Guvernér jako plánovač cílů. Chybí-li blok, zůstane dosavadní guvernér
    /// (jen <c>autoBuild</c>, pět základních potřeb) — starší data i mody se
    /// chovají jako dřív. Chybí-li jen část bloku, je vypnutý jen ten cíl.
    /// </summary>
    private static GovernorConfig? ParseGovernor(string path, GovernorDto? dto, DefRegistry<Resource> resources)
    {
        if (dto is null)
        {
            return null;
        }

        var storage = StorageGoalConfig.Off;
        if (dto.Storage is { } s)
        {
            // Pod polovinu by „plný sklad" hlásil každý rozjetý sklad; nad jedničku by nenastal nikdy.
            if (s.FullShare is < 0.5 or > 1.0)
            {
                throw new ContentLoadException(path, $"'governor.storage.fullShare' musí být 0,5–1, je {s.FullShare}.");
            }

            storage = new StorageGoalConfig(s.FullShare);
        }

        var landscape = LandscapeGoalConfig.Off;
        if (dto.Landscape is { } l)
        {
            if (l.MinNodes is < 1 or > 200)
            {
                throw new ContentLoadException(path, $"'governor.landscape.minNodes' musí být 1–200, je {l.MinNodes}.");
            }

            landscape = new LandscapeGoalConfig(l.MinNodes);
        }

        var power = PowerGoalConfig.Off;
        if (dto.Power is { } p)
        {
            if (p.MinCoverage is < 0.1 or > 1.0)
            {
                throw new ContentLoadException(path, $"'governor.power.minCoverage' musí být 0,1–1, je {p.MinCoverage}.");
            }

            power = new PowerGoalConfig(p.MinCoverage);
        }

        return new GovernorConfig(
            dto.BuildsByRole ?? false,
            storage,
            ParseSupplyGoal(path, "knowledge", dto.Knowledge, resources),
            ParseSupplyGoal(path, "faith", dto.Faith, resources),
            landscape,
            power);
    }

    private static SupplyGoalConfig ParseSupplyGoal(
        string path, string name, GovernorSupplyDto? dto, DefRegistry<Resource> resources)
    {
        if (dto is null)
        {
            return SupplyGoalConfig.Off;
        }

        if (!resources.TryIndexOf(dto.Resource?.Trim() ?? string.Empty, out int index))
        {
            throw new ContentLoadException(path, $"'governor.{name}.resource' odkazuje na neznámou surovinu '{dto.Resource}'.");
        }

        if (dto.MinPopulation is < 0 or > 1e9)
        {
            throw new ContentLoadException(path, $"'governor.{name}.minPopulation' musí být 0–1e9, je {dto.MinPopulation}.");
        }

        // Pod půl minuty by guvernér stavěl knihovnu za knihovnou; přes deset
        // hodin by cíl nenastal nikdy.
        if (dto.TargetMinutes is < 0.5 or > 600)
        {
            throw new ContentLoadException(path, $"'governor.{name}.targetMinutes' musí být 0,5–600, je {dto.TargetMinutes}.");
        }

        return new SupplyGoalConfig(index, dto.MinPopulation, dto.TargetMinutes * 60);
    }

    /// <summary>
    /// Úvod do hry. Chybí-li blok, je vypnutý — starší data i mody dostanou
    /// náhodný svět a normální první den jako dřív.
    /// </summary>
    private static OnboardingConfig? ParseOnboarding(
        string path, OnboardingDto? dto, double startTimeOfDay,
        DefRegistry<Resource> resources, DefRegistry<BuildingDef> buildings)
    {
        if (dto is null)
        {
            return null;
        }

        var seeds = dto.QuickStartSeeds ?? new List<long>();

        int radius = 0, search = 0;
        var nodes = new List<ResourceAmount>();
        var startBuildings = new List<int>();
        if (dto.StartSite is { } site)
        {
            // Meze proti překlepu: „první obrazovka" přes čtyřicet dlaždic už
            // první obrazovka není a hledání přes pět set je sekunda čekání.
            if (site.Radius is < 2 or > 40)
            {
                throw new ContentLoadException(path, $"'onboarding.startSite.radius' musí být 2–40, je {site.Radius}.");
            }

            if (site.SearchRadius is < 0 or > 500)
            {
                throw new ContentLoadException(path, $"'onboarding.startSite.searchRadius' musí být 0–500, je {site.SearchRadius}.");
            }

            radius = site.Radius;
            search = site.SearchRadius;
            foreach (var (id, count) in site.Nodes ?? new Dictionary<string, int>())
            {
                if (!resources.TryIndexOf(id, out int index))
                {
                    throw new ContentLoadException(path, $"'onboarding.startSite.nodes' odkazuje na neznámou surovinu '{id}'.");
                }

                if (count < 1)
                {
                    throw new ContentLoadException(path, $"'onboarding.startSite.nodes.{id}' musí být aspoň 1, je {count}.");
                }

                nodes.Add(new ResourceAmount(index, count));
            }

            foreach (string id in site.Buildings ?? new List<string>())
            {
                if (!buildings.TryIndexOf(id, out int index))
                {
                    throw new ContentLoadException(path, $"'onboarding.startSite.buildings' odkazuje na neznámou budovu '{id}'.");
                }

                startBuildings.Add(index);
            }
        }

        double seconds = 0, until = 0;
        if (dto.FirstDay is { } firstDay)
        {
            if (firstDay.Seconds is < 0 or > 3600)
            {
                throw new ContentLoadException(path, $"'onboarding.firstDay.seconds' musí být 0–3600, je {firstDay.Seconds}.");
            }

            // Pomalý úsek jde od rána startu k soumraku téhož dne — konec musí
            // ležet za startem, jinak by se čas musel vracet.
            if (firstDay.Until <= startTimeOfDay || firstDay.Until >= 1)
            {
                throw new ContentLoadException(path,
                    $"'onboarding.firstDay.until' musí být mezi startem dne ({startTimeOfDay}) a 1, je {firstDay.Until}.");
            }

            seconds = firstDay.Seconds;
            until = firstDay.Until;
        }

        return new OnboardingConfig(seeds, radius, search, nodes, startBuildings, seconds, until);
    }

    /// <summary>
    /// Rozvod proudu. Chybí-li blok, platí jedno globální číslo jako dřív —
    /// starší data i mody tím dostanou přesně tu hru, jakou měly.
    /// </summary>
    private static PowerConfig ReadPower(PowerDto? dto, string path)
    {
        if (dto is null)
        {
            return PowerConfig.Global;
        }

        // Strop proti překlepu: dosah ve stovkách buněk je záplava přes půl
        // světa při každé postavené elektrárně.
        if (dto.Range is < 0 or > 64)
        {
            throw new ContentLoadException(path, $"'power.range' musí být 0–64, je {dto.Range}.");
        }

        return new PowerConfig(dto.Range);
    }

    /// <summary>
    /// Podmořská vrstva. Chybí-li blok, je vypnutá — starší data i mody tím
    /// dostanou přesně tu hru, jakou měly.
    /// </summary>
    private static SubseaConfig ReadSubsea(SubseaDto? dto, string path)
    {
        if (dto is null)
        {
            return SubseaConfig.Disabled;
        }

        // Strop je tu proti překlepu: dosah v tisících dlaždic by při každém
        // postaveném přístavu rozlil zaplavování přes půl oceánu a hra by se
        // sekla na místě, kde by to nikdo nehledal.
        if (dto.Range is < 0 or > 64)
        {
            throw new ContentLoadException(path,
                $"'subsea.range' musí být 0–64, je {dto.Range}.");
        }

        return new SubseaConfig(dto.Range);
    }

    /// <summary>
    /// Nastavení časosběru. Chybí-li blok, nic se nezaznamenává a save zůstává
    /// stejně velký jako dřív.
    /// </summary>
    /// <summary>
    /// Škálování cen výzkumu. Chybí-li blok, platí ceny přesně tak, jak jsou
    /// v tech.json — starší data a mody tím nic neztratí.
    /// </summary>
    /// <summary>
    /// Načte zlaté úlovky a ověří je při načtení (fail-fast).
    ///
    /// <para>Chybný záznam by se jinak projevil až tím, že po dvou minutách
    /// hraní vyskočí neviditelný tvor bez odměny — a to nikdo nespojí s daty.</para>
    /// </summary>
    private static GoldenConfig ReadGolden(GoldenDto? dto, string path)
    {
        if (dto?.Kinds is null || dto.Kinds.Count == 0)
        {
            return GoldenConfig.Default;
        }

        if (dto.MinGapSeconds <= 0 || dto.MaxGapSeconds < dto.MinGapSeconds)
        {
            throw new ContentLoadException(
                path,
                $"golden má nesmyslné rozestupy ({dto.MinGapSeconds} až {dto.MaxGapSeconds} s).");
        }

        var kinds = new GoldenKindDef[dto.Kinds.Count];
        for (int i = 0; i < dto.Kinds.Count; i++)
        {
            var kind = dto.Kinds[i];
            if (string.IsNullOrWhiteSpace(kind.Id) || string.IsNullOrWhiteSpace(kind.Sprite))
            {
                throw new ContentLoadException(path, $"zlatý úlovek #{i} nemá id nebo sprite.");
            }

            if (kind.LifeSeconds <= 0)
            {
                throw new ContentLoadException(
                    path,
                    $"zlatý úlovek '{kind.Id}' by zmizel dřív, než se objeví "
                    + $"(lifeSeconds = {kind.LifeSeconds}).");
            }

            kinds[i] = new GoldenKindDef(
                kind.Id.Trim(),
                kind.Sprite.Trim(),
                kind.LifeSeconds,
                Math.Max(0, kind.DriftTilesPerSecond),
                Math.Max(0, kind.RewardFraction),
                Math.Max(0, kind.MinReward),
                kind.GrantsFestival);
        }

        return new GoldenConfig(dto.MinGapSeconds, dto.MaxGapSeconds, kinds);
    }

    private static ResearchConfig? ParseResearch(string path, ResearchDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.CostMultiplier is < 0.1 or > 100)
        {
            throw new ContentLoadException(path,
                $"'research.costMultiplier' musí být 0.1–100, je {dto.CostMultiplier}.");
        }

        // Strop je tu proti překlepu: 0.5 místo 0.05 by po padesáti výzkumech
        // udělalo z dalšího uzlu nedosažitelnou zeď.
        if (dto.CostGrowthPerTech is < 0 or > 1)
        {
            throw new ContentLoadException(path,
                $"'research.costGrowthPerTech' musí být 0–1, je {dto.CostGrowthPerTech}.");
        }

        // Pod 1 by další úroveň byla levnější než ta předchozí; nad 10 by druhá
        // úroveň stála desetinásobek a nikdo by ji nikdy nekoupil.
        if (dto.LevelCostMultiplier is < 1 or > 10)
        {
            throw new ContentLoadException(path,
                $"'research.levelCostMultiplier' musí být 1–10, je {dto.LevelCostMultiplier}.");
        }

        return new ResearchConfig(dto.CostMultiplier, dto.CostGrowthPerTech, dto.LevelCostMultiplier);
    }

    /// <summary>
    /// Co všechno jde zasadit. Starší data mají jen jeden druh psaný přímo
    /// v bloku (<c>cost/resource/amount</c>) — ten se bere jako první druh, aby
    /// se hra i mody s takovými daty chovaly jako dřív.
    /// </summary>
    private static PlantingConfig ParsePlanting(
        string path, PlantingDto? dto, DefRegistry<Resource> resources, DefRegistry<TechDef> techs)
    {
        var species = new List<PlantSpecies>();

        foreach (var speciesDto in dto?.Species ?? new List<PlantSpeciesDto>())
        {
            string id = RequireId(path, speciesDto.Id, "Druh k zasazení");
            if (!resources.TryIndexOf((speciesDto.Resource ?? string.Empty).Trim(), out int resourceIndex))
            {
                throw new ContentLoadException(path,
                    $"'planting.species[{id}].resource' odkazuje na neexistující surovinu '{speciesDto.Resource}'.");
            }

            int techIndex = -1;
            if (speciesDto.RequiresTech is { Length: > 0 } techId
                && !techs.TryIndexOf(techId.Trim(), out techIndex))
            {
                throw new ContentLoadException(path,
                    $"'planting.species[{id}].requiresTech' odkazuje na neexistující technologii '{techId}'.");
            }

            species.Add(new PlantSpecies(
                id,
                ParseResourceAmounts(path, "gameplay", $"planting.species[{id}].cost", speciesDto.Cost, resources),
                resourceIndex,
                Math.Max(1, speciesDto.Amount),
                techIndex));
        }

        if (species.Count > 0)
        {
            return new PlantingConfig(species);
        }

        // Starý tvar bloku.
        int legacyResource = 0;
        if (dto?.Resource is { } legacyId && !resources.TryIndexOf(legacyId.Trim(), out legacyResource))
        {
            throw new ContentLoadException(path, $"'planting.resource' odkazuje na neexistující surovinu '{legacyId}'.");
        }

        return new PlantingConfig(new[]
        {
            new PlantSpecies(
                "grove",
                ParseResourceAmounts(path, "gameplay", "planting.cost", dto?.Cost, resources),
                legacyResource,
                dto is { Amount: > 0 } ? dto.Amount : 2),
        });
    }

    private static HistoryConfig? ParseHistory(string path, HistoryDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        // Příliš hustý záznam by nafoukl save, příliš řídký by přehrávku udělal
        // trhanou — obojí je tichá chyba obsahu.
        if (dto.IntervalSeconds is < 1 or > 3600)
        {
            throw new ContentLoadException(path,
                $"'history.intervalSeconds' musí být 1–3600, je {dto.IntervalSeconds}.");
        }

        if (dto.MaxFrames is < 2 or > 2000)
        {
            throw new ContentLoadException(path, $"'history.maxFrames' musí být 2–2000, je {dto.MaxFrames}.");
        }

        return new HistoryConfig(dto.IntervalSeconds, dto.MaxFrames);
    }

    /// <summary>
    /// Nastavení těžebního laseru. Chybí-li blok, je vrstva vypnutá a ruční sběr
    /// zůstává klikáním jako dřív.
    /// </summary>
    private static LaserConfig? ParseLaser(string path, LaserDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        // Příliš rychlý paprsek by z krajiny udělal jednorázovou zásobárnu —
        // strop je tu proti tiché chybě obsahu, ne proti hráči.
        if (dto.HarvestsPerSecond is <= 0 or > 60)
        {
            throw new ContentLoadException(path,
                $"'laser.harvestsPerSecond' musí být v (0, 60], je {dto.HarvestsPerSecond}.");
        }

        if (dto.RadiusTiles is < 0 or > 8)
        {
            throw new ContentLoadException(path, $"'laser.radiusTiles' musí být 0–8, je {dto.RadiusTiles}.");
        }

        if (string.IsNullOrWhiteSpace(dto.Feature))
        {
            throw new ContentLoadException(path,
                "'laser.feature' musí odkazovat na funkci z features.json — bez brány by laser platil od první minuty.");
        }

        return new LaserConfig(dto.HarvestsPerSecond, dto.RadiusTiles, dto.Feature.Trim());
    }

    /// <summary>
    /// Nastavení hromadné stavby. Chybí-li blok, platí výchozí násobiče — starší
    /// data se načtou a hráč o funkci nepřijde.
    /// </summary>
    private static BulkBuildConfig? ParseBulkBuild(string path, BulkBuildDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.MaxPerAction is < 1 or > 10_000)
        {
            throw new ContentLoadException(path,
                $"'bulkBuild.maxPerAction' musí být 1–10000, je {dto.MaxPerAction}.");
        }

        var batches = dto.Batches;
        if (batches is null || batches.Count == 0)
        {
            throw new ContentLoadException(path, "'bulkBuild.batches' nesmí být prázdné.");
        }

        for (int i = 0; i < batches.Count; i++)
        {
            if (batches[i] < 1)
            {
                throw new ContentLoadException(path,
                    $"'bulkBuild.batches' smí obsahovat jen kladná čísla, je tam {batches[i]}.");
            }

            // Rostoucí řada: lišta násobičů se čte zleva doprava a přeházená čísla
            // by z ní udělaly hádanku.
            if (i > 0 && batches[i] <= batches[i - 1])
            {
                throw new ContentLoadException(path,
                    $"'bulkBuild.batches' musí růst, {batches[i]} následuje po {batches[i - 1]}.");
            }
        }

        return new BulkBuildConfig(batches.ToArray(), dto.MaxPerAction);
    }

    /// <summary>
    /// Nastavení znečištění. Chybí-li blok, je vrstva vypnutá a krajina se chová
    /// jako dřív — nic se nekazí a čističky nemají co dělat.
    /// </summary>
    private static PollutionConfig? ParsePollution(string path, PollutionDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.IntervalTicks is < 1 or > 100_000)
        {
            throw new ContentLoadException(path,
                $"'pollution.intervalTicks' musí být 1–100000, je {dto.IntervalTicks}.");
        }

        // Rozliv nad 1 by z buňky odsál víc, než v ní je — hodnoty by se rozešly
        // do záporu a mechanika by tiše přestala dávat smysl.
        if (dto.SpreadRate is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'pollution.spreadRate' musí být 0–1, je {dto.SpreadRate}.");
        }

        if (dto.DecayRate is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'pollution.decayRate' musí být 0–1, je {dto.DecayRate}.");
        }

        if (dto.FullEffectAt <= 0)
        {
            throw new ContentLoadException(path,
                $"'pollution.fullEffectAt' musí být větší než 0, je {dto.FullEffectAt}.");
        }

        if (dto.HappinessPenalty is < 0 or > 1)
        {
            throw new ContentLoadException(path,
                $"'pollution.happinessPenalty' musí být 0–1, je {dto.HappinessPenalty}.");
        }

        // Plný trest 1.0 by zamořenou budovu úplně zastavil. Znečištění má brzdit,
        // ne zabíjet — jinak by hráč přišel o výrobu dřív, než stihne postavit čističku.
        if (dto.ProductionPenalty is < 0 or >= 1)
        {
            throw new ContentLoadException(path,
                $"'pollution.productionPenalty' musí být 0 až <1, je {dto.ProductionPenalty}.");
        }

        return new PollutionConfig(
            dto.IntervalTicks,
            dto.SpreadRate,
            dto.DecayRate,
            dto.FullEffectAt,
            dto.HappinessPenalty,
            dto.ProductionPenalty);
    }

    /// <summary>
    /// Nastavení klikacího komba. Chybí-li blok, je vrstva vypnutá a klikání se
    /// chová jako dřív.
    /// </summary>
    private static ComboConfig? ParseCombo(string path, ComboDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.WindowSeconds is <= 0 or > 60)
        {
            throw new ContentLoadException(path, $"'combo.windowSeconds' musí být větší než 0 a nejvýš 60, je {dto.WindowSeconds}.");
        }

        if (dto.BonusPerStep is <= 0 or > 1)
        {
            throw new ContentLoadException(path, $"'combo.bonusPerStep' musí být větší než 0 a nejvýš 1, je {dto.BonusPerStep}.");
        }

        if (dto.MaxSteps is < 1 or > 100)
        {
            throw new ContentLoadException(path, $"'combo.maxSteps' musí být 1–100, je {dto.MaxSteps}.");
        }

        return new ComboConfig(dto.WindowSeconds, dto.BonusPerStep, dto.MaxSteps);
    }

    /// <summary>
    /// Nastavení nástrojů. Chybí-li blok, je vrstva vypnutá a nástroje zůstávají
    /// jednorázovou měnou jako dřív — starší data se načtou beze změny chování.
    /// </summary>
    private static ToolsConfig? ParseTools(string path, ToolsDto? dto, DefRegistry<Resource> resources)
    {
        if (dto is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(dto.Resource) || !resources.TryIndexOf(dto.Resource.Trim(), out int index))
        {
            throw new ContentLoadException(path, $"'tools.resource' odkazuje na neexistující surovinu '{dto.Resource}'.");
        }

        if (dto.PerPerson <= 0)
        {
            throw new ContentLoadException(path, $"'tools.perPerson' musí být kladné, je {dto.PerPerson}.");
        }

        if (dto.WearPerWorkerPerSecond < 0)
        {
            throw new ContentLoadException(path, "'tools.wearPerWorkerPerSecond' nesmí být záporné.");
        }

        // Bonus bez opotřebení by znamenal, že se nástroje jednou vyrobí a navždy
        // platí — přesně ta slepá větev, kvůli které tahle vrstva vznikla.
        if (dto.WearPerWorkerPerSecond <= 0 && (dto.ProductionBonus > 0 || dto.HarvestBonus > 0))
        {
            throw new ContentLoadException(path,
                "'tools' dávají bonus, ale nemají opotřebení — nástroje by se vyrobily jednou a platily navždy.");
        }

        if (dto.ProductionBonus is < 0 or > 10 || dto.HarvestBonus is < 0 or > 10)
        {
            throw new ContentLoadException(path, "'tools.productionBonus' i 'tools.harvestBonus' musí být 0–10.");
        }

        return new ToolsConfig(index, dto.PerPerson, dto.WearPerWorkerPerSecond, dto.ProductionBonus, dto.HarvestBonus);
    }

    /// <summary>
    /// Nastavení svozu do skladu. Chybí-li blok, je vrstva vypnutá a hra se chová
    /// jako dřív (zboží se „teleportuje") — starší data se načtou beze změny.
    /// </summary>
    private static HaulConfig? ParseHaul(string path, HaulDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.FreeDistance < 0)
        {
            throw new ContentLoadException(path, $"'haul.freeDistance' nesmí být záporná, je {dto.FreeDistance}.");
        }

        if (dto.Range <= 0)
        {
            throw new ContentLoadException(path, $"'haul.range' musí být kladný, je {dto.Range}.");
        }

        if (dto.MinMultiplier is <= 0 or > 1)
        {
            throw new ContentLoadException(path,
                $"'haul.minMultiplier' musí být větší než 0 a nejvýš 1, je {dto.MinMultiplier}.");
        }

        return new HaulConfig(dto.FreeDistance, dto.Range, dto.MinMultiplier);
    }

    /// <summary>
    /// Nastavení přidělování dělníků. Chybí-li blok, platí výchozí práh —
    /// starší data se načtou beze změny chování.
    /// </summary>
    private static StaffingConfig? ParseStaffing(string path, StaffingDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        if (dto.ScarcityThreshold is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'staffing.scarcityThreshold' musí být 0–1, je {dto.ScarcityThreshold}.");
        }

        return new StaffingConfig(dto.ScarcityThreshold);
    }

    /// <summary>
    /// Nastavení spokojenosti. Chybí-li blok v datech, je vrstva vypnutá — starší
    /// obsah (a testy) se tak chová jako dřív.
    /// </summary>
    private static HappinessConfig? ParseHappiness(string path, HappinessDto? dto)
    {
        if (dto is null || dto.IntervalTicks <= 0)
        {
            return null;
        }

        if (dto.BaseHappiness is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'happiness.baseHappiness' musí být 0–1, je {dto.BaseHappiness}.");
        }

        if (dto.ServiceWeight is < 0 or > 1 || dto.OvercrowdingPenalty is < 0 or > 1)
        {
            throw new ContentLoadException(path, "'happiness.serviceWeight' i 'overcrowdingPenalty' musí být 0–1.");
        }

        if (dto.PeoplePerServicePoint <= 0)
        {
            throw new ContentLoadException(path,
                $"'happiness.peoplePerServicePoint' musí být kladné, je {dto.PeoplePerServicePoint}.");
        }

        if (dto.GrowthFloor is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"'happiness.growthFloor' musí být 0–1, je {dto.GrowthFloor}.");
        }

        if (dto.FreePopulation < 0)
        {
            throw new ContentLoadException(path, $"'happiness.freePopulation' nesmí být záporné, je {dto.FreePopulation}.");
        }

        double threshold = dto.CrowdingThreshold ?? 0.0;
        if (threshold is < 0 or >= 1)
        {
            throw new ContentLoadException(path, $"'happiness.crowdingThreshold' musí být 0 až pod 1, je {threshold}.");
        }

        int reach = dto.ServiceReachTiles ?? 0;
        if (reach < 0)
        {
            throw new ContentLoadException(path, $"'happiness.serviceReachTiles' nesmí být záporné, je {reach}.");
        }

        return new HappinessConfig(
            dto.IntervalTicks, dto.BaseHappiness, dto.ServiceWeight,
            dto.OvercrowdingPenalty, dto.PeoplePerServicePoint, dto.GrowthFloor, dto.FreePopulation,
            threshold, reach);
    }

    // ----- devlog (volitelný obsah menu) -----

    private IReadOnlyList<DevlogEntry> LoadDevlog(string path)
    {
        if (!HasFile(path))
        {
            return Array.Empty<DevlogEntry>(); // deník je volitelný — jeho absence hru neblokuje
        }

        var file = ReadFile<DevlogFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var entries = new List<DevlogEntry>();
        foreach (var dto in file.Entries ?? new List<DevlogEntryDto>())
        {
            // Text deníku žije v jazycích (aby byl i anglicky) — data drží jen ID,
            // datum a počet řádků.
            string id = RequireId(path, dto.Id, "Záznam deníku");
            if (dto.LineCount is < 1 or > 50)
            {
                throw new ContentLoadException(path, $"Záznam deníku '{id}': 'lineCount' musí být 1–50, je {dto.LineCount}.");
            }

            entries.Add(new DevlogEntry(id, dto.Date?.Trim() ?? string.Empty, dto.LineCount));
        }

        return entries;
    }

    // ----- dekorace a fauna (živá mapa) -----

    /// <summary>
    /// Povrchy silnic podle éry. Nepovinné — bez nich se silnice kreslí jednou
    /// barvou jako dřív.
    ///
    /// <para>Kontroluje se dvojí: že <c>kind</c> je jeden ze známých druhů
    /// (překlep by jinak tiše spadl na hlínu a hráč by se v moderní éře divil,
    /// proč má město polní cesty) a že éry jdou vzestupně a nezačínají až
    /// někde uprostřed. Bez pokrytí nulté éry by první věk neměl povrch
    /// žádný.</para>
    /// </summary>
    private IReadOnlyList<RoadSurface>? ReadRoadSurfaces(string path, List<RoadSurfaceDto>? dtos)
    {
        if (dtos is not { Count: > 0 })
        {
            return null;
        }

        var result = new List<RoadSurface>(dtos.Count);
        int previousEra = int.MinValue;
        foreach (var dto in dtos)
        {
            if (!Enum.TryParse<RoadSurfaceKind>(dto.Kind, ignoreCase: true, out var kind))
            {
                throw new ContentLoadException(path,
                    $"'roads.surfaces': neznámý druh povrchu '{dto.Kind}'. Známé: {string.Join(", ", Enum.GetNames(typeof(RoadSurfaceKind))).ToLowerInvariant()}.");
            }

            if (dto.FromEra < 0)
            {
                throw new ContentLoadException(path, $"'roads.surfaces': 'fromEra' nesmí být záporná, je {dto.FromEra}.");
            }

            if (dto.FromEra <= previousEra)
            {
                throw new ContentLoadException(path,
                    $"'roads.surfaces': éry musí jít vzestupně, {dto.FromEra} přišla po {previousEra}.");
            }

            previousEra = dto.FromEra;
            result.Add(new RoadSurface(dto.FromEra, kind, ParseColor(path, dto.Color, "Povrch silnice")));
        }

        if (result[0].FromEra != 0)
        {
            throw new ContentLoadException(path,
                $"'roads.surfaces': první povrch musí platit od éry 0, začíná až od {result[0].FromEra}.");
        }

        return result;
    }

    private IReadOnlyList<DecorationDef> LoadDecorations(string path, BiomeRegistry biomes)
    {
        var file = ReadFile<DecorationsFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var result = new List<DecorationDef>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Decorations ?? new List<DecorationDto>())
        {
            string id = RequireId(path, dto.Id, "Dekorace");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID dekorace '{id}'.");
            }

            if (dto.Density is <= 0 or > 0.6)
            {
                throw new ContentLoadException(path, $"Dekorace '{id}': 'density' musí být v (0, 0.6], je {dto.Density}.");
            }

            if (dto.MinSize is < 1 or > 8 || dto.MaxSize is < 1 or > 8 || dto.MinSize > dto.MaxSize)
            {
                throw new ContentLoadException(path, $"Dekorace '{id}': velikosti musí splňovat 1 ≤ minSize ≤ maxSize ≤ 8.");
            }

            if (dto.Colors is not { Length: > 0 })
            {
                throw new ContentLoadException(path, $"Dekorace '{id}' nemá žádnou barvu ('colors').");
            }

            var colors = new List<RgbColor>(dto.Colors.Length);
            foreach (var colorText in dto.Colors)
            {
                colors.Add(ParseColor(path, colorText, $"Dekorace '{id}'"));
            }

            // Nula znamená „nic nenapsáno" — JSON bez 'scale' má dostat výchozí
            // zvětšení, ne strom o nulové velikosti. Strop je pojistka proti
            // překlepu: dvacetkrát zvětšený sprite by přes sebe přetáhl půl
            // obrazovky a vypadalo by to jako chyba vykreslování.
            int scale = dto.Scale == 0 ? DecorationDef.DefaultScale : dto.Scale;
            if (scale is < 1 or > 12)
            {
                throw new ContentLoadException(path, $"Dekorace '{id}': 'scale' musí být 1–12, je {dto.Scale}.");
            }

            result.Add(new DecorationDef(
                id, ParseBiomeMask(path, $"Dekorace '{id}'", dto.Biomes, biomes),
                colors, (float)dto.Density, dto.MinSize, dto.MaxSize,
                string.IsNullOrWhiteSpace(dto.Sprite) ? null : dto.Sprite.Trim(),
                scale, dto.Sways));
        }

        return result;
    }

    private IReadOnlyList<FaunaDef> LoadFauna(string path, BiomeRegistry biomes)
    {
        var file = ReadFile<FaunaFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var result = new List<FaunaDef>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Fauna ?? new List<FaunaDto>())
        {
            string id = RequireId(path, dto.Id, "Fauna");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID fauny '{id}'.");
            }

            var color = ParseColor(path, dto.Color, $"Fauna '{id}'");
            if (dto.Herd is < 1 or > 12)
            {
                throw new ContentLoadException(
                    path, $"Fauna '{id}': 'herd' musí být 1–12, je {dto.Herd}.");
            }

            // Nula znamená „v datech nic nestojí" — pak platí kresba tak,
            // jak je. Bez toho by každý druh musel měřítko vypisovat.
            double scale = dto.Scale == 0 ? 1.0 : dto.Scale;
            if (scale is < 0.4 or > 3.0)
            {
                throw new ContentLoadException(
                    path, $"Fauna '{id}': 'scale' musí být 0,4–3, je {dto.Scale}.");
            }

            if (dto.Speed is <= 0 or > 500)
            {
                throw new ContentLoadException(path, $"Fauna '{id}': 'speed' musí být v (0, 500], je {dto.Speed}.");
            }

            var time = dto.TimeOfDay?.Trim().ToLowerInvariant() switch
            {
                null or "any" => FaunaTime.Any,
                "day" => FaunaTime.Day,
                "night" => FaunaTime.Night,
                _ => throw new ContentLoadException(path, $"Fauna '{id}': 'timeOfDay' musí být 'day', 'night' nebo 'any', je '{dto.TimeOfDay}'."),
            };

            result.Add(new FaunaDef(
                id, ParseBiomeMask(path, $"Fauna '{id}'", dto.Biomes, biomes),
                color, scale, (float)dto.Speed, time, dto.Glow, dto.Herd, dto.Shy, dto.Predator));
        }

        return result;
    }

    /// <summary>
    /// Vozidla pro dopravu po silnicích. Soubor je volitelný — bez něj se prostě
    /// nic nehýbe a hra běží jako dřív (kulisa nesmí být podmínkou spuštění).
    /// </summary>
    /// <summary>
    /// Létající kulisa ze stejného souboru jako vozidla — je to táž vrstva
    /// obsahu („čím se ve světě hýbe"), jen jiné prostředí.
    /// </summary>
    private IReadOnlyList<AircraftDef> LoadAircraft(string path, DefRegistry<BuildingDef> buildings)
    {
        if (!HasFile(path))
        {
            return Array.Empty<AircraftDef>();
        }

        var file = ReadFile<VehiclesFileDto>(path);
        var result = new List<AircraftDef>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Aircraft ?? new List<AircraftDto>())
        {
            string id = RequireId(path, dto.Id, "Letoun");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID letounu '{id}'.");
            }

            var color = ParseColor(path, dto.Color, $"Letoun '{id}'");
            if (dto.Speed is <= 0 or > 800)
            {
                throw new ContentLoadException(path, $"Letoun '{id}': 'speed' musí být v (0, 800], je {dto.Speed}.");
            }

            // Výška je čistě optická (odsazení od stínu). Nula by znamenala, že
            // letoun leze po zemi; přes sto pixelů by mu utekl stín z obrazovky.
            if (dto.Altitude is < 4 or > 120)
            {
                throw new ContentLoadException(path, $"Letoun '{id}': 'altitude' musí být 4–120, je {dto.Altitude}.");
            }

            if (dto.MinEra < 0)
            {
                throw new ContentLoadException(path, $"Letoun '{id}': 'minEra' nesmí být záporná, je {dto.MinEra}.");
            }

            int maxEra = dto.MaxEra ?? -1;
            if (maxEra >= 0 && maxEra < dto.MinEra)
            {
                throw new ContentLoadException(path,
                    $"Letoun '{id}': 'maxEra' ({maxEra}) je menší než 'minEra' ({dto.MinEra}) — nikdy by nelétal.");
            }

            // Domovská budova je ODKAZ: překlep by znamenal letoun, který nikdy
            // nevzlétne, a nikdo by nepoznal proč (CLAUDE.md: fail-fast).
            int home = -1;
            if (!string.IsNullOrWhiteSpace(dto.Home) && !buildings.TryIndexOf(dto.Home.Trim(), out home))
            {
                throw new ContentLoadException(path,
                    $"Letoun '{id}' vzlétá od neexistující budovy '{dto.Home}'.");
            }

            result.Add(new AircraftDef(id, color, (float)dto.Speed, (float)dto.Altitude, dto.MinEra, maxEra, home));
        }

        return result;
    }

    private IReadOnlyList<VehicleDef> LoadVehicles(string path)
    {
        if (!HasFile(path))
        {
            return Array.Empty<VehicleDef>();
        }

        var file = ReadFile<VehiclesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        var result = new List<VehicleDef>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Vehicles ?? new List<VehicleDto>())
        {
            string id = RequireId(path, dto.Id, "Vozidlo");
            if (!seenIds.Add(id))
            {
                throw new ContentLoadException(path, $"Duplicitní ID vozidla '{id}'.");
            }

            var color = ParseColor(path, dto.Color, $"Vozidlo '{id}'");
            if (dto.Width is < 1 or > 16)
            {
                throw new ContentLoadException(path, $"Vozidlo '{id}': 'width' musí být 1–16, je {dto.Width}.");
            }

            if (dto.Length is < 1 or > 32)
            {
                throw new ContentLoadException(path, $"Vozidlo '{id}': 'length' musí být 1–32, je {dto.Length}.");
            }

            if (dto.Speed is <= 0 or > 500)
            {
                throw new ContentLoadException(path, $"Vozidlo '{id}': 'speed' musí být v (0, 500], je {dto.Speed}.");
            }

            if (dto.MinEra < 0)
            {
                throw new ContentLoadException(path, $"Vozidlo '{id}': 'minEra' nesmí být záporná, je {dto.MinEra}.");
            }

            // Chybějící maxEra = jezdí navždy; převrácený rozsah je tichá chyba
            // obsahu — vozidlo by se nikdy neobjevilo.
            int maxEra = dto.MaxEra ?? -1;
            if (maxEra >= 0 && maxEra < dto.MinEra)
            {
                throw new ContentLoadException(path,
                    $"Vozidlo '{id}': 'maxEra' ({maxEra}) je menší než 'minEra' ({dto.MinEra}) — nikdy by nejezdilo.");
            }

            result.Add(new VehicleDef(id, color, dto.Width, dto.Length, (float)dto.Speed, dto.MinEra, maxEra, dto.Glow));
        }

        return result;
    }

    private static bool[] ParseBiomeMask(string path, string owner, string[]? biomeIds, BiomeRegistry biomes)
    {
        if (biomeIds is not { Length: > 0 })
        {
            throw new ContentLoadException(path, $"{owner} nemá vyplněné 'biomes'.");
        }

        var mask = new bool[biomes.Count];
        foreach (var biomeId in biomeIds)
        {
            if (biomeId is null || !biomes.TryIndexOf(biomeId.Trim(), out int index))
            {
                throw new ContentLoadException(path, $"{owner} odkazuje v 'biomes' na neexistující biom '{biomeId}'.");
            }

            mask[index] = true;
        }

        return mask;
    }

    // ----- jména osad -----

    private IReadOnlyList<string> LoadSettlementNames(string path)
    {
        var file = ReadFile<SettlementNamesFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.Names is not { Count: > 0 })
        {
            throw new ContentLoadException(path, "Soubor neobsahuje žádné jméno osady ('names').");
        }

        if (file.Names.Count > 10_000)
        {
            throw new ContentLoadException(path, $"Příliš mnoho jmen osad ({file.Names.Count}), maximum je 10000.");
        }

        var names = new List<string>(file.Names.Count);
        for (int i = 0; i < file.Names.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(file.Names[i]))
            {
                throw new ContentLoadException(path, $"Jméno osady na pozici {i} je prázdné.");
            }

            names.Add(file.Names[i].Trim());
        }

        return names;
    }

    // ----- jazyky -----

    private DefRegistry<LanguageDef> LoadLanguages(
        string langDirectory,
        BiomeRegistry biomes,
        DefRegistry<Resource> resources,
        DefRegistry<BuildingDef> buildings,
        WorldGenCatalog worldGen,
        DefRegistry<TechDef> techs,
        DefRegistry<PrestigeUpgradeDef> prestigeUpgrades,
        DefRegistry<PrestigeUpgradeDef> legacyUpgrades,
        DefRegistry<QuestDef> quests,
        DefRegistry<AchievementDef> achievements,
        DefRegistry<EventDef> events,
        DefRegistry<EraDef> eras,
        DefRegistry<ZoneTypeDef> zoneTypes,
        DefRegistry<GrowthPolicyDef> policies,
        DefRegistry<AscensionTierDef> tiers,
        DefRegistry<WeatherDef> weather,
        DefRegistry<LandmarkDef> landmarks,
        DefRegistry<FeatureDef> features,
        IReadOnlyList<DevlogEntry> devlog,
        DefRegistry<TerraformDef> terraform,
        IReadOnlyList<TutorialStepDef> tutorial,
        ChallengeCatalog challenges,
        ContractCatalog contracts,
        DistrictCatalog districts,
        SettlementRankLadder settlementRanks,
        CitizenCatalog citizens,
        ElectionConfig elections,
        IReadOnlyList<MilestoneDef> milestones,
        SeasonCalendar seasons,
        OrbitCatalog orbit,
        FigureCatalog figures,
        ChronicleCatalog chronicle,
        ScenarioCatalog scenarios,
        PoiCatalog poi,
        DoctrineCatalog doctrines)
    {
        if (!Directory.Exists(langDirectory))
        {
            throw new ContentLoadException(langDirectory, "Složka s jazyky 'data/lang' neexistuje.");
        }

        // Řazení podle jména souboru → deterministické pořadí jazyků v menu.
        var files = Directory.GetFiles(langDirectory, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        if (files.Length == 0)
        {
            throw new ContentLoadException(langDirectory, "Ve složce 'data/lang' není žádný jazyk (*.json).");
        }

        var languages = new List<LanguageDef>(files.Length);
        foreach (var file in files)
        {
            var dto = ReadFile<LanguageFileDto>(file);
            CheckSchemaVersion(file, dto.SchemaVersion);

            string id = RequireId(file, dto.Id, "Jazyk");
            if (string.IsNullOrWhiteSpace(dto.NativeName))
            {
                throw new ContentLoadException(file, $"Jazyk '{id}' nemá vyplněné 'nativeName'.");
            }

            if (dto.Strings is not { Count: > 0 })
            {
                throw new ContentLoadException(file, $"Jazyk '{id}' nemá žádné řetězce ('strings').");
            }

            languages.Add(new LanguageDef(id, dto.NativeName.Trim(), dto.Strings));
        }

        ValidateContentKeys(langDirectory, languages[0], biomes, resources, buildings, worldGen, techs, prestigeUpgrades, legacyUpgrades, quests, achievements, events, eras, zoneTypes, policies, tiers, weather, landmarks, features, devlog, terraform, tutorial, challenges, contracts, districts, settlementRanks, citizens, elections, milestones, seasons, orbit, figures, chronicle, scenarios, poi, doctrines);
        FillGapsFromBaseLanguage(langDirectory, languages);
        return new DefRegistry<LanguageDef>(languages, l => l.Id, "jazyk");
    }

    /// <summary>Každý kus obsahu musí mít jméno — kontroluje se první jazyk, shodu sad řeší <see cref="ValidateKeySetsMatch"/>.</summary>
    private static void ValidateContentKeys(
        string langDirectory,
        LanguageDef language,
        BiomeRegistry biomes,
        DefRegistry<Resource> resources,
        DefRegistry<BuildingDef> buildings,
        WorldGenCatalog worldGen,
        DefRegistry<TechDef> techs,
        DefRegistry<PrestigeUpgradeDef> prestigeUpgrades,
        DefRegistry<PrestigeUpgradeDef> legacyUpgrades,
        DefRegistry<QuestDef> quests,
        DefRegistry<AchievementDef> achievements,
        DefRegistry<EventDef> events,
        DefRegistry<EraDef> eras,
        DefRegistry<ZoneTypeDef> zoneTypes,
        DefRegistry<GrowthPolicyDef> policies,
        DefRegistry<AscensionTierDef> tiers,
        DefRegistry<WeatherDef> weather,
        DefRegistry<LandmarkDef> landmarks,
        DefRegistry<FeatureDef> features,
        IReadOnlyList<DevlogEntry> devlog,
        DefRegistry<TerraformDef> terraform,
        IReadOnlyList<TutorialStepDef> tutorial,
        ChallengeCatalog challenges,
        ContractCatalog contracts,
        DistrictCatalog districts,
        SettlementRankLadder settlementRanks,
        CitizenCatalog citizens,
        ElectionConfig elections,
        IReadOnlyList<MilestoneDef> milestones,
        SeasonCalendar seasons,
        OrbitCatalog orbit,
        FigureCatalog figures,
        ChronicleCatalog chronicle,
        ScenarioCatalog scenarios,
        PoiCatalog poi,
        DoctrineCatalog doctrines)
    {
        var required = new List<string>();
        foreach (var satellite in orbit.Satellites)
        {
            required.Add($"satellite.{satellite.Id}");
            required.Add($"satellite.{satellite.Id}.desc");
        }

        // Osobnost bez jména by se v toastu ohlásila doslova jako
        // „figure.mason" — a to je přesně ta chyba, kterou má fail-fast chytit
        // při startu, ne hráč po dvou hodinách hraní.
        foreach (var figure in figures.Figures)
        {
            required.Add($"figure.{figure.Id}");
            required.Add($"figure.{figure.Id}.desc");
        }

        // Věta kroniky se skládá v jazyce, ne v kódu: „po dvou letech" a „po
        // pěti letech" se v češtině liší a jednou šablonou se to nevyřeší.
        foreach (var line in chronicle.Templates)
        {
            required.Add(line.TextKey);
        }

        foreach (var scenario in scenarios.Scenarios)
        {
            required.Add(scenario.NameKey);
            required.Add(scenario.DescriptionKey);
        }

        foreach (var kind in poi.Kinds)
        {
            required.Add(kind.NameKey);
            required.Add(kind.DescriptionKey);
        }

        foreach (var relic in poi.Relics)
        {
            required.Add(relic.NameKey);
        }

        foreach (var doctrine in doctrines.Doctrines)
        {
            required.Add(doctrine.NameKey);
            required.Add(doctrine.DescriptionKey);
            for (int i = 0; i < doctrine.Nodes.Count; i++)
            {
                required.Add(doctrine.NodeNameKey(i));
            }
        }

        required.AddRange(biomes.All.Select(b => b.NameKey));
        required.AddRange(resources.All.Select(r => r.NameKey));
        required.AddRange(buildings.All.Select(b => b.NameKey));

        // Věta „k čemu ta budova je" je povinná stejně jako jméno. Bez ní se
        // z popisku dají vyčíst jen čísla — a hráč, který nikdy neviděl česle,
        // z receptu nepozná, co dělají.
        required.AddRange(buildings.All.Select(b => b.DescriptionKey));

        // Kategorie se v datech zavádí tím, že ji někdo napíše k budově — žádný
        // seznam kategorií neexistuje. Bez téhle kontroly se nová kategorie
        // pozná až tím, že v záložkách stavebního menu svítí holý klíč; přesně
        // tak se do hry dostalo „~category.industry~".
        required.AddRange(buildings.All.Select(b => $"category.{b.Category}").Distinct());
        required.AddRange(worldGen.Sizes.Select(s => s.NameKey));
        required.AddRange(worldGen.Presets.Select(p => p.NameKey));
        required.AddRange(techs.All.Select(t => t.NameKey));
        required.AddRange(techs.All.Select(t => t.DescriptionKey));
        required.AddRange(prestigeUpgrades.All.Select(u => u.NameKey));
        required.AddRange(prestigeUpgrades.All.Select(u => u.DescriptionKey));
        required.AddRange(legacyUpgrades.All.Select(u => u.NameKey));
        required.AddRange(legacyUpgrades.All.Select(u => u.DescriptionKey));
        required.AddRange(quests.All.Select(q => q.NameKey));
        required.AddRange(quests.All.Select(q => q.DescriptionKey));
        required.AddRange(achievements.All.Select(a => a.NameKey));
        required.AddRange(achievements.All.Select(a => a.DescriptionKey));
        foreach (var gameEvent in events.All)
        {
            required.Add(gameEvent.NameKey);
            required.Add(gameEvent.DescriptionKey);
            required.AddRange(gameEvent.Choices.Select(c => c.LabelKey));
        }

        required.AddRange(eras.All.Select(e => e.NameKey));
        required.AddRange(zoneTypes.All.Select(z => z.NameKey));
        required.AddRange(policies.All.Select(p => p.NameKey));
        required.AddRange(policies.All.Select(p => p.DescriptionKey));
        required.AddRange(terraform.All.Select(t => t.NameKey));
        required.AddRange(terraform.All.Select(t => t.DescriptionKey));
        foreach (var entry in devlog)
        {
            required.Add(entry.TitleKey);
            for (int i = 0; i < entry.LineCount; i++)
            {
                required.Add(entry.LineKey(i));
            }
        }
        required.AddRange(tiers.All.Select(t => t.NameKey));
        required.AddRange(weather.All.Select(w => w.NameKey));
        required.AddRange(landmarks.All.Select(l => l.NameKey));
        required.AddRange(features.All.Select(f => f.NameKey));
        required.AddRange(tutorial.Select(t => t.NameKey));
        required.AddRange(tutorial.Select(t => t.HintKey));
        required.AddRange(challenges.Challenges.Select(c => c.NameKey));
        required.AddRange(challenges.Challenges.Select(c => c.DescriptionKey));
        required.AddRange(contracts.Contracts.All.Select(c => c.NameKey));
        required.AddRange(districts.Types.All.Select(d => d.NameKey));
        required.AddRange(districts.Styles.Select(s => s.NameKey));
        required.AddRange(settlementRanks.Ranks.Select(r => r.NameKey));
        required.AddRange(citizens.Requests.All.Select(r => r.TextKey));
        required.AddRange(elections.Candidates.Select(c => c.NameKey));
        required.AddRange(elections.Candidates.Select(c => c.DescriptionKey));
        required.AddRange(milestones.Select(m => m.NameKey));
        required.AddRange(seasons.Seasons.Select(x => x.NameKey));
        required.AddRange(seasons.Seasons.Select(x => x.DescriptionKey));

        var missing = required.Where(key => !language.Strings.ContainsKey(key)).ToList();
        if (missing.Count > 0)
        {
            throw new ContentLoadException(
                langDirectory,
                $"Jazyku '{language.Id}' chybí jména obsahu: {string.Join(", ", missing.Take(10))}" +
                (missing.Count > 10 ? $" (+{missing.Count - 10} dalších)" : string.Empty));
        }
    }

    /// <summary>Všechny jazyky musí mít stejnou sadu klíčů — chybějící překlad se pozná při startu, ne ve hře.</summary>
    /// <summary>
    /// Doplní částečným jazykům chybějící klíče ze základního a spočítá pokrytí.
    ///
    /// <para>Klíč navíc (ve jazyce, ale ne v základu) je pořád chyba: je to skoro
    /// vždycky překlep, na který by se jinak nikdy nepřišlo, protože hra si takový
    /// řetězec nikdy nevyžádá.</para>
    /// </summary>
    private static void FillGapsFromBaseLanguage(string langDirectory, List<LanguageDef> languages)
    {
        var reference = languages[0];
        for (int i = 1; i < languages.Count; i++)
        {
            var language = languages[i];
            var extra = language.Strings.Keys.Where(k => !reference.Strings.ContainsKey(k)).ToList();
            if (extra.Count > 0)
            {
                throw new ContentLoadException(
                    langDirectory,
                    $"Jazyk '{language.Id}' má klíče, které základní jazyk '{reference.Id}' nezná — "
                    + $"{string.Join(", ", extra.Take(8))}{(extra.Count > 8 ? " …" : string.Empty)}. "
                    + "Nejspíš překlep: hra si takový řetězec nikdy nevyžádá.");
            }

            var merged = new Dictionary<string, string>(reference.Strings, StringComparer.Ordinal);
            int translated = 0;
            foreach (var pair in language.Strings)
            {
                merged[pair.Key] = pair.Value;
                translated++;
            }

            languages[i] = language with
            {
                Strings = merged,
                Coverage = reference.Strings.Count == 0 ? 1.0 : translated / (double)reference.Strings.Count,
            };
        }
    }

    // ----- worldgen -----

    private WorldGenCatalog LoadWorldGen(string path, BiomeRegistry biomes)
    {
        var file = ReadFile<WorldGenFileDto>(path);
        CheckSchemaVersion(path, file.SchemaVersion);

        if (file.Sizes is not { Count: > 0 })
        {
            throw new ContentLoadException(path, "Soubor neobsahuje žádnou velikost světa ('sizes').");
        }

        if (file.Presets is not { Count: > 0 })
        {
            throw new ContentLoadException(path, "Soubor neobsahuje žádný preset generátoru ('presets').");
        }

        var sizes = new List<WorldSize>(file.Sizes.Count);
        var sizeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Sizes)
        {
            sizes.Add(ValidateSize(path, dto, sizeIds));
        }

        var presets = new List<TerrainPreset>(file.Presets.Count);
        var presetIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in file.Presets)
        {
            presets.Add(ValidatePreset(path, dto, presetIds, biomes));
        }

        int defaultSize = ResolveDefault(path, "defaultSize", file.DefaultSize, sizes, s => s.Id);
        int defaultPreset = ResolveDefault(path, "defaultPreset", file.DefaultPreset, presets, p => p.Id);
        return new WorldGenCatalog(sizes, presets, defaultSize, defaultPreset);
    }

    private static WorldSize ValidateSize(string path, WorldSizeDto dto, HashSet<string> seenIds)
    {
        string id = RequireId(path, dto.Id, "Velikost světa");
        if (!seenIds.Add(id))
        {
            throw new ContentLoadException(path, $"Duplicitní ID velikosti světa '{id}'.");
        }

        if (dto.Width is < 16 or > 4096 || dto.Height is < 16 or > 4096)
        {
            throw new ContentLoadException(path, $"Velikost světa '{id}': rozměry {dto.Width}×{dto.Height} musí být v rozsahu 16–4096.");
        }

        return new WorldSize(id, dto.Width, dto.Height);
    }

    private static TerrainPreset ValidatePreset(string path, TerrainPresetDto dto, HashSet<string> seenIds, BiomeRegistry biomes)
    {
        string id = RequireId(path, dto.Id, "Preset generátoru");
        if (!seenIds.Add(id))
        {
            throw new ContentLoadException(path, $"Duplicitní ID presetu '{id}'.");
        }

        if (dto.SeaLevel is <= 0 or >= 1)
        {
            throw new ContentLoadException(path, $"Preset '{id}': 'seaLevel' musí být mezi 0 a 1 (bez krajů), je {dto.SeaLevel}.");
        }

        if (string.IsNullOrWhiteSpace(dto.FallbackBiome))
        {
            throw new ContentLoadException(path, $"Preset '{id}' nemá vyplněný 'fallbackBiome'.");
        }

        if (!biomes.TryIndexOf(dto.FallbackBiome.Trim(), out var fallbackIndex))
        {
            throw new ContentLoadException(path, $"Preset '{id}' odkazuje na neexistující biom '{dto.FallbackBiome}' ve 'fallbackBiome'.");
        }

        if (biomes[fallbackIndex].IsWater)
        {
            throw new ContentLoadException(path, $"Preset '{id}': 'fallbackBiome' ('{dto.FallbackBiome}') musí být pevninský biom, ne vodní.");
        }

        var elevation = ValidateNoise(path, id, "elevationNoise", dto.ElevationNoise);
        var moisture = ValidateNoise(path, id, "moistureNoise", dto.MoistureNoise);

        // Řeky jsou volitelné: bez 'riverNoise' (nebo s nulovou šířkou) se negenerují.
        NoiseSpec? river = dto.RiverNoise is null ? null : ValidateNoise(path, id, "riverNoise", dto.RiverNoise);
        if (dto.RiverWidth is < 0 or > 0.2)
        {
            throw new ContentLoadException(path, $"Preset '{id}': 'riverWidth' musí být 0–0.2, je {dto.RiverWidth}.");
        }

        if (dto.RiverMaxElevation is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"Preset '{id}': 'riverMaxElevation' musí být 0–1, je {dto.RiverMaxElevation}.");
        }

        // Klima je volitelné: bez 'temperatureNoise' se biomy vybírají jen podle
        // výšky a vlhkosti (starší obsah tak zůstává platný).
        NoiseSpec? temperature = dto.TemperatureNoise is null
            ? null
            : ValidateNoise(path, id, "temperatureNoise", dto.TemperatureNoise);

        if (dto.TemperatureBandTiles < 0)
        {
            throw new ContentLoadException(path, $"Preset '{id}': 'temperatureBandTiles' nesmí být záporné, je {dto.TemperatureBandTiles}.");
        }

        if (dto.TemperatureLapse is < 0 or > 1)
        {
            throw new ContentLoadException(path, $"Preset '{id}': 'temperatureLapse' musí být 0–1, je {dto.TemperatureLapse}.");
        }

        int riverBiome = -1;
        if (!string.IsNullOrWhiteSpace(dto.RiverBiome))
        {
            if (!biomes.TryIndexOf(dto.RiverBiome.Trim(), out riverBiome))
            {
                throw new ContentLoadException(path, $"Preset '{id}' odkazuje na neexistující biom '{dto.RiverBiome}' v 'riverBiome'.");
            }

            if (!biomes[riverBiome].IsWater)
            {
                throw new ContentLoadException(path, $"Preset '{id}': 'riverBiome' ('{dto.RiverBiome}') musí být vodní biom.");
            }
        }

        float riverMaxElevation = dto.RiverMaxElevation <= 0 ? 1f : (float)dto.RiverMaxElevation;
        if (dto.TemperatureShift is < -1 or > 1 || dto.MoistureShift is < -1 or > 1)
        {
            throw new ContentLoadException(path, $"Preset '{id}': 'temperatureShift' a 'moistureShift' musí být −1 až 1.");
        }

        int fillBiome = -1;
        if (!string.IsNullOrWhiteSpace(dto.FillBiome) && !biomes.TryIndexOf(dto.FillBiome.Trim(), out fillBiome))
        {
            throw new ContentLoadException(path, $"Preset '{id}' odkazuje na neexistující biom '{dto.FillBiome}' v 'fillBiome'.");
        }

        return new TerrainPreset(
            id, (float)dto.SeaLevel, fallbackIndex, elevation, moisture,
            river, (float)dto.RiverWidth, riverMaxElevation,
            temperature, (float)dto.TemperatureBandTiles, (float)dto.TemperatureLapse, riverBiome,
            (float)dto.TemperatureShift, (float)dto.MoistureShift, ParsePatches(path, id, dto.Patches, biomes),
            fillBiome);
    }

    /// <summary>Záplaty biomů presetu: biom, na čem smí ležet, šum a práh.</summary>
    private static IReadOnlyList<BiomePatch>? ParsePatches(
        string path, string presetId, List<BiomePatchDto>? dtos, BiomeRegistry biomes)
    {
        if (dtos is null || dtos.Count == 0)
        {
            return null;
        }

        var result = new List<BiomePatch>(dtos.Count);
        foreach (var dto in dtos)
        {
            if (dto.Biome is null || !biomes.TryIndexOf(dto.Biome, out int biome))
            {
                throw new ContentLoadException(path, $"Preset '{presetId}': záplata odkazuje na neexistující biom '{dto.Biome}'.");
            }

            if (dto.On is not { Count: > 0 })
            {
                throw new ContentLoadException(path, $"Preset '{presetId}', záplata '{dto.Biome}': chybí 'on' — na čem smí ležet.");
            }

            var on = new bool[biomes.Count];
            foreach (string under in dto.On)
            {
                if (!biomes.TryIndexOf(under, out int index))
                {
                    throw new ContentLoadException(path, $"Preset '{presetId}', záplata '{dto.Biome}': neznámý biom '{under}' v 'on'.");
                }

                on[index] = true;
            }

            if (dto.Threshold is <= 0 or >= 1)
            {
                throw new ContentLoadException(path, $"Preset '{presetId}', záplata '{dto.Biome}': 'threshold' musí být v (0, 1).");
            }

            result.Add(new BiomePatch(biome, on, ValidateNoise(path, presetId, $"patches.{dto.Biome}.noise", dto.Noise), (float)dto.Threshold));
        }

        return result;
    }

    private static NoiseSpec ValidateNoise(string path, string presetId, string field, NoiseDto? dto)
    {
        if (dto is null)
        {
            throw new ContentLoadException(path, $"Preset '{presetId}' nemá vyplněný blok '{field}'.");
        }

        if (dto.Frequency is <= 0 or > 100)
        {
            throw new ContentLoadException(path, $"Preset '{presetId}', '{field}': 'frequency' musí být v (0, 100], je {dto.Frequency}.");
        }

        if (dto.Octaves is < 1 or > 10)
        {
            throw new ContentLoadException(path, $"Preset '{presetId}', '{field}': 'octaves' musí být 1–10, je {dto.Octaves}.");
        }

        if (dto.Persistence is <= 0 or > 1)
        {
            throw new ContentLoadException(path, $"Preset '{presetId}', '{field}': 'persistence' musí být v (0, 1], je {dto.Persistence}.");
        }

        if (dto.Lacunarity is < 1 or > 8)
        {
            throw new ContentLoadException(path, $"Preset '{presetId}', '{field}': 'lacunarity' musí být 1–8, je {dto.Lacunarity}.");
        }

        return new NoiseSpec((float)dto.Frequency, dto.Octaves, (float)dto.Persistence, (float)dto.Lacunarity);
    }

    // ----- společné pomůcky -----

    private static int ResolveDefault<T>(string path, string field, string? id, List<T> items, Func<T, string> idSelector)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return 0;
        }

        var wanted = id.Trim();
        for (int i = 0; i < items.Count; i++)
        {
            if (idSelector(items[i]) == wanted)
            {
                return i;
            }
        }

        throw new ContentLoadException(path, $"'{field}' odkazuje na neexistující ID '{id}'.");
    }

    private static string RequireId(string path, string? id, string what)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ContentLoadException(path, $"{what} nemá vyplněné 'id'.");
        }

        return id.Trim();
    }

    /// <summary>
    /// <c>quest:&lt;id&gt;</c> nebo <c>challenge:&lt;id&gt;</c>. Že odkazovaný úkol
    /// či výzva existuje, se ověří až po načtení všeho (<see cref="CheckRewardUnlocks"/>).
    /// </summary>
    private static string? ParseUnlockedBy(string path, string owner, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        if (!trimmed.StartsWith("quest:", StringComparison.Ordinal)
            && !trimmed.StartsWith("challenge:", StringComparison.Ordinal))
        {
            throw new ContentLoadException(path, $"{owner}: 'unlockedBy' musí být 'quest:<id>' nebo 'challenge:<id>', je '{value}'.");
        }

        return trimmed;
    }

    /// <summary>Vzhled z dat: tvar a prvky z katalogu, barvy jako #RRGGBB.</summary>
    private static BuildingLook? ParseLook(string path, string id, BuildingLookDto? dto)
    {
        if (dto is null)
        {
            return null;
        }

        string shape = dto.Shape?.Trim() ?? string.Empty;
        if (!BuildingLook.KnownShapes.Contains(shape))
        {
            throw new ContentLoadException(path,
                $"Budova '{id}': neznámý tvar vzhledu '{dto.Shape}' (povoleno: {string.Join(", ", BuildingLook.KnownShapes.OrderBy(name => name))}).");
        }

        var features = new List<string>();
        foreach (string raw in dto.Features ?? new List<string>())
        {
            string feature = raw.Trim();
            if (!BuildingLook.KnownFeatures.Contains(feature))
            {
                throw new ContentLoadException(path,
                    $"Budova '{id}': neznámý prvek vzhledu '{raw}' (povoleno: {string.Join(", ", BuildingLook.KnownFeatures.OrderBy(name => name))}).");
            }

            features.Add(feature);
        }

        return new BuildingLook(
            shape,
            ParseColor(path, dto.Wall, $"budova '{id}' (look.wall)"),
            ParseColor(path, dto.Roof, $"budova '{id}' (look.roof)"),
            ParseColor(path, dto.Accent, $"budova '{id}' (look.accent)"),
            dto.Glow is null ? null : ParseColor(path, dto.Glow, $"budova '{id}' (look.glow)"),
            features);
    }

    /// <summary>
    /// Odkazy <c>unlockedBy</c> musí mířit na existující úkol či výzvu — jinak by
    /// budova či politika zůstala zamčená navždy a nikdo by nevěděl proč.
    /// <c>challenge:all</c> je vyhrazený klíč „všechny výzvy" (odměna Mistra).
    /// </summary>
    private static void CheckRewardUnlocks(
        string buildingsPath, string policiesPath, string districtsPath,
        DefRegistry<BuildingDef> buildings, DefRegistry<GrowthPolicyDef> policies, DistrictCatalog districts,
        DefRegistry<QuestDef> quests, ScenarioCatalog scenarios, bool checkShared)
    {
        foreach (var building in buildings.All)
        {
            CheckRewardUnlock(buildingsPath, $"Budova '{building.Id}'", building.UnlockedBy, quests, scenarios);
        }

        // Politiky a styly čtvrtí sdílí všechny světy a jejich odkazy ověří
        // načtení Domoviny. Kolonie Velké cíle ani výzvy nemá — odměna výzvy
        // platí z profilu hráče i tady, odměna cíle Domoviny se tu prostě neodemkne.
        if (!checkShared)
        {
            return;
        }

        foreach (var policy in policies.All)
        {
            CheckRewardUnlock(policiesPath, $"Politika '{policy.Id}'", policy.UnlockedBy, quests, scenarios);
        }

        foreach (var style in districts.Styles)
        {
            CheckRewardUnlock(districtsPath, $"Styl čtvrti '{style.Id}'", style.UnlockedBy, quests, scenarios);
        }
    }

    private static void CheckRewardUnlock(
        string path, string owner, string? unlock, DefRegistry<QuestDef> quests, ScenarioCatalog scenarios)
    {
        if (unlock is null)
        {
            return;
        }

        bool known;
        if (unlock.StartsWith("quest:", StringComparison.Ordinal))
        {
            known = quests.TryIndexOf(unlock["quest:".Length..], out _);
        }
        else
        {
            string challenge = unlock[ChallengeRewards.Prefix.Length..];
            known = challenge == ChallengeRewards.AllChallengesId
                ? scenarios.Count > 0
                : scenarios.IndexOf(challenge) >= 0;
        }

        if (!known)
        {
            throw new ContentLoadException(path, $"{owner}: 'unlockedBy' odkazuje na neexistující '{unlock}'.");
        }
    }

    private static RgbColor ParseColor(string path, string? value, string owner)
    {
        if (!RgbColor.TryParse(value, out var color))
        {
            throw new ContentLoadException(path, $"{owner} má neplatnou barvu 'mapColor' = '{value}' (očekávám '#RRGGBB').");
        }

        return color;
    }

    private static void CheckSchemaVersion(string path, int version)
    {
        if (version != SupportedSchemaVersion)
        {
            throw new ContentLoadException(path, $"Nepodporovaná verze schématu {version}, tato verze hry rozumí verzi {SupportedSchemaVersion}.");
        }
    }

    /// <summary>
    /// Načte datový soubor a navrství na něj stejnojmenné soubory z modů.
    ///
    /// <para>Tohle je jediné místo, kudy do hry tečou data — proto tu vrstvení
    /// modů stojí. Kdyby se řešilo v každé <c>Load*</c> metodě zvlášť, půlka
    /// obsahu by se moddovat nedala a nikdo by nepřišel na to proč.</para>
    /// </summary>
    private T ReadFile<T>(string path)
    {
        // Svět: položky základního souboru, které mu patří (WorldScope), a přes
        // ně složka světa stejným slévačem jako mody. Soubor, který má jen svět
        // (networks.json na Duně), je sám sobě základem.
        string? worldPath = WorldOverlayPath(path);
        bool hasBase = File.Exists(path);
        bool hasWorld = worldPath is not null && File.Exists(worldPath);
        if (!hasBase && !hasWorld)
        {
            throw new ContentLoadException(path, "Soubor nenalezen.");
        }

        string text = hasBase
            ? WorldScope.Filter(Path.GetFileName(path), File.ReadAllText(path), _worldId, _substitutes, _knownResources)
            : File.ReadAllText(worldPath!);
        var overlays = OverlaysFor(path);
        if (hasBase && hasWorld)
        {
            overlays.Insert(0, File.ReadAllText(worldPath!)); // svět pod mody: mod smí upravit i kolonii
        }

        try
        {
            string json = JsonOverlay.Merge(text, overlays);
            var parsed = JsonSerializer.Deserialize<T>(json, JsonOptions);
            return parsed ?? throw new ContentLoadException(path, "Soubor obsahuje jen 'null'.");
        }
        catch (JsonException ex)
        {
            // Výpis provinilého řádku je tu proto, že hlášku od .NET nikdo
            // nepřečte jako návod. „Expected either ',', '}', or ']'" je pravda,
            // ale co s tím, pozná až ten, kdo ten řádek vidí — a přes celý
            // soubor o půldruhém tisíci řádcích ho hledá zbytečně dlouho.
            //
            // Čárka chybí na řádku PŘED tím, který parser ohlásí, takže se
            // ukazují oba.
            string excerpt = overlays.Count == 0 ? Excerpt(text, ex.LineNumber) : string.Empty;
            throw new ContentLoadException(path, $"Neplatný JSON: {ex.Message}{excerpt}");
        }
    }

    /// <summary>
    /// Provinilý řádek a ten před ním, očíslované od jedné (parser čísluje od nuly).
    /// Prázdný řetězec, když se řádek určit nedá.
    /// </summary>
    private static string Excerpt(string text, long? zeroBasedLine)
    {
        if (zeroBasedLine is not { } line || line < 0)
        {
            return string.Empty;
        }

        var lines = text.Split('\n');
        int index = (int)Math.Min(line, lines.Length - 1);
        int from = Math.Max(0, index - 1);

        var builder = new System.Text.StringBuilder();
        for (int i = from; i <= index; i++)
        {
            builder.Append(Environment.NewLine)
                .Append("  řádek ").Append(i + 1).Append(": ")
                .Append(lines[i].TrimEnd('\r'))
                .Append(i == index ? "   ← tady" : string.Empty);
        }

        return builder.ToString();
    }

    /// <summary>Obsah stejnojmenných souborů z modů, v pořadí uplatnění.</summary>
    private List<string> OverlaysFor(string path)
    {
        var overlays = new List<string>();
        if (_mods.Count == 0)
        {
            return overlays;
        }

        // Modová cesta je stejná jako základní, jen s jiným kořenem — díky tomu
        // se modu nedá omylem podstrčit soubor odjinud.
        string fileName = Path.GetFileName(path);
        string parent = Path.GetFileName(Path.GetDirectoryName(path) ?? string.Empty);
        bool inSubfolder = parent == "lang";

        foreach (var mod in _mods)
        {
            string candidate = inSubfolder
                ? Path.Combine(mod.Directory, parent, fileName)
                : Path.Combine(mod.Directory, fileName);
            if (File.Exists(candidate))
            {
                overlays.Add(File.ReadAllText(candidate));
            }
        }

        return overlays;
    }
}
