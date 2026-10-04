using CivDle.Core.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace CivDle.Rendering.Sprites;

/// <summary>
/// Procedurálně vygenerovaná knihovna spritů a ikon (dokud nejsou skutečné assety):
/// ikony surovin, sprity budov, těžitelné objekty (strom, kámen) a agenti (chodci,
/// vozíky). Sprity se generují jednou při startu a odkazují se stabilním ID
/// (stejný princip jako budoucí atlas). Neznámé ID vrací <c>null</c> → volající
/// se elegantně vrátí k barevnému obdélníku.
///
/// „Kód = jak" (kresba), „data = co" (které ID která budova/surovina používá).
/// Až přijdou hotové textury, tahle třída se nahradí načtením atlasu beze změny
/// volajících.
/// </summary>
public sealed class SpriteLibrary : IDisposable
{
    /// <summary>Rozlišení, ve kterém se sprity kreslí (pak se škálují na dlaždice).</summary>
    public const int SpriteSize = 32;

    /// <summary>Rozlišení ikon surovin.</summary>
    public const int IconSize = 24;

    /// <summary>Velikost znaku hry v hlavním menu.</summary>
    public const int LogoSize = 96;

    /// <summary>
    /// Planeta v orbitálním pohledu. Větší než ostatní sprity schválně: kreslí
    /// se přes půl obrazovky a při zvětšení menší předlohy by z ní byly kostky.
    /// </summary>
    public const int PlanetSize = 128;

    private readonly Dictionary<string, Texture2D> _sprites = new(StringComparer.Ordinal);

    /// <summary>
    /// Bílé siluety spritů, počítané až na vyžádání.
    ///
    /// <para>K čemu: obarvit sprite bíle přes tint nejde — tint <b>násobí</b>,
    /// takže tmavě hnědá střecha krát bílá je pořád tmavě hnědá střecha.
    /// Aditivní míchání ji zesvětlí jen o zlomek, protože přičítá tutéž
    /// tmavou barvu. Silueta má bílé RGB a průhlednost původního spritu, takže
    /// se dá kreslit v jakékoli barvě a přesně kopíruje tvar.</para>
    ///
    /// <para>Počítá se líně: masku potřebuje sníh na střechách, tedy zlomek
    /// spritů a jen v zimě. Vyrábět je pro všechno při startu by byla dvojnásobná
    /// paměť za něco, co se většinou nepoužije.</para>
    /// </summary>
    private readonly Dictionary<string, Texture2D> _masks = new(StringComparer.Ordinal);

    private readonly GraphicsDevice _device;

    /// <summary>
    /// Postaví knihovnu spritů.
    /// </summary>
    /// <param name="device">Grafické zařízení, na kterém vzniknou textury.</param>
    /// <param name="fauna">
    /// Druhy zvěře z obsahu. Kresba si z nich bere <b>barvu a měřítko</b> —
    /// barva byla dřív napsaná dvakrát, v datech i tady v kódu, a změna
    /// v datech pak přebarvila zvíře na minimapě, ale sprite ne.
    /// </param>
    public SpriteLibrary(GraphicsDevice device, IReadOnlyList<FaunaDef> fauna, IReadOnlyList<BuildingDef>? buildings = null)
    {
        _device = device;
        // Suroviny (ikony do HUD).
        Add(device, "icon.wood", IconSize, WoodIcon);
        Add(device, "icon.planks", IconSize, PlanksIcon);
        Add(device, "icon.stone", IconSize, StoneIcon);
        Add(device, "icon.food", IconSize, FoodIcon);
        Add(device, "icon.grain", IconSize, GrainIcon);
        Add(device, "icon.flour", IconSize, FlourIcon);
        Add(device, "icon.bread", IconSize, BreadIcon);
        Add(device, "icon.tools", IconSize, ToolsIcon);
        Add(device, "icon.copper_ore", IconSize, canvas => OreIcon(canvas, new Color(196, 120, 66)));
        Add(device, "icon.iron_ore", IconSize, canvas => OreIcon(canvas, new Color(150, 140, 132)));
        Add(device, "icon.coal", IconSize, canvas => OreIcon(canvas, new Color(62, 60, 64)));
        Add(device, "icon.silicon", IconSize, canvas => OreIcon(canvas, new Color(158, 168, 184)));
        Add(device, "icon.bronze", IconSize, canvas => IngotIcon(canvas, new Color(206, 140, 76)));
        Add(device, "icon.iron", IconSize, canvas => IngotIcon(canvas, new Color(168, 170, 176)));
        Add(device, "icon.steel", IconSize, canvas => IngotIcon(canvas, new Color(126, 140, 158)));
        Add(device, "icon.nanomaterial", IconSize, canvas => IngotIcon(canvas, new Color(178, 132, 220)));
        Add(device, "icon.science", IconSize, ScienceIcon);
        Add(device, "icon.faith", IconSize, FaithIcon);
        Add(device, "icon.machine_parts", IconSize, GearIcon);
        Add(device, "icon.electronics", IconSize, ChipIcon);
        Add(device, "icon.computer", IconSize, ComputerIcon);
        Add(device, "icon.robot", IconSize, RobotIcon);
        Add(device, "icon.uranium", IconSize, UraniumIcon);
        Add(device, "icon.kelp", IconSize, KelpIcon);
        Add(device, "icon.nodules", IconSize, NodulesIcon);

        // Suroviny Duny (sklo a koření vozí trasy i na Domovinu).
        Add(device, "icon.glass", IconSize, GlassIcon);
        Add(device, "icon.spice", IconSize, SpiceIcon);

        // Artikly ostatních kolonií: Domovina je dováží pro Souhvězdí.
        Add(device, "icon.cut_crystal", IconSize, CutCrystalIcon);
        Add(device, "icon.pearls", IconSize, PearlsIcon);
        Add(device, "icon.rare_earths", IconSize, RareEarthsIcon);
        Add(device, "icon.helium3", IconSize, Helium3Icon);
        Add(device, "icon.biocrystal", IconSize, BiocrystalIcon);
        Add(device, "icon.sand", IconSize, SandIcon);
        Add(device, "icon.clay", IconSize, ClayIcon);
        Add(device, "icon.adobe", IconSize, AdobeIcon);
        Add(device, "icon.salt", IconSize, SaltIcon);

        // Ikony do HUD. Lišta plná slov je v akční hře nečitelná: hráč hledá
        // tvar, ne text. Popis nese bublina, ikona nese poznání.
        // Znak hry do hlavního menu. Kreslí se stejně jako ostatní ikony —
        // procedurálně, ne ze souboru — jen ve větším rozlišení, protože
        // v menu sedí přes sto pixelů.
        Add(device, "ui.logo", LogoSize, Logo);

        Add(device, "ui.build", IconSize, UiBuild);
        Add(device, "ui.road", IconSize, UiRoad);
        Add(device, "ui.demolish", IconSize, UiDemolish);
        Add(device, "ui.zone", IconSize, UiZone);
        Add(device, "ui.plant", IconSize, UiPlant);
        Add(device, "ui.terraform", IconSize, UiTerraform);
        Add(device, "ui.template", IconSize, UiTemplate);
        Add(device, "ui.faith", IconSize, FaithIcon);
        Add(device, "ui.festival", IconSize, UiFestival);
        Add(device, "ui.home", IconSize, UiHome);
        Add(device, "ui.settlements", IconSize, UiSettlements);
        Add(device, "ui.quests", IconSize, UiQuests);
        Add(device, "ui.contracts", IconSize, UiContracts);
        Add(device, "ui.tech", IconSize, ScienceIcon);
        Add(device, "ui.governor", IconSize, UiGovernor);
        Add(device, "ui.ascend", IconSize, UiAscend);
        Add(device, "ui.grandwork", IconSize, UiGrandWork);
        Add(device, "ui.legacy", IconSize, UiLegacy);
        Add(device, "ui.figures", IconSize, UiFigures);
        Add(device, "ui.carillon", IconSize, UiCarillon);
        Add(device, "fx.anomaly", SpriteSize, FxAnomaly);

        // Anomálie podle druhu. Jeden fialový kosočtverec pro všechno říkal
        // jen „něco tu je" — hráč se ale rozhoduje, kam poslat výpravu, a to
        // je rozhodnutí mezi zasypanou ruinou a spadlým meteoritem. Značka,
        // která ten rozdíl neukáže, ho nutí klikat, aby se to dozvěděl.
        Add(device, "poi.buried_ruin", SpriteSize, PoiBuriedRuin);
        Add(device, "poi.sky_stone", SpriteSize, PoiSkyStone);
        Add(device, "poi.sunken_hold", SpriteSize, PoiSunkenHold);
        Add(device, "poi.old_archive", SpriteSize, PoiOldArchive);
        Add(device, "ui.doctrines", IconSize, UiDoctrines);
        Add(device, "ui.inspector", IconSize, UiInspector);
        Add(device, "ui.power", IconSize, UiPower);
        Add(device, "ui.subsea", IconSize, UiSubsea);
        Add(device, "ui.chains", IconSize, UiChains);
        Add(device, "ui.frontier", IconSize, UiFrontier);
        Add(device, "ui.stats", IconSize, UiStats);
        Add(device, "ui.trophy", IconSize, UiTrophy);
        Add(device, "ui.chronicle", IconSize, UiChronicle);
        Add(device, "ui.vote", IconSize, UiVote);
        Add(device, "ui.play", IconSize, UiPlay);
        Add(device, "ui.pause", IconSize, UiPause);
        Add(device, "ui.fast", IconSize, UiFast);

        // Akce nad budovou. Ikonka nese význam rychleji než slovo — v panelu jsou
        // „šipka nahoru" a „čtyři čtverce v jeden" poznat na první pohled.
        Add(device, "icon.upgrade", IconSize, UpgradeIcon);
        Add(device, "icon.merge", IconSize, MergeIcon);

        // Těžitelné objekty na terénu.
        // Drobnosti na zemi. Kreslí se na malé plátno schválně: na dlaždici
        // o šestnácti pixelech je trs trávy velký šest až deset a větší plátno
        // by se jen zmenšilo do kaše.
        Add(device, "deco.tuft", PropSpriteSize, DecoTuft);
        Add(device, "deco.fern", PropSpriteSize, DecoFern);
        Add(device, "deco.flowers", PropSpriteSize, DecoFlowers);
        Add(device, "deco.pebbles", PropSpriteSize, DecoPebbles);
        Add(device, "deco.boulder", PropSpriteSize, DecoBoulder);
        Add(device, "deco.bush", PropSpriteSize, DecoBush);
        Add(device, "deco.reed", PropSpriteSize, DecoReed);
        Add(device, "deco.driftstone", PropSpriteSize, DecoDriftstone);
        Add(device, "deco.coral", PropSpriteSize, DecoCoral);
        Add(device, "deco.ice_floe", PropSpriteSize, DecoIceFloe);

        // Stromy mají vlastní, větší plátno: les je ve výsledku největší
        // zelená plocha na obrazovce a keř nafouknutý na velikost stromu
        // vypadá jako rozmazaná skvrna.
        Add(device, "deco.broadleaf", TreeSpriteSize, DecoBroadleaf);
        Add(device, "deco.conifer", TreeSpriteSize, DecoConifer);
        Add(device, "deco.jungle_tree", TreeSpriteSize, DecoJungleTree);
        Add(device, "deco.acacia", TreeSpriteSize, DecoAcacia);
        Add(device, "deco.mangrove", TreeSpriteSize, DecoMangrove);
        Add(device, "deco.dead_tree", TreeSpriteSize, DecoDeadTree);

        // Drobnosti čtvrtí. Malé plátno jako ostatní props: leží mezi domy
        // a mají ulici dát tvář, ne se s domy přetahovat o pozornost.
        Add(device, "deco.crates", PropSpriteSize, DecoCrates);
        Add(device, "deco.pipes", PropSpriteSize, DecoPipes);
        Add(device, "deco.hedge", PropSpriteSize, DecoHedge);
        Add(device, "deco.bench", PropSpriteSize, DecoBench);
        Add(device, "deco.pallets", PropSpriteSize, DecoPallets);
        Add(device, "deco.transformer", PropSpriteSize, DecoTransformer);

        Add(device, "node.tree", SpriteSize, Tree);
        Add(device, "node.rock", SpriteSize, Rock);
        Add(device, "node.stump", SpriteSize, Stump);
        Add(device, "node.rubble", SpriteSize, Rubble);

        // Výrazná místa na mapě. Barevný čtvereček neřekl nic — vrak lodi má
        // vypadat jako vrak lodi, ruiny jako ruiny. Data říkají, který sprite
        // který landmark použije (viz landmarks.json).
        Add(device, "landmark.shipwreck", SpriteSize, Shipwreck);
        Add(device, "landmark.ruins", SpriteSize, Ruins);
        Add(device, "landmark.stone_circle", SpriteSize, StoneCircle);
        Add(device, "landmark.bones", SpriteSize, Bones);
        Add(device, "landmark.crystal", SpriteSize, Crystal);
        Add(device, "landmark.geyser", SpriteSize, Geyser);
        Add(device, "landmark.cave", SpriteSize, Cave);
        Add(device, "landmark.oasis", SpriteSize, Oasis);
        Add(device, "landmark.bigtree", SpriteSize, BigTree);
        Add(device, "landmark.berries", SpriteSize, Berries);
        Add(device, "landmark.herd", SpriteSize, Herd);
        Add(device, "landmark.shoal", SpriteSize, Shoal);
        Add(device, "landmark.vein", SpriteSize, OreVein);
        Add(device, "landmark.cliff", SpriteSize, Cliff);
        Add(device, "landmark.volcano", SpriteSize, Volcano);
        Add(device, "landmark.lava", SpriteSize, Lava);
        Add(device, "landmark.saltflat", SpriteSize, SaltFlat);
        Add(device, "landmark.waterfall", SpriteSize, Waterfall);
        Add(device, "landmark.reeds", SpriteSize, Reeds);
        Add(device, "landmark.driftwood", SpriteSize, Driftwood);
        Add(device, "landmark.tidepool", SpriteSize, TidePool);
        Add(device, "landmark.icearch", SpriteSize, IceArch);
        Add(device, "landmark.seal", SpriteSize, Seal);
        Add(device, "landmark.kelp", SpriteSize, Kelp);
        Add(device, "landmark.whale", SpriteSize, Whale);

        // Budovy.
        Add(device, "building.house", SpriteSize, canvas => House(canvas, new Color(196, 110, 66)));
        Add(device, "building.cottage", SpriteSize, canvas => House(canvas, new Color(176, 86, 74)));
        Add(device, "building.lumber_camp", SpriteSize, LumberCamp);
        Add(device, "building.lumberyard", SpriteSize, LumberCamp);
        Add(device, "building.tree_nursery", SpriteSize, TreeNursery);
        Add(device, "building.irrigation_works", SpriteSize, IrrigationWorks);
        Add(device, "building.drainage_works", SpriteSize, DrainageWorks);
        Add(device, "building.forestry_office", SpriteSize, ForestryOffice);
        Add(device, "building.polder_mill", SpriteSize, PolderMill);
        Add(device, "building.scout_balloon", SpriteSize, ScoutBalloon);
        Add(device, "building.radar_station", SpriteSize, RadarStation);
        Add(device, "building.sawmill", SpriteSize, Sawmill);
        Add(device, "building.quarry", SpriteSize, Quarry);
        Add(device, "building.mine", SpriteSize, Mine);
        Add(device, "building.farm", SpriteSize, Farm);
        Add(device, "building.plantation", SpriteSize, Plantation);
        Add(device, "building.warehouse", SpriteSize, Warehouse);
        Add(device, "building.great_warehouse", SpriteSize, GreatWarehouse);
        Add(device, "building.logistics_hub", MegaSpriteSize, LogisticsHub);
        Add(device, "building.windmill", SpriteSize, Windmill);
        Add(device, "building.market", SpriteSize, Market);
        Add(device, "building.toolmaker", SpriteSize, Toolmaker);

        // Věda. Jeden tvar ve třech velikostech čte hráč jako jednu rodinu —
        // „tady se bádá" pozná i bez popisku.
        Add(device, "building.library", SpriteSize, canvas => Schoolhouse(canvas, floors: 1));
        Add(device, "building.school", SpriteSize, canvas => Schoolhouse(canvas, floors: 2));
        Add(device, "building.university", SpriteSize, canvas => Schoolhouse(canvas, floors: 3));
        Add(device, "building.research_lab", SpriteSize, ResearchLab);

        // Víra: rostoucí silueta se stejným znakem — svatyně, chrám, klášter.
        Add(device, "building.shrine", SpriteSize, canvas => Sanctuary(canvas, height: 12));
        Add(device, "building.temple", SpriteSize, canvas => Sanctuary(canvas, height: 20));
        Add(device, "building.monastery", SpriteSize, canvas => Sanctuary(canvas, height: 26));

        // Éra kamene a dřeva.
        Add(device, "building.granary", SpriteSize, Granary);
        Add(device, "building.depot", SpriteSize, Depot);
        Add(device, "building.workshop", SpriteSize, Workshop);
        Add(device, "building.charcoal_kiln", SpriteSize, CharcoalKiln);
        Add(device, "building.fishing_hut", SpriteSize, FishingHut);
        Add(device, "building.hunters_lodge", SpriteSize, HuntersLodge);
        Add(device, "building.brick_house", SpriteSize, canvas => TownHouse(canvas, new Color(178, 96, 78), floors: 2));
        Add(device, "building.tenement", SpriteSize, canvas => TownHouse(canvas, new Color(150, 108, 92), floors: 3));

        // Doly a hutě.
        Add(device, "building.iron_mine", SpriteSize, canvas => MineShaft(canvas, new Color(120, 112, 108)));
        Add(device, "building.coal_mine", SpriteSize, canvas => MineShaft(canvas, new Color(58, 56, 60)));
        Add(device, "building.copper_mine", SpriteSize, canvas => MineShaft(canvas, new Color(178, 108, 62)));
        Add(device, "building.silicon_mine", SpriteSize, canvas => MineShaft(canvas, new Color(150, 160, 178)));
        Add(device, "building.smeltery", SpriteSize, canvas => Furnace(canvas, new Color(196, 118, 62)));
        Add(device, "building.blast_furnace", SpriteSize, canvas => Furnace(canvas, new Color(120, 104, 100)));
        Add(device, "building.bronze_smith", SpriteSize, canvas => Smithy(canvas, new Color(196, 130, 70)));
        Add(device, "building.iron_forge", SpriteSize, canvas => Smithy(canvas, new Color(130, 132, 140)));
        Add(device, "building.steel_mill", SpriteSize, SteelMill);

        // Průmysl a energie.
        Add(device, "building.factory", SpriteSize, Factory);
        Add(device, "building.machine_shop", SpriteSize, MachineShop);
        Add(device, "building.coal_power_plant", SpriteSize, PowerPlant);
        Add(device, "building.solar_array", SpriteSize, SolarArray);
        Add(device, "building.fusion_plant", SpriteSize, FusionPlant);
        Add(device, "building.electronics_fab", SpriteSize, canvas => TechPlant(canvas, new Color(86, 176, 150)));
        Add(device, "building.computer_plant", SpriteSize, canvas => TechPlant(canvas, new Color(96, 148, 200)));
        Add(device, "building.nano_forge", SpriteSize, canvas => TechPlant(canvas, new Color(168, 122, 208)));
        Add(device, "building.robotics_lab", SpriteSize, RoboticsLab);
        Add(device, "building.hydroponics", SpriteSize, Hydroponics);

        // Bydlení pozdních ér.
        // Vysoké domy se kreslí na vyšší plátno, protože přerůstají svůj
        // půdorys. Poměr stran sedí na cíl: 1 dlaždice široký, 2 vysoký
        // u bytovky, 2×4 u výškové budovy.
        AddTall(device, "building.apartment", 16, 32, canvas => TallTower(canvas, new Color(170, 156, 142), floors: 6));
        AddTall(device, "building.high_rise", 32, 64, canvas => TallTower(canvas, new Color(140, 152, 168), floors: 11));
        Add(device, "building.arcology", BigSpriteSize, Arcology);

        // Sloučené bloky (2×2 z bloku čtyř stejných budov) — vyšší a širší silueta,
        // aby se na mapě daly rozeznat od jednotlivých domů na první pohled.
        Add(device, "agent.boat", SpriteSize, Boat);

        // Letouny (bod 42). ID musí sedět s 'aircraft' v data/vehicles.json —
        // AirTrafficSystem si sprite hledá pod "agent.<id>".
        Add(device, "agent.balloon", SpriteSize, Balloon);
        Add(device, "agent.airship", SpriteSize, Airship);
        Add(device, "agent.biplane", SpriteSize, Biplane);
        Add(device, "agent.airliner", SpriteSize, Airliner);
        Add(device, "agent.shuttle", SpriteSize, Shuttle);
        Add(device, "agent.caravan", SpriteSize, Caravan);
        Add(device, "building.manor", SpriteSize, canvas => BigHouse(canvas, new Color(199, 122, 68), 2));
        Add(device, "building.townhouses", SpriteSize, canvas => BigHouse(canvas, new Color(212, 137, 74), 3));
        Add(device, "building.terrace_row", SpriteSize, canvas => BigHouse(canvas, new Color(179, 106, 70), 4));
        AddTall(device, "building.housing_block", 32, 48, canvas => TallTower(canvas, new Color(155, 90, 64), floors: 8));
        Add(device, "building.timber_yard", SpriteSize, TimberYard);
        Add(device, "building.great_quarry", SpriteSize, GreatQuarry);

        // Zeleň a odpočinek.
        Add(device, "building.park", SpriteSize, canvas => Greenery(canvas, trees: 2));
        Add(device, "building.city_park", SpriteSize, canvas => Greenery(canvas, trees: 4));
        Add(device, "building.botanical_garden", SpriteSize, BotanicalGarden);
        Add(device, "building.fountain_square", SpriteSize, FountainSquare);

        // Náprava krajiny — světlé, „čisté" tvary, ať se na mapě odliší od průmyslu,
        // který zamořil okolí.
        Add(device, "building.air_scrubber", SpriteSize, AirScrubber);
        Add(device, "building.water_treatment", SpriteSize, WaterTreatment);
        Add(device, "building.soil_remediation", SpriteSize, SoilRemediation);
        Add(device, "building.decontamination_yard", SpriteSize, DecontaminationYard);

        // Po meteoritu: co se z kráteru dá vytěžit a co se z toho dá postavit.
        Add(device, "building.uranium_mine", SpriteSize, UraniumMine);
        Add(device, "building.nuclear_plant", BigSpriteSize, NuclearPlant);

        // Monumenty — každý má být poznat podle obrysu, ne podle barvy.
        Add(device, "building.standing_stones", SpriteSize, StandingStones);
        Add(device, "building.obelisk", SpriteSize, Obelisk);
        Add(device, "building.great_statue", SpriteSize, GreatStatue);
        Add(device, "building.statue_mason", SpriteSize, StatueMason);
        Add(device, "building.statue_scholar", SpriteSize, StatueScholar);
        Add(device, "building.statue_agronomist", SpriteSize, StatueAgronomist);
        Add(device, "building.statue_navigator", SpriteSize, StatueNavigator);
        Add(device, "building.carillon", SpriteSize, CarillonTower);
        Add(device, "building.grain_field", SpriteSize, GrainField);
        Add(device, "building.grist_mill", SpriteSize, GristMill);
        Add(device, "building.bakery", SpriteSize, Bakery);
        Add(device, "building.log_flume", SpriteSize, LogFlume);
        Add(device, "building.log_boom", SpriteSize, LogBoom);
        Add(device, "fx.log", SpriteSize, FxLog);
        Add(device, "building.triumphal_arch", SpriteSize, TriumphalArch);
        Add(device, "building.clock_tower", SpriteSize, ClockTower);
        Add(device, "building.great_pit", BigSpriteSize, GreatPit);
        Add(device, "building.grand_library", SpriteSize, GrandLibrary);
        Add(device, "building.cathedral", BigSpriteSize, Cathedral);
        Add(device, "building.observatory", SpriteSize, Observatory);

        // Voda a doprava.
        Add(device, "building.harbor", SpriteSize, Harbor);
        Add(device, "building.fishery", SpriteSize, Fishery);
        Add(device, "building.deep_sea_port", SpriteSize, DeepSeaPort);
        Add(device, "building.airfield", BigSpriteSize, canvas => Airfield(canvas, big: false));
        Add(device, "building.airport", BigSpriteSize, canvas => Airfield(canvas, big: true));
        Add(device, "building.spaceport", MegaSpriteSize, Spaceport);

        // Podmoří. Všechny stojí na dně, takže mají společný rys: nekreslí se
        // jim střecha proti nebi, ale silueta proti vodě — světlejší obrys
        // a nahoře bublina, aby bylo na první pohled poznat, že je to pod
        // hladinou, a ne dům, co se topí.
        Add(device, "building.kelp_farm", SpriteSize, KelpFarm);
        Add(device, "building.fish_pen", SpriteSize, FishPen);
        Add(device, "building.nodule_harvester", SpriteSize, NoduleHarvester);
        Add(device, "building.vent_generator", SpriteSize, VentGenerator);
        Add(device, "building.deep_smelter", SpriteSize, DeepSmelter);
        Add(device, "building.sea_dome", SpriteSize, SeaDome);

        // Orbita. Planeta je větší (kreslí se přes půl obrazovky), družice
        // naopak drobné — na dráze jsou to tečky s panely.
        Add(device, "orbit.planet", PlanetSize, Planet);
        Add(device, "orbit.solar_mirror", SpriteSize, SolarMirror);
        Add(device, "orbit.weather_watch", SpriteSize, WeatherWatch);
        Add(device, "orbit.comm_array", SpriteSize, CommArray);
        Add(device, "orbit.survey_eye", SpriteSize, SurveyEye);
        Add(device, "orbit.orbital_depot", SpriteSize, OrbitalDepot);

        // Obrana (volitelný režim). Věže jsou budovy, útočníci agenti — proto
        // jsou menší a kreslí se v měřítku chodců, ne domů.
        Add(device, "building.watchtower", SpriteSize, canvas => Tower(canvas, tall: false));
        Add(device, "building.bastion", SpriteSize, canvas => Tower(canvas, tall: true));
        Add(device, "attacker.raider", 14, canvas => Raider(canvas, new Color(168, 74, 62)));
        Add(device, "attacker.brute", 18, canvas => Brute(canvas));
        Add(device, "attacker.skirmisher", 12, canvas => Raider(canvas, new Color(196, 138, 62)));

        // Fáze stavby. Obecné schválně: div se od divu v základech neliší
        // a kreslit tři vlastní sprity ke každému by byla práce navíc bez
        // rozdílu na obrazovce.
        Add(device, "stage.foundation", SpriteSize, Foundation);
        Add(device, "stage.frame", SpriteSize, Framework);

        // Megastavby.
        Add(device, "building.megacity_spire", MegaSpriteSize, MegacitySpire);
        Add(device, "building.grand_exchange", MegaSpriteSize, GrandExchange);
        Add(device, "building.orbital_ring", MegaSpriteSize, OrbitalRing);
        Add(device, "building.world_forge", MegaSpriteSize, WorldForge);
        Add(device, "building.particle_accelerator", MegaSpriteSize, ParticleAccelerator);
        Add(device, "building.fusion_beacon", MegaSpriteSize, FusionBeacon);

        // Agenti (živý svět).
        Add(device, "agent.person", 12, Person);
        AddTall(device, "agent.cart", 18, 16, Cart);
        AddTall(device, "agent.fisherman", 12, 15, Fisherman);

        // Zvěř. Kresby jsou ve vlastním souboru (FaunaSprites): je jich
        // osmačtyřicet a jsou stavěné na archetypech, takže do knihovny patří
        // jako hotový seznam, ne jako dalších osmačtyřicet volání Add.
        foreach (var critter in FaunaSprites.For(fauna))
        {
            AddTall(device, critter.Id, critter.Width, critter.Height, critter.Draw);
        }

        // Vozidla na silnicích, shora. Rozměry plátna kopírují data
        // (délka × šířka), takže se sprite kreslí 1:1 a neroztahuje se.
        // Kreslí se čelem doprava; směr jízdy řeší otočení při kreslení.
        AddTall(device, "vehicle.handcart", 5, 3, VehicleHandcart);
        AddTall(device, "vehicle.ox_wagon", 8, 4, VehicleOxWagon);
        AddTall(device, "vehicle.horse_cart", 7, 4, VehicleHorseCart);
        AddTall(device, "vehicle.steam_lorry", 10, 5, VehicleSteamLorry);
        AddTall(device, "vehicle.delivery_truck", 11, 5, VehicleDeliveryTruck);
        AddTall(device, "vehicle.city_bus", 14, 6, VehicleCityBus);
        AddTall(device, "vehicle.hover_pod", 8, 5, VehicleHoverPod);

        // Efekty: měkký kontaktní stín pod objekty (ať „sedí" na terénu).
        Add(device, "fx.shadow", SpriteSize, Shadow);
        Add(device, "fx.bubble", SpriteSize, Bubble);   // sběrná bublina nad budovou
        Add(device, "fx.golden", SpriteSize, Golden);   // zlatý spawn (klikni!)

        // Průvodce prvními minutami: táborák na místě startu, šipka a kroužek
        // nad tím, na co má hráč kliknout.
        Add(device, "fx.campfire", SpriteSize, Campfire);
        Add(device, "fx.arrow", SpriteSize, GuideArrow);
        Add(device, "fx.ring", SpriteSize, GuideRing);

        AddLooks(device, buildings ?? Array.Empty<BuildingDef>());
        AddGateStages(device, buildings ?? Array.Empty<BuildingDef>());
    }

    /// <summary>
    /// Mezifáze Hvězdné brány: prstenec bez světla („stage.gate_ring"), pak
    /// prstenec s výztuhami („stage.gate_struts"). Kreslí je týž malíř jako
    /// hotovou bránu, jen bez svítících prvků — brána tak roste do sebe sama,
    /// ne z obecného lešení do cizího obrázku. Bez brány v datech se nekreslí.
    /// </summary>
    private void AddGateStages(GraphicsDevice device, IReadOnlyList<BuildingDef> buildings)
    {
        var gate = buildings.FirstOrDefault(b => b.Id == "star_gate");
        if (gate?.Look is not { } look)
        {
            return;
        }

        var (width, height) = LookCanvasSize(gate);
        var dark = look with { Glow = look.Wall, Features = Array.Empty<string>() };
        AddTall(device, "stage.gate_ring", width, height, canvas => LookPainter.Paint(canvas, dark));
        var struts = look with { Glow = look.Wall, Features = new[] { "rings" } };
        AddTall(device, "stage.gate_struts", width, height, canvas => LookPainter.Paint(canvas, struts));
    }

    /// <summary>
    /// Budovy se vzhledem popsaným daty (<see cref="BuildingDef.Look"/>) dostanou
    /// sprite od <see cref="LookPainter"/>. Ručně kreslený model má přednost —
    /// vzhled z dat je pro budovy, které žádný nemají.
    /// </summary>
    private void AddLooks(GraphicsDevice device, IReadOnlyList<BuildingDef> buildings)
    {
        foreach (var def in buildings)
        {
            string id = $"building.{def.Id}";
            if (def.Look is not { } look || _sprites.ContainsKey(id))
            {
                continue;
            }

            var (width, height) = LookCanvasSize(def);
            AddTall(device, id, width, height, canvas => LookPainter.Paint(canvas, look));
        }
    }

    /// <summary>
    /// Doplní sprity obsahu jiného světa (svety-design.md 5.2): budovy kolonie
    /// kreslí <see cref="LookPainter"/> z dat, suroviny bez ruční ikony dostanou
    /// obecnou ikonu v barvě suroviny. Co už v knihovně je, se nepřekresluje —
    /// volá se při každém vstupu na svět a podruhé nestojí nic.
    /// </summary>
    public void EnsureContent(GameContent content)
    {
        AddLooks(_device, content.Buildings.All);
        foreach (var resource in content.Resources.All)
        {
            string id = $"icon.{resource.Id}";
            if (_sprites.ContainsKey(id))
            {
                continue;
            }

            var color = new Color(resource.MapColor.R, resource.MapColor.G, resource.MapColor.B);
            Add(_device, id, IconSize, canvas => GenericResourceIcon(canvas, color));
        }
    }

    /// <summary>
    /// Ikony planet galaxie (<c>planet.&lt;id&gt;</c>) pro přepínač světů v HUD
    /// a kartu světa. Kreslí se z barev planety v datech — skutečný povrch
    /// z mapy peče až obrazovka galaxie.
    /// </summary>
    public void EnsurePlanets(WorldCatalog galaxy)
    {
        foreach (var world in galaxy.Worlds)
        {
            string id = $"planet.{world.Id}";
            if (_sprites.ContainsKey(id))
            {
                continue;
            }

            var look = world.Planet;
            Add(_device, id, IconSize, canvas => PlanetIcon(canvas, look));
        }
    }

    /// <summary>Obecná ikona suroviny: hromádka v její barvě s odleskem.</summary>
    private static void GenericResourceIcon(PixelCanvas c, Color color)
    {
        var dark = new Color((int)(color.R * 0.6f), (int)(color.G * 0.6f), (int)(color.B * 0.6f));
        c.FillCircle(8f, 15f, 5.5f, dark);
        c.FillCircle(16f, 15f, 5.5f, dark);
        c.FillCircle(12f, 10f, 5.5f, color);
        c.FillCircle(8f, 14f, 4.5f, color);
        c.FillCircle(16f, 14f, 4.5f, color);
        c.FillCircle(10.5f, 8.5f, 1.6f, Color.Lerp(color, Color.White, 0.6f));
    }

    /// <summary>Malá planeta: kotouč, stín na noční straně, pásy/čepičky/prstenec podle dat.</summary>
    private static void PlanetIcon(PixelCanvas c, PlanetLook look)
    {
        var surface = new Color(look.Surface.R, look.Surface.G, look.Surface.B);
        var accent = new Color(look.Accent.R, look.Accent.G, look.Accent.B);
        const float cx = 12f;
        const float cy = 12f;
        const float r = 8.5f;
        for (int y = 0; y < c.Height; y++)
        {
            for (int x = 0; x < c.Width; x++)
            {
                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;
                if (dx * dx + dy * dy > r * r)
                {
                    continue;
                }

                var color = surface;
                if (look.Bands && ((int)(dy + r) / 3) % 2 == 1)
                {
                    color = accent;
                }
                else if (!look.Bands && ((x * 7 + y * 13) % 11) < 3)
                {
                    color = accent; // skvrny moře a pevniny
                }

                if (look.IceCaps && Math.Abs(dy) > r * 0.72f)
                {
                    color = Color.White;
                }

                float light = Math.Clamp(0.55f - (dx + dy) / (r * 2.4f), 0.25f, 1f); // světlo zleva shora
                c.Blend(x, y, new Color((int)(color.R * light), (int)(color.G * light), (int)(color.B * light)));
            }
        }

        if (look.Ring)
        {
            for (int x = 1; x < 23; x++)
            {
                int y = (int)(cy + (x - cx) * 0.18f);
                c.Blend(x, y, new Color(220, 210, 190) * 0.8f);
            }
        }
    }

    /// <summary>
    /// Plátno pro vzhled z dat: velikost podle půdorysu (32 / 64 / 96 px jako
    /// ruční modely) a vysoké budovy vyšší o svou přerůstající výšku — ať mají
    /// pixely čtvercové (viz <see cref="AddTall"/>).
    /// </summary>
    public static (int Width, int Height) LookCanvasSize(BuildingDef def)
    {
        int footprint = Math.Max(def.FootprintWidth, def.FootprintHeight);
        int width = footprint >= 5 ? MegaSpriteSize : footprint >= 2 ? BigSpriteSize : SpriteSize;
        int height = width * (def.FootprintHeight + def.VisualHeight) / Math.Max(1, def.FootprintHeight);
        return (width, height);
    }

    /// <summary>Sprite podle ID, nebo <c>null</c>, když neexistuje.</summary>
    public Texture2D? Get(string id) => _sprites.GetValueOrDefault(id);

    /// <summary>
    /// Bílá silueta spritu — tentýž tvar, ale v barvě, kterou si volající
    /// určí tintem. Vrací <c>null</c>, když sprite neexistuje.
    /// </summary>
    public Texture2D? Mask(string id)
    {
        if (_masks.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var source = Get(id);
        if (source is null)
        {
            return null;
        }

        var pixels = new Color[source.Width * source.Height];
        source.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            // Bílá s původní průhledností. Sprity jsou přednásobené alfou,
            // takže i bílá musí být předem ztlumená na svou alfu — jinak by
            // okraje svítily přes svůj vlastní tvar.
            byte alpha = pixels[i].A;
            pixels[i] = new Color(alpha, alpha, alpha, alpha);
        }

        var mask = new Texture2D(_device, source.Width, source.Height);
        mask.SetData(pixels);
        _masks[id] = mask;
        return mask;
    }

    public void Dispose()
    {
        foreach (var mask in _masks.Values)
        {
            mask.Dispose();
        }

        _masks.Clear();

        foreach (var texture in _sprites.Values)
        {
            texture.Dispose();
        }

        _sprites.Clear();
    }

    /// <summary>
    /// O kolik ztmavne obrys kolem siluety budov a stromů.
    ///
    /// <para>Čtvrtina stačí: silnější lem už vypadá jako komiksová linka
    /// a v husté zástavbě se ze střech stane mřížka. Slabší a splyne s běžným
    /// stínováním, takže by se objekt od pozadí neodlepil — což je celý
    /// důvod, proč obrys je.</para>
    /// </summary>
    internal const float OutlineStrength = 0.26f;

    /// <summary>
    /// Které předpony obrys dostanou.
    ///
    /// <para>Jen věci, které na terénu <b>stojí</b>. Ikonám v HUD by lem jen
    /// ubral čitelnost (leží na panelu, ne na trávě), a u drobností na zemi
    /// by z trsu trávy udělal černou tečku — ta je tři pixely široká, takže
    /// by byl obrys celý trs.</para>
    /// </summary>
    private static readonly string[] OutlinedPrefixes = { "building.", "deco.", "attacker.", "landmark." };

    /// <summary>
    /// Dostane každý hotový sprite (po obrysu a srovnání na paletu) — jen pro
    /// <c>--dump-sprites</c>, kterým se ověřuje, že přenesená kresba v Unity
    /// (<c>CivDle.Art</c>) maluje bit po bitu totéž (docs/unity/04-roadmapa.md, F1).
    /// </summary>
    internal static Action<string, PixelCanvas>? Recorder { get; set; }

    private void Add(GraphicsDevice device, string id, int size, Action<PixelCanvas> draw) =>
        AddTall(device, id, size, size, draw);

    /// <summary>
    /// Sprite na <b>nečtvercovém</b> plátně.
    ///
    /// <para>Vysoké budovy přerůstají svůj půdorys nahoru (viz
    /// <c>BuildingDef.VisualHeight</c>), takže se kreslí do vyššího obdélníku,
    /// než jaký zabírají na zemi. Čtvercový sprite natažený do takového
    /// obdélníku by měl obdélníkové pixely — a to je na pixel artu vidět
    /// okamžitě. Plátno proto musí mít tentýž poměr stran jako cíl.</para>
    /// </summary>
    /// <summary>
    /// Okna každého spritu v jeho vlastních souřadnicích. Noční osvětlení z nich
    /// čte, kde se má rozsvítit — viz <see cref="PixelCanvas.Window"/>.
    /// </summary>
    private readonly Dictionary<string, IReadOnlyList<Rectangle>> _windows = new(StringComparer.Ordinal);

    /// <summary>
    /// Sprity, které leží na zemi místo aby z ní trčely (pole, plochy).
    /// Sníh na ně nepadá — viz <see cref="PixelCanvas.IsFlat"/>.
    /// </summary>
    private readonly HashSet<string> _flat = new(StringComparer.Ordinal);

    /// <summary>Leží tenhle sprite na zemi? Pak na něj nepatří sněhová čepice.</summary>
    public bool IsFlat(string id) => _flat.Contains(id);

    /// <summary>Okna spritu, nebo prázdný seznam, když žádná nekreslí.</summary>
    public IReadOnlyList<Rectangle> Windows(string id) =>
        _windows.TryGetValue(id, out var list) ? list : Array.Empty<Rectangle>();

    private void AddTall(GraphicsDevice device, string id, int width, int height, Action<PixelCanvas> draw)
    {
        var canvas = new PixelCanvas(width, height);
        draw(canvas);
        if (canvas.Windows.Count > 0)
        {
            _windows[id] = canvas.Windows;
        }

        if (canvas.IsFlat)
        {
            _flat.Add(id);
        }


        // Obrys se zapeče do obrázku, ne kreslí za běhu: obtáhnout siluetu
        // čtyřmi kresbami navíc by v husté zástavbě bylo cítit, takhle to
        // nestojí nic. Malé drobnosti se vynechají — viz OutlinedPrefixes.
        if (Math.Max(width, height) >= OutlineMinSize
            && OutlinedPrefixes.Any(prefix => id.StartsWith(prefix, StringComparison.Ordinal)))
        {
            canvas.Outline(OutlineStrength);
        }

        // Jediné místo, kde se srovnává paleta. Sprity se kreslí dál po svém;
        // tenhle jeden řádek zajistí, že se všechny trefí do téhož nádechu —
        // i ty, které někdo přidá zítra a na paletu vůbec nepomyslí.
        canvas.SnapToPalette();
        Recorder?.Invoke(id, canvas);
        _sprites[id] = canvas.ToTexture(device);
    }

    /// <summary>
    /// Pod tuhle velikost se neobtahuje. Na šestnácti pixelech je lem kolem
    /// dokola šestina plochy a z kresby zbyde tmavý obrys s náplní.
    /// </summary>
    private const int OutlineMinSize = 24;

    /// <summary>
    /// Načte sprity z modů: <c>mods/&lt;mod&gt;/sprites/&lt;id&gt;.png</c> se
    /// zaregistruje jako <c>building.&lt;id&gt;</c> a přebije procedurální model.
    ///
    /// <para>Bez tohohle by tvůrce obsahu uměl budově nakreslit obrázek, který
    /// se ve hře nikdy neukáže — a přesně to je ta nejhorší varianta: hráč
    /// kreslí a nic se nestane.</para>
    ///
    /// <para>Vadný soubor se přeskočí. Mod je cizí obsah; pokažený obrázek
    /// nesmí shodit start hry.</para>
    /// </summary>
    public void LoadModSprites(GraphicsDevice device, string modsDirectory)
    {
        if (!Directory.Exists(modsDirectory))
        {
            return;
        }

        foreach (string mod in Directory.GetDirectories(modsDirectory))
        {
            string spritesDirectory = Path.Combine(mod, "sprites");
            if (!Directory.Exists(spritesDirectory))
            {
                continue;
            }

            foreach (string file in Directory.GetFiles(spritesDirectory, "*.png"))
            {
                try
                {
                    using var stream = File.OpenRead(file);
                    var texture = Texture2D.FromStream(device, stream);
                    string id = Path.GetFileNameWithoutExtension(file);
                    if (_sprites.Remove(id, out var replacedPlain))
                    {
                        replacedPlain.Dispose();
                    }

                    if (_sprites.Remove($"building.{id}", out var replaced))
                    {
                        replaced.Dispose();
                    }

                    _sprites[$"building.{id}"] = texture;
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
                {
                    // Pokažený obrázek v modu = budova se nakreslí čtverečkem.
                }
            }
        }
    }

    /// <summary>Sběrná bublina: světlý poloprůhledný puchýř s odleskem (nese ikonu suroviny).</summary>
    private static void Bubble(PixelCanvas canvas)
    {
        float cx = canvas.Width * 0.5f, cy = canvas.Height * 0.5f;
        canvas.FillCircle(cx, cy, canvas.Width * 0.44f, new Color(150, 205, 255, 150));
        canvas.FillCircle(cx, cy, canvas.Width * 0.36f, new Color(225, 242, 255, 170));
        canvas.FillCircle(cx - canvas.Width * 0.12f, cy - canvas.Height * 0.12f, canvas.Width * 0.09f, new Color(255, 255, 255, 220));
    }

    /// <summary>Zlatý spawn: zářivý kosočtverec se třpytem — „klikni na mě".</summary>
    private static void Golden(PixelCanvas canvas)
    {
        float cx = canvas.Width * 0.5f, cy = canvas.Height * 0.5f, r = canvas.Width * 0.4f;
        var gold = new Color(255, 208, 84);
        canvas.FillCircle(cx, cy, r * 1.15f, new Color(255, 235, 150, 110)); // záře
        canvas.FillTriangle(cx, cy - r, cx - r * 0.68f, cy, cx + r * 0.68f, cy, gold);
        canvas.FillTriangle(cx, cy + r, cx - r * 0.68f, cy, cx + r * 0.68f, cy, gold);
        canvas.FillCircle(cx - r * 0.18f, cy - r * 0.18f, r * 0.13f, Color.White);
    }

    /// <summary>Táborák: kruh kamenů, zkřížená polena a plamen — „tady začíná tvoje město".</summary>
    private static void Campfire(PixelCanvas canvas)
    {
        float cx = canvas.Width * 0.5f, cy = canvas.Height * 0.62f, r = canvas.Width * 0.3f;
        var stone = new Color(128, 124, 116);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8f;
            canvas.FillCircle(cx + MathF.Cos(angle) * r, cy + MathF.Sin(angle) * r * 0.55f, canvas.Width * 0.06f, stone);
        }

        var log = new Color(110, 72, 40);
        canvas.FillRect((int)(cx - r * 0.8f), (int)(cy - 1), (int)(r * 1.6f), 3, log);
        canvas.FillRect((int)(cx - 1), (int)(cy - r * 0.45f), 3, (int)(r * 0.9f), log);

        // Plamen: tři vrstvy od rudé po žlutou, ať je vidět i zdálky.
        canvas.FillTriangle(cx, cy - r * 1.35f, cx - r * 0.55f, cy, cx + r * 0.55f, cy, new Color(214, 84, 36));
        canvas.FillTriangle(cx, cy - r * 1.05f, cx - r * 0.36f, cy, cx + r * 0.36f, cy, new Color(246, 150, 48));
        canvas.FillTriangle(cx, cy - r * 0.7f, cx - r * 0.18f, cy, cx + r * 0.18f, cy, new Color(255, 226, 120));
    }

    /// <summary>Šipka dolů s tmavým okrajem — čitelná na trávě, v lese i na sněhu.</summary>
    private static void GuideArrow(PixelCanvas canvas)
    {
        float cx = canvas.Width * 0.5f;
        float w = canvas.Width, h = canvas.Height;
        var outline = new Color(40, 28, 12);
        var fill = new Color(255, 214, 90);
        canvas.FillRect((int)(cx - w * 0.14f), (int)(h * 0.04f), (int)(w * 0.28f), (int)(h * 0.5f), outline);
        canvas.FillTriangle(cx, h * 0.98f, cx - w * 0.44f, h * 0.46f, cx + w * 0.44f, h * 0.46f, outline);
        canvas.FillRect((int)(cx - w * 0.08f), (int)(h * 0.08f), (int)(w * 0.16f), (int)(h * 0.44f), fill);
        canvas.FillTriangle(cx, h * 0.88f, cx - w * 0.33f, h * 0.51f, cx + w * 0.33f, h * 0.51f, fill);
    }

    /// <summary>Tenký světlý kroužek — kreslí se pulzující kolem cíle.</summary>
    private static void GuideRing(PixelCanvas canvas)
    {
        float cx = canvas.Width * 0.5f, cy = canvas.Height * 0.5f;
        float outer = canvas.Width * 0.48f, inner = canvas.Width * 0.38f;
        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d <= outer && d >= inner)
                {
                    canvas.Blend(x, y, new Color(255, 236, 160, 230));
                }
            }
        }
    }

    /// <summary>Měkký kruhový stín (černá s radiálním doběhem alfy) — kreslí se zploštělý pod objekt.</summary>
    private static void Shadow(PixelCanvas canvas)
    {
        float cx = canvas.Width * 0.5f, cy = canvas.Height * 0.5f;
        float radius = canvas.Width * 0.5f;
        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                float dx = (x + 0.5f - cx) / radius, dy = (y + 0.5f - cy) / radius;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < 1f)
                {
                    float a = 1f - d;
                    canvas.Blend(x, y, new Color(0, 0, 0, (int)(a * a * 150f)));
                }
            }
        }
    }

    // ----- ikony surovin (24×24) -----

    private static void WoodIcon(PixelCanvas c)
    {
        // Tři naskládané klády s letokruhy.
        var bark = new Color(120, 78, 44);
        var inner = new Color(197, 150, 96);
        for (int i = 0; i < 3; i++)
        {
            int y = 5 + i * 6;
            c.FillRect(3, y, 18, 5, bark);
            c.FillCircle(5f, y + 2.5f, 1.8f, inner);
            c.FillCircle(19f, y + 2.5f, 1.8f, inner);
        }
    }

    private static void PlanksIcon(PixelCanvas c)
    {
        var board = new Color(206, 170, 108);
        var edge = new Color(150, 116, 66);
        for (int i = 0; i < 4; i++)
        {
            int y = 4 + i * 4;
            c.FillRect(3, y, 18, 3, board);
            c.FillRect(3, y + 2, 18, 1, edge);
        }
    }

    private static void StoneIcon(PixelCanvas c)
    {
        c.FillCircle(9f, 14f, 6f, new Color(140, 143, 150));
        c.FillCircle(16f, 11f, 5f, new Color(165, 168, 175));
        c.FillCircle(13f, 16f, 4f, new Color(120, 123, 130));
    }

    private static void FoodIcon(PixelCanvas c)
    {
        // Jablko + lístek.
        c.FillCircle(12f, 14f, 7f, new Color(206, 74, 62));
        c.FillCircle(9f, 12f, 2.5f, new Color(236, 120, 108));
        c.FillRect(11, 4, 2, 4, new Color(120, 78, 44));
        c.FillCircle(15f, 6f, 2.5f, new Color(90, 168, 74));
    }

    private static void ToolsIcon(PixelCanvas c)
    {
        // Zkřížené kladivo a klíč.
        c.FillRect(6, 5, 3, 14, new Color(120, 92, 56));   // topůrko kladiva
        c.FillRect(4, 4, 8, 4, new Color(150, 153, 160));  // hlava kladiva
        c.FillRect(15, 5, 3, 14, new Color(150, 153, 160)); // klíč
        c.FillCircle(16.5f, 5.5f, 3f, new Color(180, 183, 190));
        c.FillCircle(16.5f, 5.5f, 1.4f, new Color(90, 92, 98));
    }

    // ----- těžitelné objekty (32×32, kotva dole uprostřed) -----

    /// <summary>
    /// Plátno drobností na zemi. Malé schválně — trs trávy je na dlaždici
    /// velký šest až deset pixelů a na větším plátně by se jen zmenšil do kaše.
    /// </summary>
    public const int PropSpriteSize = 16;

    /// <summary>
    /// Barva stínu pod drobností. Jedna pro všechny: díky ní sedí na zemi
    /// a nevypadá jako nálepka.
    /// </summary>
    private static readonly Color PropShadow = new(0, 0, 0, 70);

    /// <summary>
    /// Trs korálu: tři větvičky různé výšky a barvy.
    ///
    /// <para>Korálový útes měl hustotu dekorací 0,2 — tedy nejvyšší ze všech
    /// biomů — a skládal se z barevných teček o jednom až dvou pixelech.
    /// Z nejbarevnějšího místa mapy byl šum. Barvy zůstávají z dat (tinting),
    /// tvar přidává tenhle sprite.</para>
    /// </summary>
    private static void DecoCoral(PixelCanvas c)
    {
        c.FillRect(3, 13, 10, 2, PropShadow);

        // Větvený tvar. Jednolitý hrbol by byl kámen, ne korál — korál se pozná
        // podle toho, že se rozvětvuje.
        c.FillRect(6, 6, 2, 8, new Color(228, 116, 106));
        c.FillRect(4, 9, 2, 5, new Color(240, 182, 92));
        c.FillRect(9, 8, 2, 6, new Color(127, 214, 196));
        c.FillRect(6, 4, 2, 2, new Color(240, 170, 160));
        c.Blend(5, 8, new Color(248, 206, 130));
        c.Blend(10, 7, new Color(168, 232, 218));
        c.Blend(8, 10, new Color(199, 123, 208));
    }

    /// <summary>
    /// Kra: plochá deska ledu s nasvícenou hranou a stínem ve vodě.
    ///
    /// <para>Leží na hladině, takže nemá výšku — na rozdíl od trsu trávy je
    /// široká a nízká. Stín je modrý, ne šedý: pod krou je voda.</para>
    /// </summary>
    private static void DecoIceFloe(PixelCanvas c)
    {
        var ice = new Color(226, 238, 246);
        var lit = new Color(248, 252, 255);
        var wet = new Color(150, 186, 208);

        c.FillRect(2, 12, 12, 2, new Color(40, 80, 110, 70)); // stín ve vodě

        c.FillRect(2, 9, 12, 4, ice);
        c.FillRect(3, 8, 9, 1, ice);
        c.FillRect(3, 8, 8, 1, lit);                          // horní hrana do světla
        c.FillRect(2, 12, 12, 1, wet);                        // omytý okraj u vody
        c.Blend(13, 9, wet);
        c.Blend(2, 8, wet);
    }

    /// <summary>Trs trávy: tři stébla různé výšky a stín u paty.</summary>
    private static void DecoTuft(PixelCanvas c)
    {
        c.FillRect(4, 13, 8, 2, PropShadow);
        c.FillRect(7, 5, 2, 9, new Color(96, 138, 62));
        c.FillRect(4, 7, 2, 7, new Color(114, 158, 74));
        c.FillRect(10, 8, 2, 6, new Color(82, 122, 54));
        c.FillRect(7, 4, 2, 2, new Color(140, 178, 92)); // světlá špička
    }

    /// <summary>Kapradí: vějíř listů z jednoho kořene.</summary>
    private static void DecoFern(PixelCanvas c)
    {
        c.FillRect(4, 13, 8, 2, PropShadow);
        c.FillTriangle(8f, 14f, 2f, 6f, 5f, 5f, new Color(64, 108, 56));
        c.FillTriangle(8f, 14f, 14f, 6f, 11f, 5f, new Color(74, 122, 62));
        c.FillTriangle(8f, 14f, 6f, 2f, 10f, 2f, new Color(88, 138, 70));
    }

    /// <summary>Kvítí: pár stébel a na nich barevné hlavičky.</summary>
    private static void DecoFlowers(PixelCanvas c)
    {
        c.FillRect(4, 13, 8, 2, PropShadow);
        c.FillRect(5, 7, 1, 7, new Color(88, 126, 58));
        c.FillRect(9, 6, 1, 8, new Color(88, 126, 58));
        c.FillRect(12, 9, 1, 5, new Color(88, 126, 58));
        c.FillCircle(5.5f, 6f, 2f, new Color(228, 214, 96));
        c.FillCircle(9.5f, 5f, 2.2f, new Color(216, 112, 112));
        c.FillCircle(12.5f, 8.5f, 1.6f, new Color(232, 232, 238));
    }

    /// <summary>Oblázky: pár malých kamenů s osvětlenou horní hranou.</summary>
    private static void DecoPebbles(PixelCanvas c)
    {
        c.FillRect(2, 12, 12, 2, PropShadow);
        Pebble(c, 4f, 10f, 3f);
        Pebble(c, 10f, 11f, 2.4f);
        Pebble(c, 7.5f, 8f, 2f);
    }

    /// <summary>
    /// Balvan: fasetovaný, ne kulatý.
    ///
    /// <para>Kámen má plochy a hrany. Kulatý blob vypadá jako guma — teprve
    /// zřetelná osvětlená a stinná plocha z toho udělá skálu.</para>
    /// </summary>
    private static void DecoBoulder(PixelCanvas c)
    {
        c.FillRect(1, 12, 14, 3, PropShadow);

        // Tělo ze dvou ploch: levá horní ke světlu, pravá dolní od něj.
        c.FillTriangle(2f, 13f, 8f, 2f, 14f, 13f, new Color(118, 121, 128));
        c.FillTriangle(8f, 2f, 14f, 13f, 9f, 13f, new Color(92, 95, 102));
        c.FillTriangle(2f, 13f, 8f, 2f, 6f, 6f, new Color(146, 149, 156));

        // Ostrá hrana nahoře a suť u paty — bez nich kámen visí ve vzduchu.
        c.FillRect(6, 3, 3, 1, new Color(168, 171, 178));
        c.FillRect(2, 13, 3, 2, new Color(104, 106, 112));
        c.FillRect(11, 13, 3, 2, new Color(98, 100, 106));
    }

    /// <summary>Keř: shluk listů s tmavým spodkem.</summary>
    private static void DecoBush(PixelCanvas c)
    {
        c.FillRect(3, 13, 10, 2, PropShadow);
        c.FillCircle(8f, 9f, 5f, new Color(58, 94, 50));
        c.FillCircle(5.5f, 8f, 3.4f, new Color(72, 114, 60));
        c.FillCircle(10.5f, 8.5f, 3f, new Color(50, 84, 46));
        c.FillCircle(7f, 6f, 2.4f, new Color(88, 132, 70)); // přisvícený vrch
    }

    /// <summary>Rákos u vody: vysoká stébla s palicemi.</summary>
    private static void DecoReed(PixelCanvas c)
    {
        c.FillRect(5, 14, 7, 1, PropShadow);
        c.FillRect(6, 3, 1, 12, new Color(106, 130, 70));
        c.FillRect(9, 5, 1, 10, new Color(92, 116, 62));
        c.FillRect(11, 7, 1, 8, new Color(112, 138, 76));
        c.FillRect(5, 2, 3, 3, new Color(122, 88, 52));
        c.FillRect(8, 4, 3, 3, new Color(108, 76, 46));
    }

    /// <summary>Naplavený kámen: plochý, ohlazený, s mokrým okrajem.</summary>
    private static void DecoDriftstone(PixelCanvas c)
    {
        c.FillRect(2, 11, 12, 2, PropShadow);
        c.FillCircle(8f, 9f, 5.5f, new Color(138, 134, 124));
        c.FillCircle(7f, 8f, 4f, new Color(158, 154, 144));
        c.FillCircle(6f, 7f, 2f, new Color(178, 174, 164));
        c.FillRect(3, 11, 10, 1, new Color(112, 110, 104));
    }

    /// <summary>Jeden oblázek: tělo, přisvícený vrch, tmavý spodek.</summary>
    private static void Pebble(PixelCanvas c, float x, float y, float r)
    {
        c.FillCircle(x, y, r, new Color(120, 118, 112));
        c.FillCircle(x - r * 0.3f, y - r * 0.3f, r * 0.6f, new Color(150, 148, 142));
        c.FillCircle(x, y + r * 0.5f, r * 0.5f, new Color(96, 94, 90));
    }

    // ----- stromy (24×24, kotva dole uprostřed) -----

    /// <summary>
    /// Plátno stromu. Větší než u drobností, protože strom je ve výsledku
    /// přes dvě dlaždice a na šestnácti pixelech by se koruna rozpadla na kaši.
    /// </summary>
    public const int TreeSpriteSize = 24;

    /// <summary>
    /// Stín stromu. Tmavší a větší než u drobností: koruna je vysoko nad zemí,
    /// takže vrhá skutečný stín, ne jen kontaktní skvrnu — a právě ten stín
    /// dělá z lesa hmotu místo zelené tapety.
    /// </summary>
    private static readonly Color TreeShadow = new(0, 0, 0, 78);

    /// <summary>Listnatý strom: koruna ze tří laloků, osvětlená zleva shora.</summary>
    private static void DecoBroadleaf(PixelCanvas c)
    {
        c.FillCircle(15f, 20f, 5.5f, TreeShadow); // stín doprava dolů, podle SceneLight
        c.FillRect(11, 13, 3, 9, new Color(84, 60, 40));
        c.FillRect(11, 13, 1, 9, new Color(108, 80, 54)); // osvětlená strana kmene

        var dark = new Color(38, 74, 40);
        var body = new Color(54, 102, 50);
        var lit = new Color(80, 134, 64);

        c.FillCircle(12.5f, 9f, 8f, dark);
        c.FillCircle(11f, 8f, 6.5f, body);
        c.FillCircle(9f, 6f, 4f, lit);
        c.FillCircle(8f, 5f, 2f, new Color(104, 160, 78)); // lesk na vrcholku
    }

    /// <summary>Jehličnan: kužel ve třech patrech, špička výš než koruna listnáče.</summary>
    private static void DecoConifer(PixelCanvas c)
    {
        c.FillCircle(14.5f, 20f, 4.5f, TreeShadow);
        c.FillRect(11, 17, 2, 5, new Color(70, 52, 36));

        var dark = new Color(24, 58, 46);
        var lit = new Color(46, 92, 66);

        // Zdola nahoru, každé patro užší — z toho vznikne kužel.
        c.FillTriangle(3f, 19f, 21f, 19f, 12f, 10f, dark);
        c.FillTriangle(4f, 14f, 20f, 14f, 12f, 5f, dark);
        c.FillTriangle(6f, 9f, 18f, 9f, 12f, 1f, dark);

        // Levý bok ke slunci. Užší trojúhelníky přes tytéž špičky.
        c.FillTriangle(4f, 19f, 12f, 19f, 12f, 10f, lit);
        c.FillTriangle(5f, 14f, 12f, 14f, 12f, 5f, lit);
        c.FillTriangle(7f, 9f, 12f, 9f, 12f, 1f, lit);
    }

    /// <summary>Tropický strom: holý kmen a nahoře vějíř listů.</summary>
    private static void DecoJungleTree(PixelCanvas c)
    {
        c.FillCircle(15f, 21f, 4.5f, TreeShadow);

        // Kmen se mírně naklání — rovná svislice vypadá jako sloup, ne jako strom.
        for (int i = 0; i < 14; i++)
        {
            c.FillRect(11 + i / 7, 8 + i, 2, 1, new Color(92, 74, 50));
        }

        var frond = new Color(32, 108, 52);
        var lit = new Color(58, 148, 74);

        c.FillTriangle(12f, 8f, 1f, 4f, 4f, 9f, frond);
        c.FillTriangle(12f, 8f, 22f, 3f, 21f, 8f, frond);
        c.FillTriangle(12f, 8f, 3f, 13f, 8f, 14f, frond);
        c.FillTriangle(12f, 8f, 20f, 13f, 15f, 14f, frond);
        c.FillTriangle(12f, 8f, 8f, 0f, 14f, 1f, lit);
        c.FillTriangle(12f, 8f, 2f, 5f, 5f, 4f, lit);
        c.FillCircle(12f, 8f, 2f, new Color(74, 56, 38)); // srdce koruny
    }

    /// <summary>Akácie: plochá koruna na holém kmeni, silueta savany.</summary>
    private static void DecoAcacia(PixelCanvas c)
    {
        c.FillCircle(15f, 21f, 5f, TreeShadow);

        c.FillRect(11, 12, 2, 10, new Color(94, 76, 52));
        c.FillRect(8, 12, 3, 1, new Color(94, 76, 52));  // rozvětvení
        c.FillRect(13, 11, 3, 1, new Color(94, 76, 52));

        // Deštník: široký a nízký. To je celý tvar, podle kterého se akácie pozná.
        c.FillRect(2, 8, 20, 4, new Color(72, 96, 46));
        c.FillRect(4, 6, 16, 3, new Color(92, 120, 56));
        c.FillRect(6, 5, 10, 2, new Color(112, 142, 68));
        c.FillRect(2, 11, 20, 1, new Color(52, 70, 34)); // spodek koruny ve stínu
    }

    /// <summary>Mangrove: koruna na chůdových kořenech nad vodou.</summary>
    private static void DecoMangrove(PixelCanvas c)
    {
        c.FillCircle(14f, 21f, 4f, TreeShadow);

        // Kořeny vějířem dolů — podle nich se mangrove pozná od jiného stromu.
        c.FillTriangle(12f, 13f, 5f, 22f, 8f, 22f, new Color(78, 58, 40));
        c.FillTriangle(12f, 13f, 19f, 22f, 16f, 22f, new Color(70, 52, 36));
        c.FillRect(11, 12, 2, 8, new Color(88, 66, 46));

        c.FillCircle(11.5f, 8f, 7f, new Color(34, 76, 44));
        c.FillCircle(10f, 7f, 5f, new Color(48, 100, 54));
        c.FillCircle(8.5f, 5.5f, 2.6f, new Color(70, 128, 66));
    }

    /// <summary>Uschlý strom: holé větve. Do popela a pustiny, kde nic neroste.</summary>
    private static void DecoDeadTree(PixelCanvas c)
    {
        c.FillCircle(14f, 21f, 3.5f, TreeShadow);

        var wood = new Color(110, 100, 88);
        var pale = new Color(140, 130, 118);

        c.FillRect(11, 9, 2, 13, wood);
        c.FillRect(11, 9, 1, 13, pale);
        c.FillTriangle(12f, 12f, 4f, 5f, 6f, 8f, wood);
        c.FillTriangle(12f, 10f, 20f, 4f, 19f, 7f, wood);
        c.FillTriangle(12f, 15f, 3f, 12f, 5f, 14f, wood);
        c.FillTriangle(12f, 7f, 9f, 1f, 12f, 2f, pale);
    }

    // ----- drobnosti čtvrtí (16×16, kotva dole uprostřed) -----

    /// <summary>Bedny u provozu: dvě na sobě, světlo shora zleva.</summary>
    private static void DecoCrates(PixelCanvas c)
    {
        c.FillRect(2, 13, 12, 2, PropShadow);
        c.FillRect(3, 8, 7, 6, new Color(146, 108, 62));
        c.FillRect(3, 8, 7, 1, new Color(178, 136, 82));
        c.FillRect(9, 5, 6, 9, new Color(128, 94, 54));
        c.FillRect(9, 5, 6, 1, new Color(160, 122, 72));
        c.FillRect(9, 9, 6, 1, new Color(96, 70, 40)); // páska přes bednu
    }

    /// <summary>Potrubí: dvě trubky na stojkách, jak vedou mezi halami.</summary>
    private static void DecoPipes(PixelCanvas c)
    {
        c.FillRect(1, 13, 14, 2, PropShadow);
        c.FillRect(1, 6, 14, 3, new Color(128, 132, 138));
        c.FillRect(1, 6, 14, 1, new Color(168, 172, 178)); // osvětlený vrch trubky
        c.FillRect(1, 10, 14, 2, new Color(108, 112, 118));
        c.FillRect(3, 8, 2, 6, new Color(92, 94, 100));    // stojka
        c.FillRect(11, 8, 2, 6, new Color(92, 94, 100));
    }

    /// <summary>Živý plot podél ulice.</summary>
    private static void DecoHedge(PixelCanvas c)
    {
        c.FillRect(1, 12, 14, 2, PropShadow);
        c.FillRect(1, 7, 14, 6, new Color(52, 92, 48));
        c.FillRect(1, 7, 14, 2, new Color(74, 122, 60));
        c.FillCircle(4f, 7f, 2f, new Color(88, 138, 70));
        c.FillCircle(11f, 7.5f, 2f, new Color(80, 128, 64));
    }

    /// <summary>Lavička: sedák, opěradlo, dvě nohy.</summary>
    private static void DecoBench(PixelCanvas c)
    {
        c.FillRect(2, 13, 12, 2, PropShadow);
        c.FillRect(2, 9, 12, 2, new Color(150, 114, 70));
        c.FillRect(2, 6, 12, 2, new Color(134, 100, 60)); // opěradlo
        c.FillRect(3, 11, 2, 3, new Color(88, 90, 96));
        c.FillRect(11, 11, 2, 3, new Color(88, 90, 96));
    }

    /// <summary>Palety u skladu: naskládaná prkna.</summary>
    private static void DecoPallets(PixelCanvas c)
    {
        c.FillRect(1, 13, 14, 2, PropShadow);
        for (int i = 0; i < 4; i++)
        {
            int y = 12 - i * 2;
            var plank = i % 2 == 0 ? new Color(164, 130, 84) : new Color(140, 108, 66);
            c.FillRect(2 + (i % 2), y, 12, 2, plank);
        }
    }

    /// <summary>Trafostanice: skříň s izolátory a výstražným pruhem.</summary>
    private static void DecoTransformer(PixelCanvas c)
    {
        c.FillRect(2, 13, 12, 2, PropShadow);
        c.FillRect(3, 5, 10, 9, new Color(122, 124, 130));
        c.FillRect(3, 5, 10, 1, new Color(158, 160, 166));
        c.FillRect(4, 9, 8, 2, new Color(226, 186, 64)); // výstražný pruh
        c.FillRect(5, 2, 2, 3, new Color(96, 98, 104));  // izolátory
        c.FillRect(9, 2, 2, 3, new Color(96, 98, 104));
    }

    private static void Tree(PixelCanvas c)
    {
        c.FillRect(14, 20, 4, 11, new Color(96, 64, 38)); // kmen
        c.FillCircle(16f, 14f, 9f, new Color(46, 104, 46));
        c.FillCircle(11f, 12f, 6f, new Color(58, 124, 56));
        c.FillCircle(21f, 12f, 6f, new Color(40, 96, 42));
        c.FillCircle(16f, 8f, 6f, new Color(64, 138, 60));
    }

    private static void Rock(PixelCanvas c)
    {
        c.FillCircle(12f, 22f, 8f, new Color(120, 123, 130));
        c.FillCircle(20f, 20f, 7f, new Color(146, 149, 156));
        c.FillCircle(16f, 24f, 8f, new Color(103, 106, 113));
        c.FillCircle(19f, 17f, 3f, new Color(170, 173, 180)); // odlesk
    }

    private static void Stump(PixelCanvas c)
    {
        c.FillRect(13, 24, 6, 6, new Color(96, 64, 38));
        c.FillCircle(16f, 24f, 3.4f, new Color(150, 110, 70));
    }

    private static void Rubble(PixelCanvas c)
    {
        // Rozbitý kámen = pár drobných úlomků, žádný „pařez".
        c.FillCircle(13f, 27f, 2.5f, new Color(120, 123, 130));
        c.FillCircle(18f, 26f, 3f, new Color(140, 143, 150));
        c.FillCircle(16f, 28f, 2f, new Color(110, 113, 120));
    }

    // ----- ikony do HUD (24×24) -----

    private static readonly Color UiInk = new(232, 236, 244);
    private static readonly Color UiDim = new(170, 180, 196);

    /// <summary>
    /// Znak hry: slunce nad panoramatem rostoucího města.
    ///
    /// <para>Je to celý obsah hry v jednom obrázku — město, které roste samo,
    /// zatímco slunce jde nahoru. Kreslí se v odstínech, které používá i HUD,
    /// aby menu a hra vypadaly jako jedna věc.</para>
    /// </summary>
    private static void Logo(PixelCanvas c)
    {
        float w = c.Width;
        float h = c.Height;

        // Slunce nad obzorem.
        c.FillCircle(w * 0.5f, h * 0.34f, w * 0.20f, new Color(240, 205, 110));

        // Panorama: pět domů rostoucích zleva doprava — čte se to jako postup.
        var wall = new Color(58, 74, 96);
        var roof = new Color(212, 116, 96);
        float baseY = h * 0.82f;
        float[] heights = { 0.16f, 0.26f, 0.40f, 0.30f, 0.20f };
        float slot = w * 0.17f;
        for (int i = 0; i < heights.Length; i++)
        {
            float x = w * 0.09f + i * slot;
            float top = baseY - h * heights[i];
            c.FillRect((int)x, (int)top, (int)(slot * 0.78f), (int)(baseY - top), wall);
            c.FillTriangle(
                x - slot * 0.08f, top,
                x + slot * 0.39f, top - h * 0.07f,
                x + slot * 0.86f, top,
                roof);
        }

        // Zem pod městem.
        c.FillRect(0, (int)baseY, c.Width, (int)(h - baseY), new Color(74, 96, 66));
    }

    private static void UiBuild(PixelCanvas c)
    {
        c.FillTriangle(12f, 3f, 22f, 11f, 2f, 11f, new Color(212, 116, 96)); // střecha
        c.FillRect(4, 11, 16, 10, UiInk);
        c.FillRect(9, 15, 6, 6, new Color(90, 100, 118)); // dveře
    }

    private static void UiRoad(PixelCanvas c)
    {
        c.FillTriangle(7f, 2f, 17f, 2f, 21f, 22f, UiDim);
        c.FillTriangle(7f, 2f, 21f, 22f, 3f, 22f, UiDim);
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(11 + i / 2, 4 + i * 7, 2, 4, new Color(250, 236, 170)); // středová čára
        }
    }

    private static void UiDemolish(PixelCanvas c)
    {
        c.FillRect(4, 10, 16, 3, new Color(214, 96, 88));  // krumpáč
        c.FillRect(11, 4, 3, 16, new Color(160, 120, 84));
        c.FillCircle(6f, 18f, 3f, UiDim);
        c.FillCircle(18f, 18f, 2.4f, UiDim);
    }

    private static void UiZone(PixelCanvas c)
    {
        for (int i = 0; i < 4; i++)
        {
            c.FillRect(3 + (i % 2) * 10, 3 + (i / 2) * 10, 8, 8,
                i % 3 == 0 ? new Color(120, 190, 230) : new Color(120, 190, 230) * 0.45f);
        }
    }

    private static void UiPlant(PixelCanvas c)
    {
        c.FillRect(11, 10, 2, 12, new Color(110, 82, 50));
        c.FillCircle(8f, 9f, 5f, new Color(72, 152, 70));
        c.FillCircle(16f, 11f, 4.5f, new Color(56, 128, 60));
        c.FillCircle(12f, 5f, 4f, new Color(88, 172, 78));
    }

    /// <summary>Šablony: plánek s rastrem a rohovou značkou výběru.</summary>
    private static void UiTemplate(PixelCanvas c)
    {
        c.FillRect(3, 3, 16, 16, new Color(226, 232, 238));   // list plánu
        c.FillRect(3, 3, 16, 2, new Color(150, 172, 196));    // hlavička

        // Rastr — z něj je poznat, že to je plán, ne obyčejný papír.
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(5, 7 + i * 4, 12, 1, new Color(150, 166, 184));
            c.FillRect(5 + i * 4, 7, 1, 10, new Color(150, 166, 184));
        }

        // Značka výběru v rohu: gesto, kterým šablona vzniká.
        c.FillRect(12, 12, 8, 1, new Color(240, 200, 90));
        c.FillRect(12, 12, 1, 8, new Color(240, 200, 90));
        c.FillRect(19, 12, 1, 8, new Color(240, 200, 90));
        c.FillRect(12, 19, 8, 1, new Color(240, 200, 90));
    }

    private static void UiTerraform(PixelCanvas c)
    {
        c.FillTriangle(12f, 4f, 22f, 16f, 2f, 16f, new Color(150, 140, 128)); // kopec
        c.FillRect(2, 16, 20, 5, new Color(110, 150, 92));                    // pláň
        c.FillRect(10, 2, 4, 6, new Color(250, 226, 150));                    // paprsek
    }

    private static void UiFestival(PixelCanvas c)
    {
        c.FillTriangle(12f, 20f, 5f, 6f, 19f, 6f, new Color(226, 136, 96)); // vlaječky
        c.FillCircle(8f, 6f, 2.4f, new Color(250, 214, 120));
        c.FillCircle(16f, 6f, 2.4f, new Color(160, 220, 240));
        c.FillCircle(12f, 3f, 2.4f, new Color(220, 140, 200));
    }

    private static void UiHome(PixelCanvas c)
    {
        c.FillTriangle(12f, 3f, 22f, 12f, 2f, 12f, new Color(226, 176, 96));
        c.FillRect(5, 12, 14, 9, UiInk);
        c.FillRect(10, 15, 4, 6, new Color(90, 100, 118));
    }

    private static void UiSettlements(PixelCanvas c)
    {
        c.FillRect(3, 12, 6, 9, UiDim);
        c.FillRect(10, 8, 6, 13, UiInk);
        c.FillRect(17, 14, 5, 7, UiDim);
        c.FillTriangle(13f, 3f, 17f, 8f, 9f, 8f, new Color(226, 176, 96));
    }

    private static void UiQuests(PixelCanvas c)
    {
        c.FillRect(4, 2, 16, 20, new Color(238, 232, 214)); // list
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(7, 6 + i * 5, 10, 2, UiDim);
        }

        c.FillTriangle(6f, 12f, 11f, 18f, 9f, 19f, new Color(88, 180, 96)); // fajfka
    }

    private static void UiContracts(PixelCanvas c)
    {
        c.FillRect(3, 6, 18, 13, new Color(196, 156, 96)); // bedna
        c.FillRect(3, 11, 18, 3, new Color(150, 112, 66));
        c.FillRect(10, 6, 4, 13, new Color(150, 112, 66));
    }

    private static void UiGovernor(PixelCanvas c)
    {
        c.FillCircle(12f, 8f, 4.5f, new Color(226, 196, 150)); // hlava
        c.FillTriangle(12f, 12f, 21f, 22f, 3f, 22f, new Color(120, 150, 200)); // plášť
        c.FillRect(9, 2, 6, 3, new Color(226, 176, 96)); // čelenka
    }

    private static void UiAscend(PixelCanvas c)
    {
        c.FillTriangle(12f, 2f, 20f, 12f, 4f, 12f, new Color(190, 160, 235));
        c.FillRect(9, 12, 6, 10, new Color(150, 120, 205));
        c.FillCircle(12f, 18f, 2f, new Color(240, 226, 255));
    }

    /// <summary>
    /// Velké dílo: rozestavěná věž s lešením.
    ///
    /// <para>Vzestup, Velké dílo a Odkaz spolu sousedí v liště a dlouho měly
    /// všechny tři <b>tutéž ikonu</b>. Tři stejné obrázky vedle sebe znamenají,
    /// že hráč o dvou z těch mechanik neví — ne že si je splete, ale že je
    /// vůbec nezaregistruje.</para>
    /// </summary>
    private static void UiGrandWork(PixelCanvas c)
    {
        var stone = new Color(206, 198, 180);
        var shade = new Color(158, 150, 134);
        var scaffold = new Color(150, 110, 70);

        // Zužující se věž — silueta „stavíme něco obřího".
        c.FillRect(8, 6, 8, 4, stone);
        c.FillRect(7, 10, 10, 5, stone);
        c.FillRect(6, 15, 12, 6, shade);

        // Lešení po stranách: bez něj by to byl jen komín.
        c.FillRect(4, 9, 2, 12, scaffold);
        c.FillRect(18, 9, 2, 12, scaffold);
        c.FillRect(4, 13, 16, 1, scaffold);

        c.FillCircle(12f, 4f, 2f, new Color(255, 226, 150));
    }

    /// <summary>
    /// Odkaz: věčný plamen na podstavci. Vrstva, která přežije i Vzestup, má
    /// vypadat jako něco, co se předává dál — ne jako další šipka nahoru.
    /// </summary>
    /// <summary>
    /// Ikona inspektoru hrdel: čtyři domky, jeden červený.
    ///
    /// <para>Barvy jsou tytéž jako v překryvu — ikona má napovědět, co se po
    /// zapnutí stane, ne být obecný symbol „informace".</para>
    /// </summary>
    private static void UiInspector(PixelCanvas c)
    {
        var ok = new Color(120, 210, 130);
        var stuck = new Color(214, 82, 74);

        c.FillRect(3, 3, 8, 8, ok);
        c.FillRect(13, 3, 8, 8, ok);
        c.FillRect(3, 13, 8, 8, ok);
        c.FillRect(13, 13, 8, 8, stuck); // ten jeden, kvůli kterému se to zapíná
    }

    /// <summary>Ikona pokrytí proudem: blesk nad mřížkou dosahu.</summary>
    private static void UiPower(PixelCanvas c)
    {
        var grid = new Color(96, 122, 150);
        for (int y = 14; y < 23; y += 4)
        {
            c.FillRect(2, y, 20, 1, grid);
        }

        for (int x = 2; x < 23; x += 5)
        {
            c.FillRect(x, 14, 1, 8, grid);
        }

        c.FillTriangle(13f, 1f, 7f, 12f, 13f, 12f, new Color(255, 214, 110));
        c.FillTriangle(11f, 21f, 17f, 10f, 11f, 10f, new Color(255, 232, 160));
    }

    /// <summary>Ikona obrany: štít s věží.</summary>
    private static void UiFrontier(PixelCanvas c)
    {
        var shield = new Color(168, 178, 196);
        c.FillRect(4, 3, 16, 10, shield);
        c.FillTriangle(4f, 13f, 20f, 13f, 12f, 22f, shield);
        c.FillRect(10, 6, 4, 9, new Color(214, 92, 84)); // věž uprostřed
        c.FillRect(9, 5, 6, 2, new Color(236, 140, 120)); // cimbuří
    }

    /// <summary>Ikona řetězců: tři články za sebou, prostřední světlejší.</summary>
    private static void UiChains(PixelCanvas c)
    {
        var link = new Color(150, 164, 186);
        var lit = new Color(226, 206, 148);

        c.FillCircle(5f, 12f, 4f, link);
        c.FillCircle(5f, 12f, 2f, new Color(28, 32, 40));
        c.FillCircle(12f, 12f, 4f, lit);
        c.FillCircle(12f, 12f, 2f, new Color(28, 32, 40));
        c.FillCircle(19f, 12f, 4f, link);
        c.FillCircle(19f, 12f, 2f, new Color(28, 32, 40));
    }

    /// <summary>Ikona podmoří: hladina a pod ní dosah od přístavu.</summary>
    private static void UiSubsea(PixelCanvas c)
    {
        var deep = new Color(46, 92, 126);
        var reach = new Color(96, 178, 214);

        c.FillRect(0, 8, 24, 15, deep);
        c.FillRect(0, 6, 24, 2, new Color(150, 200, 226)); // hladina
        c.FillCircle(12f, 15f, 6.5f, reach);               // dosah sítě
        c.FillRect(10, 2, 4, 5, new Color(178, 150, 108)); // molo nad hladinou
    }

    /// <summary>Ikona doktrín: tři cesty z jednoho bodu, jedna zvýrazněná.</summary>
    private static void UiDoctrines(PixelCanvas c)
    {
        var dim = new Color(120, 130, 150);
        var lit = new Color(236, 208, 128);

        c.FillCircle(12f, 20f, 2.6f, lit);                 // odkud se vychází
        c.FillTriangle(11f, 19f, 13f, 19f, 4f, 5f, dim);   // vlevo
        c.FillTriangle(11f, 19f, 13f, 19f, 20f, 5f, dim);  // vpravo
        c.FillRect(11, 5, 2, 14, lit);                     // zvolená cesta
        c.FillCircle(12f, 4f, 2.2f, lit);
    }

    /// <summary>
    /// Značka anomálie: kosočtverec s jádrem. Tvar, jaký na mapě nic jiného
    /// nemá — hráč ho pozná dřív, než přečte popisek.
    /// </summary>
    /// <summary>
    /// Zasypaná ruina: dva pahýly sloupů a překlad, co z nich ještě drží.
    /// Půlka je pod zemí — proto ty useknuté dříky.
    /// </summary>
    private static void PoiBuriedRuin(PixelCanvas c)
    {
        var stone = new Color(170, 160, 146);
        var shade = new Color(112, 104, 94);
        var soil = new Color(94, 67, 44);

        c.FillRect(6, 22, 20, 4, soil);          // navátá hlína, ze které to čouhá
        c.FillRect(9, 11, 4, 12, stone);         // levý sloup
        c.FillRect(19, 13, 4, 10, stone);        // pravý, o kus níž — ruina není rovná
        c.FillRect(9, 11, 4, 1, shade);
        c.FillRect(19, 13, 4, 1, shade);
        c.FillRect(7, 8, 18, 3, stone);          // překlad
        c.FillRect(7, 10, 18, 1, shade);
        c.FillRect(14, 20, 3, 3, shade);         // spadlý kvádr mezi sloupy
    }

    /// <summary>
    /// Nebeský kámen: kráter a v něm žhnoucí meteorit. Kráter je důležitější
    /// než kámen — podle něj se pozná, že to sem spadlo.
    /// </summary>
    private static void PoiSkyStone(PixelCanvas c)
    {
        var rim = new Color(122, 104, 88);
        var pit = new Color(74, 62, 54);
        var rock = new Color(54, 48, 52);
        var heat = new Color(226, 160, 47);

        c.FillCircle(16f, 19f, 10f, rim);
        c.FillCircle(16f, 19f, 7.5f, pit);
        c.FillCircle(16f, 18f, 4.5f, rock);
        c.FillCircle(15f, 17f, 2.2f, heat);      // ještě nevychladlo
        c.Blend(14, 16, new Color(245, 210, 92));

        // Rýha, kterou to přiletělo. Bez ní je to jen kámen v důlku.
        c.FillRect(24, 8, 2, 2, heat);
        c.FillRect(26, 6, 2, 2, new Color(226, 160, 47, 160));
    }

    /// <summary>
    /// Potopený vrak: trup nakloněný pod hladinu, stěžeň a bublina. Zbytek
    /// lodi je pod vodou, takže se kreslí jen to, co čouhá.
    /// </summary>
    private static void PoiSunkenHold(PixelCanvas c)
    {
        var hull = new Color(96, 70, 48);
        var deck = new Color(138, 100, 64);
        var water = new Color((byte)47, (byte)113, (byte)155, (byte)160);
        var foam = new Color((byte)143, (byte)203, (byte)224, (byte)200);

        c.FillTriangle(4f, 22f, 27f, 16f, 27f, 24f, hull);  // nakloněný trup
        c.FillRect(10, 17, 12, 3, deck);
        c.FillRect(18, 6, 2, 12, deck);                      // stěžeň
        c.FillRect(13, 8, 6, 2, new Color(200, 196, 186));   // cár plachty

        // Jen příboj kolem vraku, ne modrý pruh přes celý obrázek. Vrak leží
        // i na pláži a v mangrovech — plná hladina by tam byla kaluž, která
        // se do krajiny nehodí a vypadá jako chyba.
        c.PaintRect(3, 22, 25, 1, foam);
        c.PaintRect(2, 23, 27, 3, water);
        c.PaintRect(5, 26, 20, 2, new Color((byte)47, (byte)113, (byte)155, (byte)90));
        c.Paint(7, 20, foam);
        c.Paint(8, 19, foam);
    }

    /// <summary>
    /// Starý archiv: police se svitky pod klenbou. Vědění, ne kořist —
    /// proto knihy a ne truhla.
    /// </summary>
    private static void PoiOldArchive(PixelCanvas c)
    {
        var wall = new Color(146, 136, 120);
        var shadow = new Color(72, 64, 58);
        var wood = new Color(120, 86, 54);

        c.FillRect(6, 10, 20, 18, wall);
        c.FillTriangle(16f, 3f, 27f, 11f, 5f, 11f, wall);    // klenba nad vchodem
        c.FillRect(11, 14, 10, 14, shadow);                   // tmavý vstup

        // Police se svitky. Každý jinou barvou — řada stejných obdélníků
        // vypadá jako okno, ne jako knihovna.
        c.FillRect(12, 17, 8, 1, wood);
        c.FillRect(12, 22, 8, 1, wood);
        c.FillRect(12, 15, 2, 2, new Color(196, 168, 112));
        c.FillRect(15, 15, 2, 2, new Color(163, 50, 50));
        c.FillRect(18, 15, 2, 2, new Color(92, 58, 128));
        c.FillRect(13, 20, 2, 2, new Color(76, 156, 196));
        c.FillRect(16, 20, 3, 2, new Color(196, 168, 112));
    }

    // ----- vozidla (shora, čelem doprava) -----
    //
    // Vozidla se kreslila jako vyplněné obdélníčky v barvě z dat. Volský
    // povoz a vznášedlo se tak lišily jen odstínem a o pár pixelů velikostí —
    // a přitom právě po nich hráč pozná, v jaké je éře. Doprava se navíc
    // odehrává přímo v jeho městě, takže na ni kouká pořád; divočina je
    // kulisa, tohle ne.
    //
    // Shora, ne z boku: vozidlo jezdí na čtyři strany a otáčí se s tím, kam
    // míří. Pohled z boku by při jízdě nahoru ukazoval bok.

    /// <summary>Kolo, oj, kabina — společné tóny, aby vozový park držel pohromadě.</summary>
    private static readonly Color Tyre = new(48, 44, 46);
    private static readonly Color Glass = new(120, 168, 196);
    private static readonly Color Chrome = new(176, 180, 186);

    /// <summary>Ruční vozík: korba, dvě kola a oje dopředu.</summary>
    private static void VehicleHandcart(PixelCanvas c)
    {
        var wood = new Color(138, 106, 68);

        c.FillRect(0, 0, 4, 3, wood);
        c.FillRect(0, 0, 4, 1, new Color(168, 132, 86)); // prkna do světla
        c.FillRect(1, 0, 2, 1, Tyre);                    // kola po stranách
        c.FillRect(1, 2, 2, 1, Tyre);
        c.FillRect(4, 1, 1, 1, new Color(108, 82, 52));  // oj
    }

    /// <summary>Volský povoz: dlouhá korba s plachtou a spřežení vpředu.</summary>
    private static void VehicleOxWagon(PixelCanvas c)
    {
        var wood = new Color(110, 82, 49);
        var canvasCloth = new Color(198, 186, 160);

        c.FillRect(0, 0, 6, 4, wood);
        c.FillRect(1, 1, 4, 2, canvasCloth);             // plachta přes korbu
        c.FillRect(0, 0, 6, 1, Tyre);                    // kola v jedné ose po stranách
        c.FillRect(0, 3, 6, 1, Tyre);
        c.FillRect(1, 0, 4, 1, wood);
        c.FillRect(1, 3, 4, 1, wood);
        c.FillRect(6, 1, 2, 2, new Color(74, 56, 38));   // spřežení
    }

    /// <summary>Kočár: lakovaná skříň, kozlík a kůň v zápřahu.</summary>
    private static void VehicleHorseCart(PixelCanvas c)
    {
        var body = new Color(154, 122, 78);

        c.FillRect(0, 0, 5, 4, body);
        c.FillRect(1, 1, 3, 2, new Color(96, 74, 46));   // otevřená korba
        c.FillRect(0, 0, 5, 1, Tyre);
        c.FillRect(0, 3, 5, 1, Tyre);
        c.FillRect(1, 0, 3, 1, body);
        c.FillRect(1, 3, 3, 1, body);
        c.FillRect(5, 1, 2, 2, new Color(120, 88, 56));  // kůň
    }

    /// <summary>Parní nákladní vůz: kotel vpředu, korba vzadu, komín.</summary>
    private static void VehicleSteamLorry(PixelCanvas c)
    {
        var body = new Color(87, 97, 107);

        c.FillRect(0, 0, 10, 5, body);
        c.FillRect(0, 0, 10, 1, Tyre);                   // pneumatiky po obou bocích
        c.FillRect(0, 4, 10, 1, Tyre);
        c.FillRect(1, 0, 3, 1, body);
        c.FillRect(1, 4, 3, 1, body);

        c.FillRect(0, 1, 5, 3, new Color(68, 60, 54));   // ložná plocha
        c.FillRect(6, 1, 3, 3, new Color(108, 118, 128));// kabina
        c.FillRect(7, 2, 2, 1, Glass);
        c.FillRect(5, 2, 1, 1, new Color(52, 48, 48));   // komín
    }

    /// <summary>Dodávka: hladká skříň, kabina se sklem, nárazník.</summary>
    private static void VehicleDeliveryTruck(PixelCanvas c)
    {
        var body = new Color(196, 201, 206);

        c.FillRect(0, 0, 11, 5, body);
        c.FillRect(0, 0, 11, 1, Tyre);
        c.FillRect(0, 4, 11, 1, Tyre);
        c.FillRect(1, 0, 4, 1, body);
        c.FillRect(1, 4, 4, 1, body);

        c.FillRect(1, 1, 6, 3, new Color(232, 234, 238)); // bílá skříň
        c.FillRect(7, 1, 3, 3, new Color(158, 164, 170)); // kabina
        c.FillRect(8, 2, 2, 1, Glass);
        c.FillRect(10, 2, 1, 1, Chrome);                  // nárazník
    }

    /// <summary>Autobus: pás oken po celé délce — podle nich se pozná na dálku.</summary>
    private static void VehicleCityBus(PixelCanvas c)
    {
        var body = new Color(217, 164, 65);

        c.FillRect(0, 0, 14, 6, body);
        c.FillRect(0, 0, 14, 1, Tyre);
        c.FillRect(0, 5, 14, 1, Tyre);
        c.FillRect(1, 0, 8, 1, body);
        c.FillRect(1, 5, 8, 1, body);

        // Okna po obou bocích. Autobus je hlavně okno.
        for (int x = 2; x < 11; x += 2)
        {
            c.FillRect(x, 1, 1, 1, Glass);
            c.FillRect(x, 4, 1, 1, Glass);
        }

        c.FillRect(11, 1, 2, 4, new Color(238, 196, 112)); // předek
        c.FillRect(13, 2, 1, 2, Glass);                    // čelní sklo
    }

    /// <summary>Vznášedlo: kapkovitý tvar, kupole a světelný pás místo kol.</summary>
    private static void VehicleHoverPod(PixelCanvas c)
    {
        var body = new Color(111, 216, 224);

        c.FillRect(1, 1, 6, 3, body);
        c.FillRect(0, 2, 8, 1, body);                     // špička vpředu i vzadu
        c.FillRect(2, 0, 4, 1, body);
        c.FillRect(2, 4, 4, 1, body);
        c.FillRect(2, 1, 3, 3, new Color(196, 244, 248)); // kupole

        // Nemá kola — má svítící pás u země. To je celý rozdíl proti autu.
        c.PaintRect(2, 0, 4, 1, new Color((byte)150, (byte)240, (byte)255, (byte)170));
        c.PaintRect(2, 4, 4, 1, new Color((byte)150, (byte)240, (byte)255, (byte)170));
    }

    private static void FxAnomaly(PixelCanvas c)
    {
        var edge = new Color(198, 156, 255);
        var core = new Color(246, 232, 255);

        c.FillTriangle(16f, 3f, 28f, 16f, 4f, 16f, edge);
        c.FillTriangle(16f, 29f, 28f, 16f, 4f, 16f, edge);
        c.FillCircle(16f, 16f, 4.2f, core);
    }

    /// <summary>Ikona zvonohry: zvon a nad ním závěs.</summary>
    private static void UiCarillon(PixelCanvas c)
    {
        var bronze = new Color(198, 166, 92);
        c.FillRect(4, 4, 16, 2, new Color(140, 128, 104));   // závěs
        c.FillTriangle(6f, 18f, 18f, 18f, 12f, 6f, bronze);  // plášť zvonu
        c.FillRect(5, 18, 14, 2, new Color(226, 200, 130));  // věnec
        c.FillCircle(12f, 21f, 1.6f, new Color(120, 104, 76)); // srdce
    }

    /// <summary>Ikona osobností: postava na soklu — totéž, co po ní zbude na mapě.</summary>
    private static void UiFigures(PixelCanvas c)
    {
        c.FillRect(6, 19, 12, 4, new Color(150, 142, 120));   // sokl
        c.FillRect(10, 9, 4, 10, new Color(206, 190, 150));   // trup
        c.FillCircle(12f, 6f, 2.8f, new Color(226, 212, 172)); // hlava
        c.FillRect(6, 10, 4, 2, new Color(206, 190, 150));    // rozpažené ruce
        c.FillRect(14, 10, 4, 2, new Color(206, 190, 150));
    }

    private static void UiLegacy(PixelCanvas c)
    {
        var pedestal = new Color(120, 128, 150);
        var pedestalLit = new Color(160, 168, 190);

        c.FillRect(7, 18, 10, 4, pedestal);
        c.FillRect(9, 14, 6, 4, pedestalLit);

        // Plamen: dvě vrstvy, aby měl jádro a nebyl to placatý trojúhelník.
        c.FillTriangle(12f, 2f, 17f, 13f, 7f, 13f, new Color(255, 168, 72));
        c.FillTriangle(12f, 6f, 15f, 13f, 9f, 13f, new Color(255, 232, 160));
    }

    private static void UiStats(PixelCanvas c)
    {
        c.FillRect(3, 14, 4, 8, new Color(120, 190, 230));
        c.FillRect(9, 9, 4, 13, new Color(150, 215, 160));
        c.FillRect(15, 4, 4, 18, new Color(250, 214, 120));
        c.FillRect(2, 21, 20, 2, UiDim);
    }

    private static void UiTrophy(PixelCanvas c)
    {
        c.FillCircle(12f, 8f, 6f, new Color(246, 206, 110));
        c.FillRect(10, 13, 4, 5, new Color(200, 160, 80));
        c.FillRect(6, 18, 12, 3, new Color(200, 160, 80));
        c.FillCircle(12f, 7f, 2.4f, new Color(255, 236, 180));
    }

    private static void UiChronicle(PixelCanvas c)
    {
        c.FillRect(3, 4, 18, 16, new Color(140, 96, 70)); // desky
        c.FillRect(5, 6, 14, 12, new Color(238, 232, 214));
        c.FillRect(11, 4, 2, 16, new Color(110, 74, 54)); // hřbet
    }

    private static void UiVote(PixelCanvas c)
    {
        c.FillRect(3, 9, 18, 12, new Color(150, 160, 180)); // urna
        c.FillRect(8, 3, 8, 7, new Color(238, 232, 214));   // lístek
        c.FillRect(9, 8, 6, 2, new Color(90, 100, 118));    // štěrbina
    }

    private static void UiPlay(PixelCanvas c) =>
        c.FillTriangle(6f, 3f, 20f, 12f, 6f, 21f, new Color(150, 220, 150));

    private static void UiPause(PixelCanvas c)
    {
        c.FillRect(6, 4, 4, 16, new Color(250, 214, 120));
        c.FillRect(14, 4, 4, 16, new Color(250, 214, 120));
    }

    private static void UiFast(PixelCanvas c)
    {
        c.FillTriangle(2f, 4f, 12f, 12f, 2f, 20f, new Color(150, 220, 190));
        c.FillTriangle(11f, 4f, 21f, 12f, 11f, 20f, new Color(150, 220, 190));
    }

    // ----- výrazná místa na mapě (32×32) -----

    /// <summary>Vrak lodi: nakloněný trup, zlomený stěžeň, cáry plachty.</summary>
    private static void Shipwreck(PixelCanvas c)
    {
        var hull = new Color(92, 66, 44);
        var plank = new Color(118, 86, 58);

        // Trup ležící na boku — proto lichoběžník, ne obdélník.
        c.FillTriangle(4f, 24f, 27f, 20f, 26f, 28f, hull);
        c.FillTriangle(4f, 24f, 26f, 28f, 8f, 29f, hull);
        c.FillRect(9, 22, 14, 2, plank);   // paluba
        c.FillRect(11, 25, 10, 1, plank);  // žebro

        // Zlomený stěžeň a zbytek ráhna.
        c.FillRect(17, 8, 2, 13, new Color(104, 76, 50));
        c.FillRect(13, 12, 9, 1, new Color(104, 76, 50));
        c.FillTriangle(19f, 9f, 25f, 15f, 19f, 15f, new Color(196, 190, 172)); // cár plachty
    }

    /// <summary>Ruiny: zbytky sloupů a padlý překlad.</summary>
    private static void Ruins(PixelCanvas c)
    {
        var stone = new Color(178, 168, 146);
        var shade = new Color(146, 136, 116);

        c.FillRect(7, 12, 4, 17, stone);   // stojící sloup
        c.FillRect(7, 10, 6, 2, shade);    // hlavice
        c.FillRect(15, 17, 4, 12, stone);  // ulomený sloup
        c.FillRect(23, 21, 4, 8, shade);   // pahýl
        c.FillRect(6, 28, 22, 2, shade);   // základ
        c.FillRect(19, 14, 9, 2, stone);   // padlý překlad
    }

    /// <summary>Kamenný kruh: menhiry v půlkruhu.</summary>
    private static void StoneCircle(PixelCanvas c)
    {
        var stone = new Color(150, 148, 142);
        var shade = new Color(120, 118, 112);
        c.FillRect(5, 16, 4, 12, stone);
        c.FillRect(12, 13, 4, 15, shade);
        c.FillRect(19, 13, 4, 15, stone);
        c.FillRect(26, 16, 4, 12, shade);
        c.FillRect(4, 28, 26, 2, new Color(104, 102, 96));
    }

    /// <summary>Kosti: žebra a kel trčící ze země.</summary>
    private static void Bones(PixelCanvas c)
    {
        var bone = new Color(226, 218, 196);
        for (int i = 0; i < 4; i++)
        {
            c.FillRect(9 + i * 4, 18 + (i % 2), 2, 10, bone);
        }

        c.FillCircle(24f, 22f, 4f, bone);        // lebka
        c.FillCircle(22f, 24f, 1.4f, new Color(120, 112, 96)); // očnice
        c.FillTriangle(26f, 20f, 31f, 26f, 27f, 26f, new Color(238, 232, 214)); // kel
    }

    /// <summary>Krystalová žíla: hranaté štěpy, ne kuličky.</summary>
    private static void Crystal(PixelCanvas c)
    {
        c.FillTriangle(16f, 5f, 21f, 20f, 11f, 20f, new Color(150, 210, 240));
        c.FillTriangle(16f, 5f, 21f, 20f, 17f, 20f, new Color(190, 235, 255));
        c.FillTriangle(9f, 13f, 13f, 26f, 5f, 26f, new Color(120, 180, 220));
        c.FillTriangle(24f, 15f, 28f, 26f, 20f, 26f, new Color(134, 196, 232));
        c.FillRect(6, 26, 21, 2, new Color(70, 96, 120));
    }

    /// <summary>Gejzír: kužel a sloup páry.</summary>
    private static void Geyser(PixelCanvas c)
    {
        c.FillTriangle(16f, 18f, 27f, 30f, 5f, 30f, new Color(126, 116, 104)); // kužel
        c.FillCircle(16f, 18f, 4f, new Color(96, 88, 80));                     // jícen
        c.FillCircle(16f, 12f, 5f, new Color(226, 240, 246) * 0.85f);
        c.FillCircle(16f, 6f, 4f, new Color(226, 240, 246) * 0.6f);
        c.FillCircle(16f, 2f, 3f, new Color(226, 240, 246) * 0.35f);
    }

    /// <summary>Ústí jeskyně: tmavý oblouk ve skále.</summary>
    private static void Cave(PixelCanvas c)
    {
        c.FillCircle(16f, 20f, 12f, new Color(122, 116, 108));
        c.FillRect(4, 20, 24, 10, new Color(122, 116, 108));
        c.FillCircle(16f, 22f, 7f, new Color(24, 22, 26));
        c.FillRect(9, 22, 14, 8, new Color(24, 22, 26));
        c.FillCircle(11f, 14f, 3f, new Color(148, 142, 134)); // odlesk na skále
    }

    /// <summary>Oáza: tůň a dvě palmy.</summary>
    private static void Oasis(PixelCanvas c)
    {
        c.FillCircle(16f, 23f, 9f, new Color(58, 140, 170));
        c.FillCircle(16f, 23f, 6f, new Color(84, 176, 200));

        c.FillRect(8, 8, 2, 12, new Color(104, 76, 50));
        c.FillCircle(9f, 8f, 4f, new Color(56, 128, 60));
        c.FillRect(23, 10, 2, 10, new Color(104, 76, 50));
        c.FillCircle(24f, 10f, 3.5f, new Color(46, 112, 52));
    }

    /// <summary>Prastarý strom: mohutný kmen a široká koruna.</summary>
    private static void BigTree(PixelCanvas c)
    {
        c.FillRect(13, 16, 6, 15, new Color(84, 56, 34));
        c.FillTriangle(13f, 22f, 8f, 30f, 14f, 30f, new Color(84, 56, 34)); // kořen
        c.FillTriangle(19f, 22f, 24f, 30f, 18f, 30f, new Color(84, 56, 34));
        c.FillCircle(16f, 12f, 11f, new Color(38, 92, 42));
        c.FillCircle(10f, 10f, 7f, new Color(48, 110, 48));
        c.FillCircle(22f, 11f, 7f, new Color(32, 82, 38));
        c.FillCircle(16f, 5f, 6f, new Color(56, 124, 54));
    }

    /// <summary>Keře s bobulemi.</summary>
    private static void Berries(PixelCanvas c)
    {
        c.FillCircle(11f, 22f, 7f, new Color(46, 104, 50));
        c.FillCircle(21f, 21f, 7f, new Color(38, 92, 44));
        for (int i = 0; i < 6; i++)
        {
            c.FillCircle(8f + i * 3.4f, 19f + (i % 3) * 3f, 1.6f, new Color(206, 62, 78));
        }
    }

    /// <summary>Stádo: tři siluety zvířat.</summary>
    private static void Herd(PixelCanvas c)
    {
        for (int i = 0; i < 3; i++)
        {
            int x = 4 + i * 9;
            int y = 14 + (i % 2) * 6;
            c.FillRect(x, y, 7, 4, new Color(140, 96, 60));   // tělo
            c.FillRect(x + 5, y - 2, 3, 3, new Color(124, 84, 52)); // hlava
            c.FillRect(x + 1, y + 4, 1, 3, new Color(96, 66, 42));  // nohy
            c.FillRect(x + 5, y + 4, 1, 3, new Color(96, 66, 42));
        }
    }

    /// <summary>Hejno ryb.</summary>
    private static void Shoal(PixelCanvas c)
    {
        for (int i = 0; i < 5; i++)
        {
            float x = 6f + (i % 3) * 9f;
            float y = 10f + (i / 3) * 10f + (i % 2) * 4f;
            c.FillCircle(x, y, 3f, new Color(120, 190, 210));
            c.FillTriangle(x - 3f, y, x - 6f, y - 2.5f, x - 6f, y + 2.5f, new Color(96, 165, 190));
        }
    }

    /// <summary>Rudná žíla: kámen s lesklými zrny.</summary>
    private static void OreVein(PixelCanvas c)
    {
        c.FillCircle(16f, 21f, 11f, new Color(104, 100, 96));
        c.FillCircle(12f, 18f, 6f, new Color(126, 122, 116));
        c.FillCircle(12f, 19f, 2.2f, new Color(214, 158, 78));
        c.FillCircle(20f, 22f, 2f, new Color(214, 158, 78));
        c.FillCircle(17f, 15f, 1.6f, new Color(236, 190, 110));
    }

    /// <summary>Sráz / mesa: stupňovitá skála.</summary>
    private static void Cliff(PixelCanvas c)
    {
        c.FillRect(4, 18, 24, 13, new Color(146, 106, 76));
        c.FillRect(7, 12, 18, 6, new Color(168, 124, 88));
        c.FillRect(11, 7, 10, 5, new Color(186, 140, 100));
        c.FillRect(4, 18, 24, 2, new Color(120, 86, 62)); // vrstva
        c.FillRect(7, 12, 18, 2, new Color(140, 102, 72));
    }

    /// <summary>Sopka: kužel, kráter a dým.</summary>
    private static void Volcano(PixelCanvas c)
    {
        c.FillTriangle(16f, 6f, 30f, 30f, 2f, 30f, new Color(92, 78, 74));
        c.FillTriangle(16f, 9f, 24f, 30f, 8f, 30f, new Color(112, 96, 90));
        c.FillCircle(16f, 8f, 4f, new Color(214, 92, 48));  // kráter
        c.FillCircle(16f, 4f, 3f, new Color(90, 84, 82) * 0.8f); // dým
        c.FillTriangle(16f, 10f, 20f, 22f, 13f, 22f, new Color(226, 118, 56)); // láva
    }

    /// <summary>Lávové jezero.</summary>
    private static void Lava(PixelCanvas c)
    {
        c.FillCircle(16f, 18f, 12f, new Color(72, 44, 40));
        c.FillCircle(16f, 18f, 9f, new Color(198, 74, 36));
        c.FillCircle(13f, 16f, 4f, new Color(240, 150, 60));
        c.FillCircle(20f, 21f, 3f, new Color(250, 196, 90));
    }

    /// <summary>Solná pláň: bílé desky s prasklinami.</summary>
    private static void SaltFlat(PixelCanvas c)
    {
        c.FillRect(3, 10, 26, 16, new Color(232, 230, 222));
        c.FillRect(3, 17, 26, 1, new Color(196, 194, 186));
        c.FillRect(11, 10, 1, 16, new Color(196, 194, 186));
        c.FillRect(21, 10, 1, 16, new Color(196, 194, 186));
    }

    /// <summary>Vodopád: sráz a padající voda.</summary>
    private static void Waterfall(PixelCanvas c)
    {
        c.FillRect(3, 6, 26, 22, new Color(118, 110, 100));
        c.FillRect(11, 4, 10, 24, new Color(120, 186, 216));
        c.FillRect(13, 4, 2, 24, new Color(186, 226, 240));
        c.FillCircle(16f, 28f, 6f, new Color(150, 205, 226)); // tůň
        c.FillCircle(16f, 28f, 3f, new Color(210, 238, 246));
    }

    /// <summary>Rákosí / rašeliniště.</summary>
    private static void Reeds(PixelCanvas c)
    {
        c.FillCircle(16f, 25f, 10f, new Color(78, 82, 60));
        for (int i = 0; i < 7; i++)
        {
            int x = 5 + i * 4;
            c.FillRect(x, 10 + (i % 3) * 3, 1, 16, new Color(126, 138, 78));
            c.FillCircle(x + 0.5f, 10f + (i % 3) * 3f, 1.4f, new Color(150, 116, 68));
        }
    }

    /// <summary>Naplavené dřevo.</summary>
    private static void Driftwood(PixelCanvas c)
    {
        c.FillRect(4, 20, 24, 4, new Color(158, 140, 116));
        c.FillRect(9, 15, 16, 3, new Color(178, 160, 134));
        c.FillTriangle(24f, 20f, 30f, 16f, 28f, 23f, new Color(148, 130, 108));
    }

    /// <summary>Přílivová tůň.</summary>
    private static void TidePool(PixelCanvas c)
    {
        c.FillCircle(16f, 20f, 11f, new Color(126, 122, 114));
        c.FillCircle(16f, 20f, 8f, new Color(84, 168, 186));
        c.FillCircle(14f, 19f, 2f, new Color(210, 120, 130)); // sasanka
        c.FillCircle(20f, 22f, 1.5f, new Color(240, 190, 110));
    }

    /// <summary>Ledový oblouk.</summary>
    private static void IceArch(PixelCanvas c)
    {
        c.FillCircle(16f, 22f, 13f, new Color(196, 226, 240));
        c.FillCircle(16f, 26f, 8f, new Color(70, 120, 160));
        c.FillRect(8, 26, 16, 6, new Color(70, 120, 160));
        c.FillCircle(11f, 13f, 3f, new Color(230, 245, 252));
    }

    /// <summary>Kolonie tuleňů.</summary>
    private static void Seal(PixelCanvas c)
    {
        for (int i = 0; i < 3; i++)
        {
            float x = 8f + i * 8f;
            float y = 18f + (i % 2) * 6f;
            c.FillCircle(x, y, 4f, new Color(96, 96, 104));
            c.FillCircle(x + 3.5f, y - 2f, 2.2f, new Color(112, 112, 120));
            c.FillTriangle(x - 4f, y, x - 8f, y - 2f, x - 8f, y + 2f, new Color(84, 84, 92));
        }
    }

    /// <summary>Chaluhový les.</summary>
    private static void Kelp(PixelCanvas c)
    {
        for (int i = 0; i < 5; i++)
        {
            int x = 5 + i * 5;
            c.FillRect(x, 6 + (i % 3) * 4, 2, 24, new Color(56, 104, 66));
            c.FillCircle(x + 1f, 8f + (i % 3) * 4f, 2.4f, new Color(74, 130, 78));
            c.FillCircle(x + 1f, 16f + (i % 2) * 4f, 2f, new Color(66, 118, 72));
        }
    }

    /// <summary>Hejno velryb: hřbet a fontána.</summary>
    private static void Whale(PixelCanvas c)
    {
        c.FillCircle(15f, 22f, 10f, new Color(64, 84, 110));
        c.FillCircle(15f, 25f, 10f, new Color(74, 132, 168)); // ponořená část splývá s vodou
        c.FillTriangle(26f, 20f, 31f, 15f, 30f, 23f, new Color(58, 76, 100)); // ocas
        c.FillCircle(11f, 10f, 2.5f, new Color(220, 240, 248) * 0.9f); // fontána
        c.FillCircle(11f, 6f, 2f, new Color(220, 240, 248) * 0.6f);
    }

    // ----- budovy (32×32) -----

    private static void House(PixelCanvas c, Color wall)
    {
        c.FillRect(6, 16, 20, 14, wall);
        c.FillTriangle(4f, 16f, 28f, 16f, 16f, 5f, new Color(150, 60, 48)); // střecha
        c.FillRect(14, 22, 5, 8, new Color(96, 64, 38)); // dveře
        c.Window(9, 19, 4, 4, new Color(150, 205, 225));
        c.Window(20, 19, 4, 4, new Color(150, 205, 225));
    }


    /// <summary>
    /// Sloučený obytný blok: řada štítů místo jednoho domu. Počet štítů roste
    /// s úrovní, takže panské sídlo a obytný blok jdou od sebe rozeznat i bez barvy.
    /// </summary>
    private static void BigHouse(PixelCanvas c, Color wall, int gables)
    {
        c.FillRect(2, 14, 28, 16, wall);
        c.FillRect(2, 27, 28, 3, new Color(70, 52, 40)); // podezdívka

        int width = 28 / gables;
        for (int i = 0; i < gables; i++)
        {
            float left = 2 + i * width;
            c.FillTriangle(left, 14f, left + width, 14f, left + width / 2f, 14f - width * 0.55f, new Color(150, 60, 48));
            c.Window((int)left + width / 2 - 2, 17, 4, 4, new Color(150, 205, 225));
            c.FillRect((int)left + width / 2 - 1, 23, 3, 7, new Color(96, 64, 38));    // dveře
        }
    }

    /// <summary>Rybářská loďka: trup, plachta, drobná postava. Kreslí se malá — je to detail, ne budova.</summary>
    /// <summary>Horkovzdušný balon: pruhovaná kopule a košík pod ní.</summary>
    private static void Balloon(PixelCanvas c)
    {
        c.FillCircle(16f, 13f, 8f, new Color(216, 101, 79));
        c.FillRect(12, 6, 3, 14, new Color(240, 232, 214)); // světlý pruh
        c.FillRect(18, 6, 3, 14, new Color(240, 232, 214));
        c.FillTriangle(10f, 18f, 22f, 18f, 16f, 24f, new Color(190, 84, 66)); // hrdlo
        c.FillRect(14, 24, 5, 4, new Color(126, 92, 56));  // koš
        c.FillRect(13, 22, 1, 3, new Color(96, 82, 70));   // lana
        c.FillRect(19, 22, 1, 3, new Color(96, 82, 70));
    }

    /// <summary>Vzducholoď: doutník s ocasními plochami a gondolou.</summary>
    private static void Airship(PixelCanvas c)
    {
        c.FillCircle(15f, 14f, 7f, new Color(201, 207, 214));
        c.FillRect(8, 10, 16, 9, new Color(214, 220, 226));
        c.FillCircle(8f, 14.5f, 4.5f, new Color(201, 207, 214));
        c.FillTriangle(24f, 10f, 30f, 8f, 24f, 15f, new Color(176, 184, 192)); // kormidlo
        c.FillTriangle(24f, 18f, 30f, 20f, 24f, 14f, new Color(176, 184, 192));
        c.FillRect(13, 19, 7, 3, new Color(120, 116, 110)); // gondola
    }

    /// <summary>Dvouplošník: dvě křídla nad sebou a vrtule vepředu.</summary>
    private static void Biplane(PixelCanvas c)
    {
        c.FillRect(6, 15, 20, 4, new Color(224, 192, 96));   // trup
        c.FillTriangle(26f, 15f, 26f, 19f, 31f, 17f, new Color(200, 168, 80));
        c.FillRect(9, 10, 14, 2, new Color(238, 210, 120));  // horní křídlo
        c.FillRect(9, 20, 14, 2, new Color(238, 210, 120));  // dolní křídlo
        c.FillRect(15, 12, 2, 8, new Color(180, 150, 70));   // vzpěra
        c.FillRect(4, 12, 2, 10, new Color(150, 152, 156));  // vrtule
        c.FillRect(5, 8, 4, 3, new Color(200, 168, 80));     // směrovka
    }

    /// <summary>Dopravní letadlo: šípová křídla a řada okének.</summary>
    private static void Airliner(PixelCanvas c)
    {
        c.FillRect(3, 14, 26, 5, new Color(234, 239, 244)); // trup
        c.FillCircle(29f, 16.5f, 2.5f, new Color(234, 239, 244));
        c.FillTriangle(10f, 16f, 22f, 16f, 14f, 27f, new Color(210, 218, 226)); // křídlo dolů
        c.FillTriangle(10f, 16f, 22f, 16f, 14f, 5f, new Color(220, 228, 236));  // křídlo nahoru
        c.FillTriangle(3f, 16f, 9f, 16f, 4f, 8f, new Color(96, 140, 200));      // ocas
        for (int i = 0; i < 6; i++)
        {
            c.Window(9 + i * 3, 16, 1, 1, new Color(120, 160, 210));
        }
    }

    /// <summary>Raketoplán: delta křídlo a plamen z motorů.</summary>
    private static void Shuttle(PixelCanvas c)
    {
        c.FillTriangle(4f, 12f, 4f, 21f, 28f, 16.5f, new Color(226, 236, 246)); // trup
        c.FillTriangle(6f, 16f, 18f, 16f, 8f, 28f, new Color(184, 216, 240));   // delta dolů
        c.FillTriangle(6f, 17f, 18f, 17f, 8f, 5f, new Color(198, 226, 246));    // delta nahoru
        c.FillRect(3, 13, 2, 7, new Color(120, 130, 140));                      // motory
        c.FillCircle(1.5f, 16.5f, 2.4f, new Color(255, 190, 90));               // plamen
        c.FillCircle(0.5f, 16.5f, 1.4f, new Color(255, 240, 190));
    }

    private static void Boat(PixelCanvas c)
    {
        c.FillTriangle(8f, 22f, 24f, 22f, 21f, 27f, new Color(122, 88, 56)); // trup
        c.FillRect(8, 20, 16, 3, new Color(146, 108, 68));                   // paluba
        c.FillRect(15, 8, 2, 12, new Color(96, 74, 50));                     // stěžeň
        c.FillTriangle(17f, 9f, 17f, 19f, 25f, 19f, new Color(232, 226, 210)); // plachta
        c.FillCircle(12f, 18f, 1.8f, new Color(216, 176, 136));              // rybář
    }

    /// <summary>Obchodní karavana: krytý vůz s plachtou a nákladem — na první pohled jiná než běžný vozík.</summary>
    private static void Caravan(PixelCanvas c)
    {
        c.FillRect(5, 18, 22, 8, new Color(126, 92, 58));                 // korba
        c.FillTriangle(5f, 18f, 27f, 18f, 16f, 9f, new Color(226, 216, 192)); // plachta
        c.FillRect(7, 12, 18, 2, new Color(198, 186, 160));               // obruč plachty
        c.FillCircle(9f, 27f, 3.2f, new Color(78, 62, 46));               // kola
        c.FillCircle(22f, 27f, 3.2f, new Color(78, 62, 46));
        c.FillRect(24, 20, 5, 4, new Color(168, 132, 80));                // bedny vzadu
    }

    private static void TimberYard(PixelCanvas c)
    {
        c.FillRect(3, 15, 26, 15, new Color(122, 94, 58));
        c.FillTriangle(1f, 15f, 31f, 15f, 16f, 6f, new Color(92, 68, 42));
        // Tři štosy klád — velkoprovoz, ne tábor.
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(4 + i * 8, 22, 7, 3, new Color(154, 114, 68));
            c.FillRect(4 + i * 8, 25, 7, 3, new Color(130, 94, 54));
        }
    }

    private static void GreatQuarry(PixelCanvas c)
    {
        c.FillRect(2, 18, 28, 12, new Color(104, 100, 94)); // vylámaná jáma
        c.FillTriangle(4f, 18f, 14f, 18f, 9f, 7f, new Color(126, 122, 114));
        c.FillTriangle(16f, 18f, 28f, 18f, 22f, 5f, new Color(112, 108, 100));
        c.FillRect(6, 24, 6, 4, new Color(78, 76, 72)); // odvalové vozíky
        c.FillRect(19, 25, 7, 3, new Color(78, 76, 72));
    }

    /// <summary>Zeleň: trávník s korunami stromů. Počet stromů odlišuje park od městského parku.</summary>
    private static void Greenery(PixelCanvas c, int trees)
    {
        c.FillRect(3, 10, 26, 20, new Color(96, 148, 78));
        c.FillRect(3, 19, 26, 3, new Color(196, 178, 130)); // pěšina napříč
        for (int i = 0; i < trees; i++)
        {
            float cx = 7 + i * (18f / Math.Max(1, trees - 1) + 2f);
            c.FillRect((int)cx - 1, 22, 2, 6, new Color(96, 70, 44));
            c.FillCircle(cx, 16f, 4.4f, new Color(58, 116, 56));
        }
    }

    private static void BotanicalGarden(PixelCanvas c)
    {
        c.FillRect(3, 12, 26, 18, new Color(84, 136, 72));
        // Skleník: prosklená klenba.
        c.FillRect(8, 14, 16, 12, new Color(178, 214, 220));
        c.FillTriangle(7f, 14f, 25f, 14f, 16f, 7f, new Color(206, 232, 236));
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(10 + i * 5, 14, 1, 12, new Color(120, 150, 140)); // příčle
        }

        c.FillCircle(6f, 25f, 3f, new Color(58, 116, 56));
        c.FillCircle(26f, 25f, 3f, new Color(58, 116, 56));
    }

    private static void FountainSquare(PixelCanvas c)
    {
        c.FillRect(2, 10, 28, 20, new Color(186, 178, 160)); // dlážděné náměstí
        c.FillCircle(16f, 20f, 8f, new Color(150, 146, 134));
        c.FillCircle(16f, 20f, 6.4f, new Color(96, 166, 200)); // voda
        c.FillRect(15, 12, 2, 8, new Color(210, 206, 196));    // sloupek
        c.FillCircle(16f, 12f, 2.6f, new Color(178, 224, 238)); // vodní chochol
    }

    /// <summary>Čistička vzduchu: filtrační věž, ze které stoupá čistý závan.</summary>
    private static void AirScrubber(PixelCanvas c)
    {
        c.FillRect(7, 20, 18, 10, new Color(150, 158, 160));   // technologický blok
        c.FillRect(10, 8, 12, 13, new Color(196, 204, 202));   // filtrační věž
        c.FillRect(12, 11, 8, 3, new Color(120, 206, 190));    // filtrační patro
        c.FillRect(12, 16, 8, 3, new Color(120, 206, 190));
        c.FillCircle(16f, 6f, 3.2f, new Color(214, 240, 236)); // čistý výdech
        c.FillRect(8, 24, 16, 2, new Color(118, 124, 128));
    }

    /// <summary>Čistička vod: kruhové usazovací nádrže s čeřicím ramenem.</summary>
    private static void WaterTreatment(PixelCanvas c)
    {
        c.FillRect(2, 8, 28, 22, new Color(158, 160, 156)); // betonová deska
        c.FillCircle(11f, 16f, 6.4f, new Color(120, 124, 124));
        c.FillCircle(11f, 16f, 5.2f, new Color(96, 166, 200)); // nádrž
        c.FillCircle(22f, 23f, 5.4f, new Color(120, 124, 124));
        c.FillCircle(22f, 23f, 4.3f, new Color(112, 182, 208));
        c.FillRect(10, 10, 2, 12, new Color(206, 210, 208)); // čeřicí rameno
        c.FillRect(6, 15, 10, 2, new Color(206, 210, 208));
    }

    /// <summary>Sanace půdy: rozorané pásy, které se pod fólií vracejí do zeleně.</summary>
    /// <summary>Uran: ruda se zeleným svitem — na první pohled patrné, že to nesvítí normálně.</summary>
    private static void UraniumIcon(PixelCanvas c)
    {
        c.FillCircle(11f, 13f, 7f, new Color(74, 82, 62));
        c.FillCircle(11f, 13f, 4.5f, new Color(122, 156, 62));
        c.FillCircle(9.5f, 11.5f, 2.2f, new Color(186, 232, 84));
        c.FillCircle(14f, 16f, 1.4f, new Color(205, 245, 110));
    }

    /// <summary>Uranový důl: těžní věž nad zeleně svítící jámou.</summary>
    private static void UraniumMine(PixelCanvas c)
    {
        c.FillRect(2, 20, 28, 10, new Color(86, 94, 58));      // spečená zem
        c.FillCircle(16f, 25f, 7f, new Color(118, 150, 64));   // jáma
        c.FillCircle(16f, 25f, 4f, new Color(168, 214, 78));   // svit z hloubky

        c.FillRect(8, 6, 3, 16, new Color(120, 118, 112));     // nohy těžní věže
        c.FillRect(21, 6, 3, 16, new Color(120, 118, 112));
        c.FillRect(8, 6, 16, 3, new Color(146, 144, 136));     // rám
        c.FillCircle(16f, 7.5f, 3f, new Color(96, 94, 90));    // kladka
        c.FillRect(15, 9, 2, 12, new Color(88, 86, 82));       // lano do jámy
    }

    /// <summary>Jaderná elektrárna: chladicí věž s párou a reaktorová kopule.</summary>
    /// <summary>
    /// Jaderná elektrárna: dvě chladicí věže s párou a kopule reaktoru.
    ///
    /// <para>Kreslí se na velké plátno — stojí na devíti dlaždicích a na
    /// dvaatřicítce z ní byla rozmazaná šmouha.</para>
    /// </summary>
    private static void NuclearPlant(PixelCanvas c)
    {
        c.FillRect(2, 48, 60, 14, new Color(120, 124, 118));  // areál
        c.FillRect(2, 48, 60, 3, new Color(142, 146, 140));

        // Dvě chladicí věže: nezaměnitelný obrys, poznat i v oddálení.
        for (int i = 0; i < 2; i++)
        {
            float cx = 14f + i * 20f;
            c.FillTriangle(cx - 9f, 48f, cx + 9f, 48f, cx + 5f, 20f, new Color(198, 202, 200));
            c.FillTriangle(cx - 9f, 48f, cx + 5f, 20f, cx - 5f, 20f, new Color(212, 216, 214));
            c.FillRect((int)cx - 6, 17, 12, 4, new Color(182, 186, 184));

            // Pára stoupá a rozšiřuje se.
            c.FillCircle(cx, 12f, 6f, new Color(226, 232, 230));
            c.FillCircle(cx + 4f, 6f, 4.5f, new Color(238, 242, 240));
            c.FillCircle(cx - 3f, 4f, 3f, new Color(246, 250, 248));
        }

        // Kopule reaktoru vpravo — zelenkavý přísvit zpod pláště.
        c.FillCircle(50f, 44f, 13f, new Color(150, 172, 168));
        c.FillCircle(50f, 44f, 9f, new Color(168, 190, 186));
        c.FillCircle(50f, 44f, 4.5f, new Color(120, 196, 178));
        c.FillRect(36, 44, 28, 6, new Color(136, 150, 148));

        // Transformátorové pole u paty — odsud vede proud pryč.
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(6 + i * 8, 52, 5, 7, new Color(96, 100, 104));
        }
    }

    /// <summary>Dekontaminační stanice: sprchová brána a nádrž na svlečenou hlínu.</summary>
    private static void DecontaminationYard(PixelCanvas c)
    {
        c.FillRect(2, 20, 28, 10, new Color(104, 112, 96));    // zamořená plocha
        c.FillRect(4, 24, 24, 2, new Color(158, 196, 130));    // vyčištěný pruh

        c.FillRect(6, 8, 3, 14, new Color(196, 204, 208));     // sloupy brány
        c.FillRect(20, 8, 3, 14, new Color(196, 204, 208));
        c.FillRect(6, 6, 17, 3, new Color(220, 228, 232));     // příčník
        for (int i = 0; i < 4; i++)
        {
            c.FillRect(9 + i * 3, 10, 1, 8, new Color(178, 220, 236)); // trysky
        }

        c.FillCircle(27f, 16f, 4f, new Color(150, 158, 150));  // nádrž na kal
        c.FillCircle(27f, 15f, 2f, new Color(120, 150, 96));
    }

    private static void SoilRemediation(PixelCanvas c)
    {
        c.FillRect(2, 12, 28, 18, new Color(120, 92, 62)); // otrávená zem
        for (int i = 0; i < 4; i++)
        {
            c.FillRect(4, 14 + i * 4, 24, 2, new Color(96, 156, 78)); // ozdravené pásy
        }

        c.FillRect(2, 9, 28, 3, new Color(186, 206, 196)); // fólie nad plochou
        c.FillRect(5, 4, 3, 6, new Color(150, 158, 160));  // odsávací sloupek
        c.FillCircle(6.5f, 3f, 2.2f, new Color(196, 220, 210));
    }

    /// <summary>
    /// Velké dílo: obří jáma se stupňovitými etážemi, jeřáby na okraji a
    /// haldou vytěžené hlíny. Musí být poznat na první pohled, že to je díra
    /// do země, ne další budova.
    /// </summary>
    /// <summary>Velký lom: etážový kráter se serpentinou a jeřáby na okraji.</summary>
    private static void GreatPit(PixelCanvas c)
    {
        c.FillRect(0, 8, 64, 54, new Color(96, 84, 66));        // rozrytý okolní terén
        c.FillCircle(32f, 36f, 30f, new Color(120, 102, 78));   // vnější val

        // Etáže: každý prstenec tmavší — z toho je vidět hloubka.
        c.FillCircle(32f, 36f, 26f, new Color(104, 88, 66));
        c.FillCircle(32f, 36f, 21f, new Color(86, 72, 54));
        c.FillCircle(32f, 36f, 16f, new Color(66, 55, 42));
        c.FillCircle(32f, 36f, 11f, new Color(46, 38, 30));
        c.FillCircle(32f, 36f, 6f, new Color(24, 20, 17));      // dno se ztrácí ve tmě

        // Serpentina po stěně — po ní jezdí náklaďáky dolů.
        c.FillRect(32, 12, 18, 2, new Color(140, 122, 96));
        c.FillRect(44, 24, 13, 2, new Color(132, 114, 90));
        c.FillRect(38, 36, 12, 2, new Color(120, 104, 82));
        c.FillRect(18, 44, 15, 2, new Color(124, 106, 84));
        c.FillRect(10, 30, 12, 2, new Color(132, 114, 90));

        // Jeřáby na okraji: bez nich by to byl jen kráter, ne stavba.
        c.FillRect(6, 6, 3, 24, new Color(200, 170, 60));
        c.FillRect(6, 6, 17, 3, new Color(214, 184, 70));
        c.FillRect(20, 9, 2, 8, new Color(160, 140, 60));

        c.FillRect(55, 10, 3, 22, new Color(200, 170, 60));
        c.FillRect(43, 10, 15, 3, new Color(214, 184, 70));
        c.FillRect(45, 13, 2, 8, new Color(160, 140, 60));

        // Halda vytěženého kamene.
        c.FillCircle(8f, 56f, 7f, new Color(112, 98, 76));
        c.FillCircle(14f, 59f, 5f, new Color(126, 110, 84));
    }

    private static void StandingStones(PixelCanvas c)
    {
        c.FillRect(2, 22, 28, 8, new Color(112, 140, 92)); // travnatý pahorek
        c.FillRect(5, 10, 5, 14, new Color(146, 142, 134));
        c.FillRect(14, 7, 5, 17, new Color(158, 154, 146));
        c.FillRect(23, 11, 5, 13, new Color(140, 136, 128));
        c.FillRect(5, 6, 14, 3, new Color(166, 162, 154)); // překlad
    }

    private static void Obelisk(PixelCanvas c)
    {
        c.FillRect(11, 26, 10, 4, new Color(150, 142, 120)); // podstavec
        c.FillRect(13, 6, 6, 20, new Color(216, 196, 138));
        c.FillTriangle(13f, 6f, 19f, 6f, 16f, 1f, new Color(238, 220, 160)); // pyramidion
        c.FillRect(15, 12, 2, 10, new Color(186, 166, 112)); // rytý sloupec
    }

    private static void GreatStatue(PixelCanvas c)
    {
        c.FillRect(9, 25, 14, 5, new Color(146, 138, 116)); // sokl
        c.FillRect(14, 12, 4, 13, new Color(198, 172, 106)); // trup
        c.FillCircle(16f, 9f, 3.6f, new Color(214, 190, 124)); // hlava
        c.FillRect(8, 13, 6, 2, new Color(198, 172, 106));  // rozpažené ruce
        c.FillRect(18, 13, 6, 2, new Color(198, 172, 106));
    }

    /// <summary>
    /// Sokl a postava — společný základ všech pamětních soch.
    ///
    /// <para>Sochy se od sebe liší jen tím, co drží v ruce. Kdyby si každá
    /// kreslila i tělo, rozešly by se navzájem a přestalo by být na první
    /// pohled poznat, že jde o tentýž druh připomínky.</para>
    /// </summary>
    private static void MemorialBase(PixelCanvas c, Color stone, Color figure)
    {
        c.FillRect(11, 24, 10, 6, stone);                 // sokl
        c.FillRect(14, 13, 4, 11, figure);                // trup
        c.FillCircle(16f, 10f, 3f, figure);               // hlava
        c.FillRect(12, 27, 8, 1, new Color(stone.R * 82 / 100, stone.G * 82 / 100, stone.B * 82 / 100));
    }

    private static void StatueMason(PixelCanvas c)
    {
        MemorialBase(c, new Color(150, 142, 120), new Color(198, 178, 132));
        c.FillRect(19, 14, 5, 2, new Color(122, 110, 96)); // napřažené kladivo
        c.FillRect(23, 12, 3, 5, new Color(96, 88, 78));
    }

    private static void StatueScholar(PixelCanvas c)
    {
        MemorialBase(c, new Color(140, 148, 156), new Color(176, 194, 208));
        c.FillRect(18, 15, 6, 5, new Color(236, 230, 210)); // otevřená kniha
        c.FillRect(20, 15, 1, 5, new Color(150, 142, 126));
    }

    private static void StatueAgronomist(PixelCanvas c)
    {
        MemorialBase(c, new Color(146, 148, 118), new Color(186, 200, 148));
        c.FillRect(20, 10, 2, 11, new Color(126, 106, 72));  // kosa
        c.FillTriangle(21f, 10f, 27f, 12f, 21f, 14f, new Color(206, 206, 196));
    }

    private static void StatueNavigator(PixelCanvas c)
    {
        MemorialBase(c, new Color(132, 146, 156), new Color(168, 192, 206));
        c.FillRect(20, 8, 1, 14, new Color(120, 104, 84));   // stěžeň v ruce
        c.FillTriangle(21f, 8f, 21f, 17f, 27f, 13f, new Color(230, 232, 226)); // plachta
    }

    /// <summary>Ikona obilí: tři klasy.</summary>
    private static void GrainIcon(PixelCanvas c)
    {
        var straw = new Color(214, 178, 92);
        var ear = new Color(238, 206, 124);
        for (int i = 0; i < 3; i++)
        {
            int x = 5 + (i * 7);
            c.FillRect(x, 10, 2, 12, straw);
            c.FillCircle(x + 1f, 7f, 2.4f, ear);
        }
    }

    /// <summary>Ikona mouky: pytel s převázaným hrdlem.</summary>
    private static void FlourIcon(PixelCanvas c)
    {
        var sack = new Color(230, 222, 200);
        c.FillRect(6, 9, 12, 13, sack);
        c.FillRect(8, 5, 8, 4, new Color(206, 196, 172));   // hrdlo
        c.FillRect(7, 8, 10, 2, new Color(168, 150, 112));  // provázek
    }

    /// <summary>Ikona chleba: bochník se zářezy.</summary>
    private static void BreadIcon(PixelCanvas c)
    {
        var crust = new Color(186, 122, 62);
        c.FillCircle(12f, 14f, 8f, crust);
        c.FillRect(4, 15, 16, 7, crust);
        c.FillRect(7, 9, 10, 1, new Color(232, 190, 138)); // zářezy
        c.FillRect(6, 12, 12, 1, new Color(232, 190, 138));
    }

    /// <summary>Obilné pole: husté řádky klasů napříč, zralé do zlata.</summary>
    private static void GrainField(PixelCanvas c) =>
        FieldSprite.Draw(c, new Color(152, 122, 70), new Color(214, 182, 100), rowStep: 4, vertical: false, seed: 7);

    /// <summary>Mlýn na mouku: nízká budova s vodním kolem.</summary>
    private static void GristMill(PixelCanvas c)
    {
        c.FillRect(8, 12, 18, 18, new Color(186, 168, 130));
        c.FillTriangle(6f, 12f, 28f, 12f, 17f, 4f, new Color(128, 92, 66)); // střecha
        c.FillCircle(6f, 22f, 5.5f, new Color(140, 110, 70));               // kolo
        c.FillCircle(6f, 22f, 2.2f, new Color(196, 168, 118));
        c.FillRect(1, 21, 10, 2, new Color(110, 88, 58));                   // loukoť
    }

    /// <summary>Pekárna: dům s klenutou pecí a komínem.</summary>
    private static void Bakery(PixelCanvas c)
    {
        c.FillRect(5, 12, 22, 18, new Color(206, 178, 138));
        c.FillTriangle(3f, 12f, 29f, 12f, 16f, 3f, new Color(158, 96, 62)); // střecha
        c.FillRect(20, 2, 4, 8, new Color(132, 110, 92));                   // komín
        c.FillCircle(13f, 24f, 5f, new Color(96, 70, 52));                  // ústí pece
        c.FillCircle(13f, 25f, 3f, new Color(240, 168, 84));                // oheň
    }

    /// <summary>Splav: nakloněný žlab, ze kterého kláda sjede do vody.</summary>
    private static void LogFlume(PixelCanvas c)
    {
        var timber = new Color(150, 116, 70);
        c.FillTriangle(4f, 26f, 28f, 8f, 28f, 14f, timber);   // žlab
        c.FillRect(6, 24, 3, 6, new Color(112, 88, 56));      // podpěry
        c.FillRect(20, 14, 3, 8, new Color(112, 88, 56));
        c.FillRect(24, 6, 6, 3, new Color(178, 142, 88));     // zásobník nahoře
    }

    /// <summary>Česle: řada kůlů napříč tokem a klády, které se o ně opřely.</summary>
    private static void LogBoom(PixelCanvas c)
    {
        var water = new Color(70, 108, 132);
        var timber = new Color(158, 124, 76);

        c.FillRect(0, 12, 32, 8, water);                      // tok
        for (int x = 3; x < 30; x += 6)
        {
            c.FillRect(x, 8, 2, 16, new Color(104, 82, 52));  // kůly
        }

        c.FillRect(2, 13, 26, 3, timber);                     // zachycené klády
        c.FillRect(5, 17, 20, 3, new Color(136, 106, 64));
    }

    /// <summary>Kláda na vodě — krátký kmen se světlejším čelem.</summary>
    private static void FxLog(PixelCanvas c)
    {
        c.FillRect(6, 14, 20, 5, new Color(146, 112, 68));
        c.FillRect(6, 14, 3, 5, new Color(196, 162, 110)); // čelo
        c.FillRect(10, 15, 12, 1, new Color(112, 86, 52)); // léta
    }

    /// <summary>Zvonice: věž s otevřeným patrem a zvonem v něm.</summary>
    private static void CarillonTower(PixelCanvas c)
    {
        var stone = new Color(176, 162, 130);
        c.FillRect(10, 12, 12, 18, stone);                    // věž
        c.FillRect(11, 6, 10, 7, new Color(148, 136, 110));    // otevřené patro
        c.FillTriangle(8f, 6f, 24f, 6f, 16f, 0f, new Color(128, 92, 72)); // stříška
        c.FillTriangle(13f, 12f, 19f, 12f, 16f, 7f, new Color(198, 166, 92)); // zvon
        c.FillRect(12, 20, 8, 2, new Color(148, 136, 110));    // římsa
    }

    private static void TriumphalArch(PixelCanvas c)
    {
        c.FillRect(3, 8, 26, 22, new Color(203, 182, 138));
        c.FillRect(12, 16, 8, 14, new Color(88, 76, 60));   // průchod
        c.FillCircle(16f, 16f, 4f, new Color(88, 76, 60));  // oblouk průchodu
        c.FillRect(3, 5, 26, 4, new Color(222, 202, 158));  // atika
        c.FillRect(7, 20, 3, 10, new Color(186, 166, 124)); // polosloupy
        c.FillRect(22, 20, 3, 10, new Color(186, 166, 124));
    }

    private static void ClockTower(PixelCanvas c)
    {
        c.FillRect(10, 8, 12, 22, new Color(170, 140, 100));
        c.FillTriangle(8f, 8f, 24f, 8f, 16f, 1f, new Color(120, 78, 62)); // jehlan
        c.FillCircle(16f, 14f, 4.2f, new Color(238, 232, 214));           // ciferník
        c.FillRect(15, 11, 2, 4, new Color(60, 54, 46));                  // ručičky
        c.FillRect(16, 13, 4, 2, new Color(60, 54, 46));
    }

    /// <summary>
    /// Budova vědy: cihlový dům se štítem, hodinami a rozsvícenými okny. Počet
    /// pater odlišuje knihovnu, školu a univerzitu — stejná rodina, jiná váha.
    /// </summary>
    private static void Schoolhouse(PixelCanvas c, int floors)
    {
        var wall = new Color(178, 156, 132);
        var roof = new Color(96, 110, 134);
        var window = new Color(126, 178, 226);

        int top = Math.Max(4, 22 - floors * 6);
        c.FillRect(4, top, 24, 30 - top, wall);
        c.FillTriangle(2f, top, 30f, top, 16f, top - 5f, roof);

        // Okna po patrech — rozsvícená, protože se v nich pracuje i po setmění.
        for (int floor = 0; floor < floors; floor++)
        {
            int y = top + 3 + floor * 6;
            for (int i = 0; i < 3; i++)
            {
                c.FillRect(7 + i * 7, y, 4, 4, window);
            }
        }

        c.FillRect(14, 24, 5, 6, new Color(120, 92, 64)); // dveře
    }

    /// <summary>Výzkumný ústav: nízká hala s kopulí a anténou — věda pozdní éry.</summary>
    private static void ResearchLab(PixelCanvas c)
    {
        c.FillRect(3, 16, 26, 14, new Color(196, 202, 212));
        c.FillCircle(16, 15, 8, new Color(150, 176, 206)); // kopule
        c.FillRect(15, 2, 2, 8, new Color(120, 128, 140)); // anténa
        c.FillCircle(16, 3, 2, new Color(226, 138, 92));
        for (int i = 0; i < 4; i++)
        {
            c.FillRect(5 + i * 6, 20, 4, 5, new Color(126, 178, 226));
        }
    }

    private static void GrandLibrary(PixelCanvas c)
    {
        c.FillRect(3, 12, 26, 18, new Color(178, 152, 108));
        c.FillTriangle(1f, 12f, 31f, 12f, 16f, 4f, new Color(154, 128, 88)); // tympanon
        for (int i = 0; i < 5; i++)
        {
            c.FillRect(5 + i * 5, 16, 3, 14, new Color(206, 186, 146)); // sloupořadí
        }

        c.FillRect(3, 28, 26, 2, new Color(140, 116, 82)); // schodiště
    }

    /// <summary>Katedrála: hlavní loď, dvě věže, rozeta a portál.</summary>
    private static void Cathedral(PixelCanvas c)
    {
        c.FillRect(12, 24, 40, 38, new Color(196, 182, 156));  // hlavní loď
        c.FillTriangle(8f, 24f, 56f, 24f, 32f, 8f, new Color(150, 134, 112));
        c.FillTriangle(14f, 22f, 50f, 22f, 32f, 12f, new Color(206, 192, 166));

        // Věže s helmicemi.
        for (int i = 0; i < 2; i++)
        {
            int x = i == 0 ? 2 : 52;
            c.FillRect(x, 12, 10, 50, new Color(184, 170, 144));
            c.FillRect(x, 12, 10, 3, new Color(206, 192, 166));
            c.FillTriangle(x - 1f, 12f, x + 11f, 12f, x + 5f, 0f, new Color(120, 104, 88));

            // Zvonová okna.
            c.FillRect(x + 3, 20, 4, 8, new Color(96, 86, 74));
            c.FillRect(x + 3, 32, 4, 8, new Color(96, 86, 74));
        }

        // Rozeta a lomená okna po stranách portálu.
        c.FillCircle(32f, 34f, 8f, new Color(150, 138, 118));
        c.FillCircle(32f, 34f, 6f, new Color(120, 168, 200));
        c.FillCircle(32f, 34f, 2.4f, new Color(226, 238, 246));
        c.FillRect(18, 44, 5, 12, new Color(120, 168, 200));
        c.FillRect(41, 44, 5, 12, new Color(120, 168, 200));

        c.FillRect(28, 48, 9, 14, new Color(96, 78, 62)); // portál
        c.FillRect(28, 48, 9, 2, new Color(150, 134, 112));
        c.FillRect(6, 62, 52, 2, new Color(168, 156, 134)); // schodiště
    }

    private static void Observatory(PixelCanvas c)
    {
        c.FillRect(7, 18, 18, 12, new Color(158, 162, 176));
        c.FillCircle(16f, 17f, 8f, new Color(186, 190, 204)); // kopule
        c.FillRect(14, 6, 4, 12, new Color(120, 126, 142));   // štěrbina
        c.FillRect(15, 4, 8, 3, new Color(96, 102, 118));     // tubus dalekohledu
        c.FillRect(7, 27, 18, 3, new Color(126, 130, 144));
    }

    private static void LumberCamp(PixelCanvas c)
    {
        c.FillRect(5, 18, 22, 12, new Color(120, 92, 56));
        c.FillTriangle(3f, 18f, 29f, 18f, 16f, 9f, new Color(92, 68, 42));
        // Hromada klád vedle.
        c.FillRect(6, 24, 8, 3, new Color(150, 110, 66));
        c.FillRect(6, 27, 8, 3, new Color(128, 92, 52));
    }

    /// <summary>Lesní školka: nízký srub a řádky sazenic — opak hromady klád.</summary>
    private static void TreeNursery(PixelCanvas c)
    {
        c.FillRect(3, 20, 12, 10, new Color(118, 96, 62));
        c.FillTriangle(1f, 20f, 17f, 20f, 9f, 13f, new Color(90, 72, 46));

        // Řádky sazenic ve školce.
        for (int i = 0; i < 3; i++)
        {
            int x = 19 + i * 4;
            c.FillRect(x, 26, 1, 4, new Color(110, 84, 52));
            c.FillCircle(x + 0.5f, 24f, 2.6f, new Color(88, 150, 72));
        }

        c.FillRect(18, 30, 12, 1, new Color(70, 96, 58));
    }

    /// <summary>Pátrací balon: kotviště a nad ním balon na laně.</summary>
    private static void ScoutBalloon(PixelCanvas c)
    {
        c.FillRect(10, 26, 12, 5, new Color(110, 92, 64));       // kotviště
        c.FillRect(15, 14, 1, 12, new Color(180, 170, 150));     // lano
        c.FillCircle(16f, 10f, 7.5f, new Color(200, 106, 106));  // obal
        c.FillCircle(16f, 10f, 4.5f, new Color(224, 140, 132));
        c.FillRect(14, 17, 5, 3, new Color(120, 96, 62));        // koš
    }

    /// <summary>Radar: budova s otočnou parabolou.</summary>
    private static void RadarStation(PixelCanvas c)
    {
        c.FillRect(6, 20, 20, 11, new Color(96, 108, 118));
        c.FillRect(8, 22, 16, 3, new Color(70, 82, 92));
        c.FillRect(15, 12, 2, 9, new Color(150, 160, 170));      // stožár
        c.FillTriangle(9f, 6f, 23f, 12f, 16f, 14f, new Color(190, 205, 215)); // parabola
        c.FillCircle(16f, 11f, 1.6f, new Color(120, 200, 210));
    }

    private static void Sawmill(PixelCanvas c)
    {
        c.FillRect(5, 16, 22, 14, new Color(140, 110, 70));
        c.FillTriangle(3f, 16f, 29f, 16f, 16f, 7f, new Color(110, 84, 52));
        // Kotouč pily.
        c.FillCircle(20f, 23f, 5f, new Color(210, 210, 215));
        c.FillCircle(20f, 23f, 2f, new Color(120, 120, 128));
    }

    private static void Quarry(PixelCanvas c)
    {
        // Jáma s kameny.
        c.FillCircle(16f, 20f, 12f, new Color(96, 92, 84));
        c.FillCircle(16f, 21f, 9f, new Color(120, 116, 108));
        c.FillCircle(11f, 22f, 3f, new Color(150, 150, 156));
        c.FillCircle(20f, 19f, 3.5f, new Color(140, 140, 146));
        c.FillCircle(17f, 24f, 3f, new Color(160, 160, 166));
    }

    /// <summary>Statek: široké řádky, ještě zelené — pole před sklizní.</summary>
    private static void Farm(PixelCanvas c) =>
        FieldSprite.Draw(c, new Color(140, 106, 58), new Color(146, 166, 78), rowStep: 5, vertical: true, seed: 3);

    /// <summary>Plantáž: úzké řádky sytě zelených keřů, orba napříč.</summary>
    private static void Plantation(PixelCanvas c) =>
        FieldSprite.Draw(c, new Color(122, 92, 56), new Color(96, 148, 72), rowStep: 3, vertical: false, seed: 19);

    private static void Warehouse(PixelCanvas c)
    {
        c.FillRect(3, 12, 26, 18, new Color(126, 96, 66));
        c.FillRect(3, 12, 26, 4, new Color(96, 72, 50)); // horní pruh
        c.FillRect(12, 18, 8, 12, new Color(80, 60, 42)); // vrata
        c.FillRect(12, 18, 8, 2, new Color(160, 130, 96));
    }

    /// <summary>Velký sklad: dvě lodě pod sebou a nakládací rampa.</summary>
    private static void GreatWarehouse(PixelCanvas c)
    {
        c.FillRect(2, 8, 28, 22, new Color(126, 96, 66));
        c.FillRect(2, 8, 28, 4, new Color(96, 72, 50));   // hřeben střechy
        c.FillRect(2, 18, 28, 2, new Color(96, 72, 50));  // předěl mezi loděmi

        // Troje vrata místo jedněch — na tom je hned vidět, že je větší.
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(5 + i * 9, 21, 6, 9, new Color(80, 60, 42));
            c.FillRect(5 + i * 9, 21, 6, 2, new Color(160, 130, 96));
        }

        c.FillRect(1, 29, 30, 2, new Color(104, 100, 96)); // rampa
    }

    /// <summary>Překladiště: haly, jeřáb a kontejnery na složišti.</summary>
    private static void LogisticsHub(PixelCanvas c)
    {
        c.FillRect(4, 30, 88, 56, new Color(112, 118, 128)); // hala
        c.FillRect(4, 30, 88, 8, new Color(86, 92, 102));
        c.FillRect(4, 84, 88, 8, new Color(74, 78, 88));     // rampa

        // Vrata s čísly stání.
        for (int i = 0; i < 5; i++)
        {
            int x = 10 + i * 17;
            c.FillRect(x, 58, 12, 26, new Color(58, 62, 70));
            c.FillRect(x, 58, 12, 3, new Color(196, 202, 212));
        }

        // Portálový jeřáb nad halou — silueta, podle které se pozná na dálku.
        c.FillRect(10, 12, 76, 5, new Color(168, 150, 70));
        c.FillRect(12, 12, 6, 20, new Color(140, 126, 60));
        c.FillRect(78, 12, 6, 20, new Color(140, 126, 60));
        c.FillRect(46, 17, 4, 12, new Color(120, 108, 52)); // kladkostroj

        // Kontejnery na složišti.
        c.FillRect(24, 22, 14, 8, new Color(196, 96, 80));
        c.FillRect(56, 20, 14, 10, new Color(90, 150, 190));
        c.FillRect(40, 24, 12, 6, new Color(150, 170, 110));
    }

    private static void Mine(PixelCanvas c)
    {
        Quarry(c);
        // Vstup do dolu s trámovým rámem.
        c.FillRect(13, 16, 6, 8, new Color(50, 46, 42));
        c.FillRect(12, 15, 8, 2, new Color(110, 84, 52));
    }

    private static void Windmill(PixelCanvas c)
    {
        c.FillRect(12, 14, 8, 16, new Color(210, 196, 150)); // věž
        c.FillTriangle(10f, 14f, 22f, 14f, 16f, 8f, new Color(150, 110, 70));
        // Lopatky mlýna.
        c.FillRect(15, 3, 2, 14, new Color(120, 92, 56));
        c.FillRect(9, 9, 14, 2, new Color(120, 92, 56));
    }

    private static void Market(PixelCanvas c)
    {
        c.FillRect(4, 16, 24, 14, new Color(180, 138, 84)); // pult
        // Pruhovaná markýza.
        for (int i = 0; i < 6; i++)
        {
            var stripe = i % 2 == 0 ? new Color(200, 80, 70) : new Color(235, 225, 210);
            c.FillTriangle(3 + i * 4, 16, 7 + i * 4, 16, 5 + i * 4, 20, stripe);
        }

        c.FillRect(4, 12, 24, 5, new Color(190, 74, 64));
    }

    private static void Toolmaker(PixelCanvas c)
    {
        c.FillRect(5, 16, 22, 14, new Color(150, 120, 78));
        c.FillTriangle(3f, 16f, 29f, 16f, 16f, 8f, new Color(110, 84, 52));
        // Kladivo ve štítu.
        c.FillRect(15, 19, 2, 8, new Color(90, 68, 44));
        c.FillRect(12, 18, 8, 3, new Color(170, 173, 180));
    }

    // ----- agenti -----

    private static void Person(PixelCanvas c)
    {
        // Stín u nohou. Zvířata ho mají zapečený ve spritu, takže bez něj by
        // srnec stál v trávě a chodec vedle něj se vznášel.
        c.FillRect(3, 11, 6, 1, AgentShadow);
        c.FillCircle(6f, 3.5f, 2.4f, new Color(232, 194, 160)); // hlava
        c.FillRect(4, 5, 4, 6, new Color(70, 110, 180)); // tělo
    }

    /// <summary>
    /// Stín pod agentem. Slabší než pod stromem — chodec je drobný a plný
    /// stín pod ním vypadá jako díra v zemi.
    /// </summary>
    private static readonly Color AgentShadow = new(0, 0, 0, 60);

    private static void Cart(PixelCanvas c)
    {
        // Plátno bylo osmnáct řádků vysoké, ale kola končila na patnáctém —
        // vozík se tím vznášel dva pixely nad svou vlastní kotvou. Teď je
        // plátno přesně tak vysoké, jak vozík sahá, a dole je stín.
        c.FillRect(3, 15, 12, 1, AgentShadow); // stín pod koly
        c.FillRect(2, 4, 12, 6, new Color(140, 100, 60)); // korba
        c.FillCircle(5f, 12f, 2.6f, new Color(50, 40, 32)); // kola
        c.FillCircle(12f, 12f, 2.6f, new Color(50, 40, 32));
    }

    // ----- éra kamene a dřeva -----

    private static void Granary(PixelCanvas c)
    {
        c.FillRect(7, 14, 18, 16, new Color(186, 158, 104)); // hliněné stěny
        c.FillTriangle(5f, 14f, 27f, 14f, 16f, 4f, new Color(146, 118, 72)); // došková střecha
        c.FillRect(13, 20, 6, 10, new Color(120, 88, 52)); // vrata
        c.FillRect(9, 17, 3, 3, new Color(120, 96, 60));    // větrací otvory
        c.FillRect(20, 17, 3, 3, new Color(120, 96, 60));
    }

    private static void Depot(PixelCanvas c)
    {
        c.FillRect(4, 15, 24, 15, new Color(150, 144, 132));
        c.FillRect(4, 12, 24, 4, new Color(112, 108, 100)); // plochá střecha
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(7 + i * 7, 20, 5, 10, new Color(96, 104, 118)); // vrata v řadě
        }
    }

    private static void Workshop(PixelCanvas c)
    {
        c.FillRect(5, 16, 22, 14, new Color(160, 122, 82));
        c.FillTriangle(3f, 16f, 29f, 16f, 16f, 7f, new Color(122, 90, 58));
        c.FillRect(12, 21, 8, 9, new Color(92, 66, 40));  // dílenská vrata
        c.FillRect(21, 19, 4, 4, new Color(150, 205, 225));
        c.FillRect(7, 10, 3, 7, new Color(110, 100, 92)); // komín
    }

    private static void CharcoalKiln(PixelCanvas c)
    {
        c.FillCircle(16f, 22f, 9f, new Color(96, 82, 66)); // kupa hlíny
        c.FillCircle(16f, 22f, 6f, new Color(64, 54, 46));
        c.FillRect(14, 8, 4, 8, new Color(110, 100, 92));  // komínek
        c.FillCircle(16f, 8f, 3f, new Color(90, 90, 96) * 0.7f); // kouř
        c.FillCircle(18f, 5f, 2.2f, new Color(110, 110, 116) * 0.5f);
    }

    private static void FishingHut(PixelCanvas c)
    {
        c.FillRect(8, 16, 16, 12, new Color(150, 120, 88));
        c.FillTriangle(6f, 16f, 26f, 16f, 16f, 8f, new Color(112, 88, 62));
        c.FillRect(5, 27, 22, 2, new Color(120, 96, 66));   // molo
        c.FillRect(7, 29, 2, 3, new Color(100, 78, 52));    // piloty
        c.FillRect(23, 29, 2, 3, new Color(100, 78, 52));
        c.FillCircle(24f, 20f, 3f, new Color(210, 210, 200) * 0.8f); // síť
    }

    private static void HuntersLodge(PixelCanvas c)
    {
        c.FillRect(7, 17, 18, 13, new Color(122, 94, 62));
        c.FillTriangle(4f, 17f, 28f, 17f, 16f, 6f, new Color(88, 68, 46));
        c.FillRect(14, 23, 5, 7, new Color(70, 52, 34));
        // Sušící stojan s kůží.
        c.FillRect(24, 14, 1, 12, new Color(96, 74, 50));
        c.FillRect(21, 15, 6, 5, new Color(150, 112, 78));
    }

    /// <summary>Patrový městský dům — základ pro cihlový dům i činžák.</summary>
    private static void TownHouse(PixelCanvas c, Color wall, int floors)
    {
        int height = 6 + floors * 6;
        int top = 30 - height;
        c.FillRect(7, top, 18, height, wall);
        c.FillTriangle(5f, top, 27f, top, 16f, top - 6f, new Color(126, 62, 54));
        c.FillRect(14, 24, 5, 6, new Color(88, 60, 38)); // dveře
        for (int f = 0; f < floors; f++)
        {
            int y = top + 3 + f * 6;
            c.FillRect(9, y, 4, 4, new Color(150, 205, 225));
            c.FillRect(19, y, 4, 4, new Color(150, 205, 225));
        }
    }


    // ----- budovy, které přetvářejí krajinu samy -----

    /// <summary>Zavlažovací dílo: zdymadlo a struhy, ze kterých teče voda do polí.</summary>
    private static void IrrigationWorks(PixelCanvas c)
    {
        c.FillRect(4, 18, 10, 12, new Color(186, 172, 132));   // strojovna
        c.FillTriangle(2f, 18f, 16f, 18f, 9f, 11f, new Color(128, 104, 70));
        c.FillRect(7, 24, 4, 6, new Color(96, 74, 50));        // vrata

        // Kanál se stavidlem a rozvod do polí.
        c.FillRect(16, 20, 14, 4, new Color(86, 140, 190));
        c.FillRect(19, 18, 2, 8, new Color(120, 96, 66));
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(17 + i * 5, 26, 3, 1, new Color(86, 140, 190));
            c.FillCircle(18.5f + i * 5, 29f, 1.6f, new Color(112, 168, 92));
        }
    }

    /// <summary>Odvodňovací stanice: čerpadlo a stoka, kterou voda z bažiny odtéká.</summary>
    private static void DrainageWorks(PixelCanvas c)
    {
        c.FillRect(6, 14, 14, 16, new Color(146, 154, 148));   // hala čerpadla
        c.FillTriangle(4f, 14f, 22f, 14f, 13f, 7f, new Color(96, 106, 102));
        c.FillRect(11, 24, 5, 6, new Color(78, 84, 80));
        c.FillCircle(13f, 19f, 3.2f, new Color(190, 198, 190)); // kolo čerpadla
        c.FillRect(12, 12, 2, 4, new Color(110, 116, 112));     // výfuk

        // Odtoková stoka pryč od budovy.
        c.FillRect(21, 22, 9, 3, new Color(78, 112, 128));
        c.FillRect(21, 26, 9, 1, new Color(96, 110, 86));
    }

    /// <summary>Lesní správa: srub s vysazenými řádky a mladým stromkem u cesty.</summary>
    private static void ForestryOffice(PixelCanvas c)
    {
        c.FillRect(4, 17, 14, 13, new Color(126, 98, 64));
        c.FillTriangle(2f, 17f, 20f, 17f, 11f, 8f, new Color(74, 96, 60));
        c.FillRect(9, 24, 4, 6, new Color(88, 66, 44));

        // Vysazené řádky za budovou.
        for (int i = 0; i < 3; i++)
        {
            int x = 21 + i % 2 * 5;
            int y = 14 + i * 6;
            c.FillRect(x, y + 3, 1, 3, new Color(104, 80, 50));
            c.FillTriangle(x - 2.5f, y + 3f, x + 3.5f, y + 3f, x + 0.5f, y - 2f, new Color(76, 136, 68));
        }
    }

    /// <summary>Poldrový mlýn: čerpací mlýn na hrázi, za ní vysušená zem.</summary>
    private static void PolderMill(PixelCanvas c)
    {
        c.FillRect(18, 22, 12, 8, new Color(96, 148, 186));    // voda za hrází
        c.FillRect(2, 20, 28, 2, new Color(122, 110, 78));     // hráz

        c.FillRect(9, 12, 9, 10, new Color(198, 186, 148));    // tělo mlýna
        c.FillTriangle(7f, 12f, 20f, 12f, 13f, 6f, new Color(128, 92, 60));
        c.FillRect(12, 17, 3, 5, new Color(92, 70, 46));

        // Lopatky.
        c.FillRect(12, 1, 2, 12, new Color(112, 86, 52));
        c.FillRect(7, 6, 12, 2, new Color(112, 86, 52));

        // Odvodňovací šnek do kanálu.
        c.FillRect(18, 19, 6, 2, new Color(150, 140, 110));
    }

    // ----- doly a hutě -----

    private static void MineShaft(PixelCanvas c, Color ore)
    {
        c.FillRect(6, 20, 20, 10, new Color(104, 96, 88)); // podezdívka
        // Těžní věž.
        c.FillTriangle(10f, 20f, 22f, 20f, 16f, 6f, new Color(120, 96, 66));
        c.FillRect(15, 6, 3, 6, new Color(96, 76, 52));
        c.FillCircle(16.5f, 7f, 2.5f, new Color(70, 62, 54)); // kladka
        // Vytěžená ruda na hromádce.
        c.FillCircle(9f, 27f, 3f, ore);
        c.FillCircle(23f, 27f, 2.4f, ore);
    }

    private static void Furnace(PixelCanvas c, Color glow)
    {
        c.FillRect(8, 14, 16, 16, new Color(104, 92, 84));
        c.FillTriangle(8f, 14f, 24f, 14f, 16f, 8f, new Color(84, 74, 68));
        c.FillRect(12, 20, 8, 8, new Color(48, 40, 36)); // ústí
        c.FillCircle(16f, 25f, 3.2f, glow);              // žhavá tavenina
        c.FillRect(6, 10, 3, 12, new Color(96, 88, 80));  // komín
        c.FillRect(23, 10, 3, 12, new Color(96, 88, 80));
    }

    private static void Smithy(PixelCanvas c, Color metal)
    {
        c.FillRect(5, 16, 22, 14, new Color(126, 104, 88));
        c.FillTriangle(3f, 16f, 29f, 16f, 16f, 8f, new Color(96, 78, 64));
        c.FillRect(11, 21, 10, 9, new Color(52, 44, 40)); // otevřená kovárna
        c.FillCircle(16f, 26f, 3f, new Color(232, 140, 60)); // výheň
        c.FillRect(22, 18, 5, 4, metal);                  // hotové výrobky
        c.FillRect(6, 9, 3, 8, new Color(104, 96, 88));
    }

    private static void SteelMill(PixelCanvas c)
    {
        c.FillRect(3, 15, 26, 15, new Color(112, 116, 124));
        c.FillRect(3, 12, 26, 4, new Color(88, 92, 100));
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(6 + i * 9, 4, 4, 9, new Color(96, 100, 108)); // komíny
            c.FillCircle(8f + i * 9, 3f, 2.6f, new Color(120, 120, 126) * 0.55f);
        }

        c.FillRect(8, 22, 16, 5, new Color(226, 132, 58)); // rozžhavená ocel
    }

    // ----- průmysl a energie -----

    private static void Factory(PixelCanvas c)
    {
        c.FillRect(4, 16, 24, 14, new Color(132, 128, 136));
        // Pilovitá střecha — typický tvar továrny.
        for (int i = 0; i < 4; i++)
        {
            c.FillTriangle(4f + i * 6, 16f, 10f + i * 6, 16f, 4f + i * 6, 10f, new Color(104, 100, 110));
            c.FillRect(5 + i * 6, 12, 3, 4, new Color(150, 205, 225));
        }

        c.FillRect(12, 22, 8, 8, new Color(88, 92, 100));
        c.FillRect(24, 6, 4, 11, new Color(110, 106, 114));
    }

    private static void MachineShop(PixelCanvas c)
    {
        c.FillRect(5, 15, 22, 15, new Color(140, 136, 130));
        c.FillRect(5, 12, 22, 4, new Color(108, 104, 100));
        c.FillCircle(16f, 21f, 6f, new Color(96, 100, 108)); // velké ozubené kolo
        c.FillCircle(16f, 21f, 3f, new Color(150, 154, 162));
        for (int i = 0; i < 6; i++)
        {
            float angle = i * MathF.PI / 3f;
            c.FillRect((int)(16 + MathF.Cos(angle) * 7) - 1, (int)(21 + MathF.Sin(angle) * 7) - 1, 3, 3,
                new Color(96, 100, 108));
        }
    }

    private static void PowerPlant(PixelCanvas c)
    {
        c.FillRect(4, 18, 24, 12, new Color(118, 114, 112));
        // Dvě chladicí věže (užší nahoře).
        c.FillTriangle(6f, 18f, 14f, 18f, 10f, 6f, new Color(148, 144, 142));
        c.FillTriangle(18f, 18f, 26f, 18f, 22f, 6f, new Color(148, 144, 142));
        c.FillCircle(10f, 5f, 3f, new Color(200, 200, 205) * 0.5f); // pára
        c.FillCircle(22f, 4f, 2.6f, new Color(200, 200, 205) * 0.4f);
        c.FillRect(12, 24, 8, 6, new Color(70, 68, 66));
    }

    /// <summary>
    /// Solární pole: řady nakloněných panelů na stojanech.
    ///
    /// <para>Dřív to byly tři ploché trojúhelníky, ze kterých nešlo poznat, co
    /// to je. Panel má rám, odlesk a stojan — tím teprve vypadá jako panel.</para>
    /// </summary>
    private static void SolarArray(PixelCanvas c)
    {
        c.FillRect(1, 27, 30, 4, new Color(104, 106, 102)); // štěrkové lože

        for (int row = 0; row < 2; row++)
        {
            int baseY = 20 + row * 7;
            for (int i = 0; i < 3; i++)
            {
                int x = 3 + i * 10;

                // Stojan pod panelem.
                c.FillRect(x + 2, baseY, 2, 5, new Color(88, 90, 94));
                c.FillRect(x + 6, baseY, 2, 5, new Color(88, 90, 94));

                // Naklonění panelu: tmavší spodek, světlejší horní hrana.
                c.FillTriangle(x, baseY + 1f, x + 9f, baseY + 1f, x + 9f, baseY - 6f,
                    new Color(46, 74, 122));
                c.FillTriangle(x, baseY + 1f, x + 9f, baseY - 6f, x + 1f, baseY - 4f,
                    new Color(72, 118, 184));

                // Odlesk na skle — bez něj je panel jen modrý klín.
                c.FillTriangle(x + 4f, baseY - 1f, x + 8f, baseY - 5f, x + 8f, baseY - 2f,
                    new Color(140, 190, 240));
            }
        }
    }

    private static void FusionPlant(PixelCanvas c)
    {
        c.FillRect(5, 17, 22, 13, new Color(126, 132, 142));
        c.FillCircle(16f, 15f, 8f, new Color(96, 104, 118)); // torus
        c.FillCircle(16f, 15f, 5f, new Color(120, 220, 240));
        c.FillCircle(16f, 15f, 2.4f, new Color(240, 252, 255)); // plazma
        c.FillRect(6, 24, 5, 6, new Color(96, 100, 108));
        c.FillRect(21, 24, 5, 6, new Color(96, 100, 108));
    }

    private static void TechPlant(PixelCanvas c, Color accent)
    {
        c.FillRect(4, 14, 24, 16, new Color(146, 150, 158));
        c.FillRect(4, 11, 24, 4, new Color(112, 118, 128));
        // Čisté prostory za prosklením.
        for (int i = 0; i < 4; i++)
        {
            c.FillRect(6 + i * 6, 17, 4, 6, accent);
        }

        c.FillRect(13, 25, 6, 5, new Color(96, 100, 110));
        c.FillRect(25, 6, 2, 6, accent); // anténa
    }

    private static void RoboticsLab(PixelCanvas c)
    {
        c.FillRect(5, 15, 22, 15, new Color(150, 154, 160));
        c.FillRect(5, 12, 22, 4, new Color(112, 116, 124));
        // Robotické rameno.
        c.FillRect(11, 18, 3, 9, new Color(96, 100, 108));
        c.FillRect(11, 18, 10, 3, new Color(96, 100, 108));
        c.FillCircle(21f, 20f, 2.4f, new Color(232, 140, 60));
        c.FillRect(18, 25, 8, 5, new Color(120, 200, 190));
    }

    private static void Hydroponics(PixelCanvas c)
    {
        c.FillRect(4, 16, 24, 14, new Color(180, 200, 210) * 0.85f); // skleník
        c.FillTriangle(4f, 16f, 28f, 16f, 16f, 8f, new Color(200, 220, 230) * 0.8f);
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(7, 20 + i * 4, 18, 2, new Color(80, 170, 90)); // patra sazenic
        }
    }

    // ----- bydlení pozdních ér -----

    /// <summary>
    /// Věžák na vysokém plátně: podnož, tělo s patry oken a plochá střecha
    /// s atikou.
    ///
    /// <para><b>Proč vlastní kresba místo natažené staré:</b> starý
    /// <see cref="Tower"/> se vešel do čtverce, takže „šest pater" byly tři
    /// pruhy oken nad sebou. Na dvojnásob vysokém plátně jde nakreslit dům,
    /// který opravdu má patra — a právě počet pater je to jediné, čím se
    /// ve dvourozměrné scéně řekne, že je něco vysoké.</para>
    ///
    /// <para>Světlo zleva shora jako všude jinde: levá stěna je světlejší,
    /// pravá ustupuje do stínu. Bez toho by věž byla plochý obdélník s okny.</para>
    /// </summary>
    private static void TallTower(PixelCanvas c, Color wall, int floors)
    {
        int w = c.Width;
        int h = c.Height;
        int margin = Math.Max(1, w / 8);
        int bodyWidth = w - 2 * margin;
        int top = Math.Max(1, h / 12);
        int baseHeight = Math.Max(2, h / 14);
        int bodyBottom = h - baseHeight;

        var lit = Shade(wall, 1.12f);
        var shade = Shade(wall, 0.78f);

        // Tělo, a přes ně světlá levá a tmavá pravá třetina — z toho je hrana.
        c.FillRect(margin, top, bodyWidth, bodyBottom - top, wall);
        c.FillRect(margin, top, Math.Max(1, bodyWidth / 3), bodyBottom - top, lit);
        c.FillRect(margin + bodyWidth - Math.Max(1, bodyWidth / 4), top,
            Math.Max(1, bodyWidth / 4), bodyBottom - top, shade);

        // Atika: světlá čára na okraji střechy. Bez ní střecha splývá se stěnou.
        c.FillRect(margin - 1, top - 1, bodyWidth + 2, 2, Shade(wall, 1.3f));

        // Podnož je širší a tmavší — dům tím dosedne na zem.
        c.FillRect(Math.Max(0, margin - 2), bodyBottom, bodyWidth + 4, baseHeight, Shade(wall, 0.62f));

        // Okna po patrech. Rozteč se dopočítá z počtu pater, takže sedí na
        // jakkoli vysoké plátno.
        int usable = bodyBottom - top - 3;
        int step = Math.Max(2, usable / Math.Max(1, floors));
        var glass = new Color(92, 110, 134);
        var lightUp = new Color(214, 196, 132);

        for (int floor = 0; floor < floors; floor++)
        {
            int y = top + 2 + floor * step;
            if (y + 1 >= bodyBottom)
            {
                break;
            }

            for (int x = margin + 1; x < margin + bodyWidth - 1; x += 3)
            {
                // Pár oken svítí. Tichá pravidelnost vypadá jako mřížka, ne dům.
                bool onFire = ((x * 7 + floor * 13) % 5) == 0;
                c.Window(x, y, 2, Math.Max(1, step - 1), onFire ? lightUp : glass);
            }
        }
    }

    /// <summary>Tatáž barva světlejší nebo tmavší. Násobení drží odstín, míchání s bílou ho vybledne.</summary>
    private static Color Shade(Color color, float factor) => new(
        Math.Clamp((int)(color.R * factor), 0, 255),
        Math.Clamp((int)(color.G * factor), 0, 255),
        Math.Clamp((int)(color.B * factor), 0, 255),
        color.A);

    private static void Tower(PixelCanvas c, Color wall, int floors)
    {
        int height = 4 + floors * 4;
        int top = 30 - height;
        c.FillRect(8, top, 16, height, wall);
        c.FillRect(8, top - 2, 16, 3, wall * 0.8f); // atika
        for (int f = 0; f < floors; f++)
        {
            int y = top + 2 + f * 4;
            c.Window(10, y, 4, 2, new Color(150, 205, 225));
            c.Window(18, y, 4, 2, new Color(150, 205, 225));
        }

        c.FillRect(14, 26, 4, 4, new Color(88, 84, 80)); // vchod
    }

    /// <summary>Arkologie: stupňovitá pyramida se zelenými terasami.</summary>
    private static void Arcology(PixelCanvas c)
    {
        c.FillTriangle(2f, 62f, 62f, 62f, 32f, 4f, new Color(150, 158, 168));
        c.FillTriangle(10f, 62f, 54f, 62f, 32f, 12f, new Color(168, 176, 186));

        // Terasy se zelení a pásem oken pod každou — soběstačné město v domě.
        for (int i = 0; i < 7; i++)
        {
            int y = 56 - i * 7;
            int half = 26 - i * 3;
            c.FillRect(32 - half, y, half * 2, 3, new Color(90, 170, 110));
            c.FillRect(32 - half + 2, y + 3, half * 2 - 4, 2, new Color(196, 216, 236));
        }

        c.FillCircle(32f, 8f, 5f, new Color(180, 230, 255));
        c.FillCircle(32f, 8f, 2.4f, new Color(240, 250, 255));
        c.FillRect(2, 60, 60, 3, new Color(112, 118, 128)); // podnož
    }

    // ----- voda a doprava -----

    private static void Harbor(PixelCanvas c)
    {
        c.FillRect(3, 22, 26, 4, new Color(140, 128, 110)); // molo
        c.FillRect(6, 26, 2, 5, new Color(112, 96, 74));
        c.FillRect(24, 26, 2, 5, new Color(112, 96, 74));
        c.FillRect(8, 12, 12, 10, new Color(158, 132, 96));  // skladiště
        c.FillTriangle(6f, 12f, 22f, 12f, 14f, 6f, new Color(120, 96, 68));
        // Plachetnice u mola.
        c.FillRect(22, 18, 7, 3, new Color(120, 88, 60));
        c.FillRect(25, 10, 1, 8, new Color(96, 76, 52));
        c.FillTriangle(26f, 10f, 26f, 17f, 30f, 16f, new Color(235, 235, 230));
    }

    private static void Fishery(PixelCanvas c)
    {
        c.FillRect(5, 16, 22, 12, new Color(150, 152, 156));
        c.FillRect(5, 13, 22, 4, new Color(110, 114, 120));
        c.FillRect(4, 28, 24, 3, new Color(130, 118, 100)); // rampa
        // Ryby v přepravkách.
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(8 + i * 6, 20, 5, 4, new Color(120, 170, 190));
            c.FillCircle(10.5f + i * 6, 22f, 1.2f, new Color(220, 225, 230));
        }
    }

    private static void DeepSeaPort(PixelCanvas c)
    {
        c.FillRect(2, 24, 28, 5, new Color(126, 126, 130)); // betonové nábřeží
        // Portálový jeřáb.
        c.FillRect(7, 8, 2, 16, new Color(220, 140, 50));
        c.FillRect(21, 8, 2, 16, new Color(220, 140, 50));
        c.FillRect(6, 6, 18, 3, new Color(220, 140, 50));
        c.FillRect(14, 9, 2, 7, new Color(150, 150, 154)); // lano
        c.FillRect(12, 16, 7, 5, new Color(80, 140, 180));  // kontejner
        c.FillRect(2, 19, 6, 4, new Color(180, 90, 70));
    }

    /// <summary>Letiště: dráha, letadlo a u toho velkého i terminál s věží.</summary>
    private static void Airfield(PixelCanvas c, bool big)
    {
        c.FillRect(2, 38, 60, 18, new Color(96, 98, 104)); // dráha
        c.FillRect(2, 38, 60, 2, new Color(112, 114, 120));
        for (int i = 0; i < 7; i++)
        {
            c.FillRect(6 + i * 8, 46, 5, 3, new Color(220, 220, 210)); // středová čára
        }

        var body = big ? new Color(230, 232, 236) : new Color(200, 200, 190);
        var trim = big ? new Color(80, 120, 170) : new Color(120, 122, 116);

        // Letadlo shora: trup, křídla, ocasní plochy.
        c.FillRect(20, 20, 26, 8, body);
        c.FillTriangle(46f, 20f, 46f, 28f, 60f, 24f, body);        // příď
        c.FillTriangle(24f, 20f, 38f, 20f, 30f, 6f, body);         // levé křídlo
        c.FillTriangle(24f, 28f, 38f, 28f, 30f, 42f, body);        // pravé křídlo
        c.FillTriangle(20f, 20f, 26f, 20f, 22f, 12f, trim);        // ocas
        c.FillTriangle(20f, 28f, 26f, 28f, 22f, 36f, trim);
        c.FillRect(42, 22, 5, 4, new Color(120, 170, 210));        // kabina

        if (big)
        {
            c.FillRect(2, 8, 14, 28, new Color(150, 154, 162));    // terminál
            c.FillRect(2, 8, 14, 3, new Color(178, 182, 190));
            for (int i = 0; i < 4; i++)
            {
                c.FillRect(4, 14 + i * 6, 10, 3, new Color(196, 214, 232));
            }

            c.FillRect(6, 0, 5, 10, new Color(120, 124, 132));     // řídicí věž
            c.FillRect(4, 0, 9, 4, new Color(150, 154, 162));
            c.FillCircle(8.5f, 2f, 1.6f, new Color(230, 200, 120));
        }
    }


    // ----- megastavby -----

    /// <summary>
    /// Megastruktury se kreslí na větší plátno než ostatní budovy.
    ///
    /// <para>Proč: stojí na šesti až sedmi dlaždicích, tedy přes sto pixelů
    /// obrazovky. Kdyby se kreslily na týchž 32×32 jako chalupa, roztáhly by se
    /// na trojnásobek a z detailu by byly kostky. Konec hry má vypadat líp než
    /// začátek, ne hůř.</para>
    /// </summary>
    public const int MegaSpriteSize = 96;

    /// <summary>
    /// Plátno pro budovy o třech až pěti dlaždicích.
    ///
    /// <para>Mezi chalupou a megastrukturou je celá řada staveb, které se
    /// kreslily na týchž 32×32 jako bouda a roztáhly se na dvojnásobek až
    /// trojnásobek. Katedrála, letiště ani jaderná elektrárna pak nevypadaly
    /// jako velké budovy, ale jako rozmazané malé.</para>
    /// </summary>
    public const int BigSpriteSize = 64;

    /// <summary>Městská věž: štíhlý jehlan s pásy oken a majákem na špici.</summary>
    private static void MegacitySpire(PixelCanvas c)
    {
        // Podnož: široká deska, ze které věž roste. Bez ní vypadal jehlan,
        // jako by stál na špičce.
        c.FillRect(14, 84, 68, 10, new Color(84, 92, 106));
        c.FillRect(18, 80, 60, 5, new Color(102, 112, 128));

        c.FillTriangle(20f, 84f, 76f, 84f, 48f, 6f, new Color(120, 132, 150));
        c.FillTriangle(30f, 84f, 66f, 84f, 48f, 14f, new Color(150, 164, 182));
        c.FillTriangle(42f, 84f, 54f, 84f, 48f, 20f, new Color(178, 192, 208));

        // Pásy oken se s výškou zužují spolu s věží — rovné pruhy by z jehlanu
        // udělaly krabici pomalovanou čárami.
        for (int i = 0; i < 13; i++)
        {
            int y = 78 - i * 5;
            int half = 3 + (i * 22) / 13;
            c.FillRect(48 - half, y, half * 2, 2, new Color(190, 225, 245));
        }

        c.FillCircle(48f, 8f, 4.5f, new Color(255, 220, 120));
        c.FillCircle(48f, 8f, 2.2f, new Color(255, 250, 220));
    }

    /// <summary>Velká burza: mramorový chrám obchodu s podloubím.</summary>
    private static void GrandExchange(PixelCanvas c)
    {
        c.FillRect(10, 40, 76, 48, new Color(196, 186, 164));
        c.FillTriangle(4f, 42f, 92f, 42f, 48f, 12f, new Color(168, 156, 134));
        c.FillTriangle(12f, 40f, 84f, 40f, 48f, 20f, new Color(206, 196, 176));

        // Sloupoví: každý sloup má hlavici i patku, jinak to jsou jen pruhy.
        for (int i = 0; i < 7; i++)
        {
            int x = 14 + i * 11;
            c.FillRect(x, 48, 7, 34, new Color(226, 218, 200));
            c.FillRect(x - 1, 45, 9, 4, new Color(238, 232, 216));
            c.FillRect(x - 1, 80, 9, 3, new Color(206, 198, 180));
        }

        c.FillRect(8, 84, 80, 4, new Color(150, 140, 122));
        c.FillRect(4, 88, 88, 5, new Color(132, 124, 108));
        c.FillCircle(48f, 26f, 5f, new Color(228, 196, 96)); // znak nad vchodem
    }

    /// <summary>Orbitální prstenec: kotvící stožár a prstenec nad městem.</summary>
    private static void OrbitalRing(PixelCanvas c)
    {
        c.FillRect(38, 52, 20, 42, new Color(96, 100, 110)); // pata stožáru
        c.FillRect(42, 30, 12, 30, new Color(150, 154, 162));
        c.FillRect(30, 86, 36, 8, new Color(74, 78, 88));

        // Prstenec: mezikruží se udělá tak, že se plný kruh vykrojí barvou
        // pozadí — PixelCanvas jiný způsob nemá.
        c.FillCircle(48f, 34f, 42f, new Color(110, 130, 160));
        c.FillCircle(48f, 34f, 36f, Color.Transparent);
        c.FillCircle(48f, 34f, 39f, new Color(150, 172, 200));
        c.FillCircle(48f, 34f, 37f, Color.Transparent);

        // Moduly rozsazené po obvodu — bez nich je to jen kroužek.
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.Tau / 8f;
            c.FillCircle(48f + MathF.Cos(angle) * 39f, 34f + MathF.Sin(angle) * 39f, 3.4f,
                new Color(255, 235, 160));
        }

        c.FillCircle(48f, 34f, 8f, new Color(180, 220, 245));
        c.FillCircle(48f, 34f, 4f, new Color(240, 250, 255));
    }

    /// <summary>Urychlovač částic: zapuštěný prstenec se svítící drahou uvnitř.</summary>
    private static void ParticleAccelerator(PixelCanvas c)
    {
        c.FillCircle(48f, 50f, 44f, new Color(58, 66, 72));
        c.FillCircle(48f, 50f, 38f, new Color(88, 98, 104));
        c.FillCircle(48f, 50f, 30f, new Color(46, 54, 60));

        // Svítící dráha uvnitř prstence — to je ta věc, kvůli které se tam kouká.
        c.FillCircle(48f, 50f, 24f, new Color(127, 227, 196));
        c.FillCircle(48f, 50f, 19f, new Color(24, 32, 38));

        // Injektory po obvodu, každý s ústím.
        for (int i = 0; i < 4; i++)
        {
            float angle = i * MathF.Tau / 4f;
            float x = 48f + MathF.Cos(angle) * 40f;
            float y = 50f + MathF.Sin(angle) * 40f;
            c.FillCircle(x, y, 7f, new Color(120, 132, 138));
            c.FillCircle(x, y, 3.2f, new Color(190, 255, 235));
        }

        c.FillRect(40, 4, 16, 14, new Color(120, 132, 138)); // hala nahoře
        c.FillRect(43, 8, 10, 6, new Color(168, 180, 188));
    }

    /// <summary>Fúzní maják: štíhlá věž s žhnoucím jádrem na vrcholu.</summary>
    private static void FusionBeacon(PixelCanvas c)
    {
        c.FillRect(14, 84, 68, 10, new Color(62, 66, 74));
        c.FillTriangle(24f, 86f, 72f, 86f, 48f, 18f, new Color(74, 78, 88));
        c.FillTriangle(32f, 86f, 64f, 86f, 48f, 26f, new Color(104, 110, 122));

        // Chladicí žebra po stranách — dávají věži šířku a měřítko.
        for (int i = 0; i < 5; i++)
        {
            int y = 74 - i * 11;
            int half = 8 + i;
            c.FillRect(48 - half, y, half * 2, 3, new Color(126, 132, 146));
        }

        // Jádro nahoře: tři vrstvy, ať vypadá rozpálené zevnitř.
        c.FillCircle(48f, 20f, 15f, new Color(255, 190, 96) * 0.45f);
        c.FillCircle(48f, 20f, 11f, new Color(255, 217, 138));
        c.FillCircle(48f, 20f, 5.5f, new Color(255, 252, 226));
    }

    /// <summary>Světová huť: masiv s roztaveným jádrem a dvěma komíny.</summary>
    private static void WorldForge(PixelCanvas c)
    {
        c.FillRect(6, 46, 84, 46, new Color(96, 92, 96));
        c.FillTriangle(4f, 48f, 92f, 48f, 48f, 20f, new Color(72, 68, 72));
        c.FillRect(6, 88, 84, 6, new Color(58, 56, 60));

        // Ústí pece: tři vrstvy od tmavého okraje ke žhavému středu.
        c.FillCircle(48f, 64f, 22f, new Color(140, 60, 30));
        c.FillCircle(48f, 64f, 17f, new Color(232, 120, 50));
        c.FillCircle(48f, 64f, 9f, new Color(255, 220, 140));

        // Komíny s kouřem.
        c.FillRect(12, 12, 12, 36, new Color(88, 84, 88));
        c.FillRect(72, 12, 12, 36, new Color(88, 84, 88));
        c.FillRect(10, 8, 16, 6, new Color(104, 100, 104));
        c.FillRect(70, 8, 16, 6, new Color(104, 100, 104));
        c.FillCircle(18f, 4f, 6f, new Color(150, 140, 140) * 0.5f);
        c.FillCircle(78f, 3f, 5f, new Color(150, 140, 140) * 0.45f);

        // Odlévací žlaby ven z huti — teče z ní to, co vyrábí.
        c.FillRect(6, 78, 84, 3, new Color(232, 140, 60));
    }

    /// <summary>Kosmodrom: rampa, obslužná věž a raketa na startu.</summary>
    private static void Spaceport(PixelCanvas c)
    {
        c.FillRect(6, 76, 84, 16, new Color(110, 112, 118)); // rampa
        c.FillRect(6, 88, 84, 5, new Color(84, 86, 92));

        // Plamenový kanál pod raketou.
        c.FillRect(38, 76, 20, 10, new Color(58, 58, 62));

        // Obslužná věž s plošinami.
        c.FillRect(14, 20, 12, 58, new Color(140, 142, 148));
        for (int i = 0; i < 5; i++)
        {
            c.FillRect(12, 30 + i * 11, 24, 3, new Color(116, 118, 124));
        }

        // Raketa.
        c.FillRect(38, 22, 20, 56, new Color(226, 228, 232));
        c.FillRect(38, 22, 6, 56, new Color(198, 200, 206)); // stín na boku
        c.FillTriangle(38f, 24f, 58f, 24f, 48f, 2f, new Color(200, 80, 70)); // špička
        c.FillTriangle(38f, 60f, 38f, 78f, 26f, 78f, new Color(200, 80, 70)); // stabilizátory
        c.FillTriangle(58f, 60f, 58f, 78f, 70f, 78f, new Color(200, 80, 70));
        c.FillCircle(48f, 40f, 5.5f, new Color(120, 190, 230)); // okénko
        c.FillCircle(48f, 40f, 2.5f, new Color(210, 240, 255));
        c.FillRect(38, 52, 20, 3, new Color(180, 182, 188));
    }

    // ----- ikony pozdějších surovin -----

    /// <summary>Ruda: hrubé kusy kamene s barevnou žílou.</summary>
    // ----- podmoří -----

    /// <summary>Barva obrysu podmořských staveb — světlá, ať je vidět proti tmavé vodě.</summary>
    private static readonly Color SubseaTrim = new(150, 214, 226);

    /// <summary>Stoupající bublinky. Společná značka „tohle je pod hladinou".</summary>
    private static void Bubbles(PixelCanvas c, float x)
    {
        c.FillCircle(x, 6f, 1.6f, new Color(200, 236, 244) * 0.85f);
        c.FillCircle(x + 3f, 3f, 1.1f, new Color(200, 236, 244) * 0.7f);
        c.FillCircle(x - 2f, 2f, 0.8f, new Color(200, 236, 244) * 0.55f);
    }

    /// <summary>Řasová farma: lana ode dna vzhůru, na nich pásy chaluh.</summary>
    private static void KelpFarm(PixelCanvas c)
    {
        c.FillRect(4, 27, 24, 3, new Color(96, 92, 82)); // kotevní rám na dně
        for (int i = 0; i < 4; i++)
        {
            int x = 6 + i * 6;
            c.FillRect(x, 10, 1, 17, new Color(120, 116, 104)); // lano
            c.FillCircle(x + 0.5f, 13f, 2.6f, new Color(63, 122, 74));
            c.FillCircle(x + 0.5f, 18f, 3f, new Color(74, 138, 82));
            c.FillCircle(x + 0.5f, 23f, 2.4f, new Color(56, 106, 66));
        }

        Bubbles(c, 16f);
    }

    /// <summary>Sádky: kruhová klec s rybami a lávkou po obvodu.</summary>
    private static void FishPen(PixelCanvas c)
    {
        c.FillCircle(16f, 19f, 11f, new Color(46, 96, 112) * 0.8f);
        c.FillCircle(16f, 19f, 9f, new Color(38, 82, 98) * 0.7f);

        // Obruč klece.
        for (int angle = 0; angle < 360; angle += 30)
        {
            double radians = angle * Math.PI / 180.0;
            c.FillCircle(16f + (float)(Math.Cos(radians) * 10.5), 19f + (float)(Math.Sin(radians) * 10.5), 1.1f, SubseaTrim);
        }

        // Ryby uvnitř.
        c.FillCircle(13f, 17f, 2f, new Color(196, 208, 216));
        c.FillTriangle(10f, 15.5f, 10f, 18.5f, 12f, 17f, new Color(196, 208, 216));
        c.FillCircle(19f, 22f, 1.7f, new Color(170, 186, 198));
        c.FillTriangle(22f, 20.8f, 22f, 23.2f, 20f, 22f, new Color(170, 186, 198));

        Bubbles(c, 22f);
    }

    /// <summary>Sběrač konkrecí: pásový podvozek a sací hlava těsně nad dnem.</summary>
    private static void NoduleHarvester(PixelCanvas c)
    {
        c.FillRect(3, 28, 26, 2, new Color(78, 70, 60)); // rozrytá stopa ve dně
        c.FillRect(6, 20, 20, 7, new Color(122, 108, 92)); // pásy
        for (int i = 0; i < 5; i++)
        {
            c.FillRect(7 + i * 4, 21, 2, 5, new Color(88, 78, 68));
        }

        c.FillRect(9, 12, 14, 8, new Color(158, 142, 118)); // tělo
        c.FillRect(9, 12, 14, 2, SubseaTrim * 0.8f);
        c.FillRect(22, 22, 7, 3, new Color(140, 126, 106)); // sací hubice
        c.FillCircle(28f, 25f, 2f, new Color(96, 84, 70));

        // Vysbírané konkrece na hromádce.
        c.FillCircle(5f, 25f, 1.6f, new Color(91, 75, 58));
        c.FillCircle(8f, 26f, 1.2f, new Color(108, 90, 70));

        Bubbles(c, 12f);
    }

    /// <summary>Elektrárna u průduchu: černý komín, oblak a turbína nad ním.</summary>
    private static void VentGenerator(PixelCanvas c)
    {
        c.FillRect(2, 27, 28, 3, new Color(70, 62, 58)); // čedičové dno
        c.FillTriangle(10f, 27f, 20f, 27f, 15f, 14f, new Color(58, 50, 48)); // komín
        c.FillCircle(15f, 13f, 3.4f, new Color(72, 46, 42));

        // Horký oblak — proto tu ta elektrárna stojí.
        c.FillCircle(15f, 8f, 4.2f, new Color(196, 118, 88) * 0.75f);
        c.FillCircle(19f, 5f, 3f, new Color(214, 140, 104) * 0.6f);
        c.FillCircle(11f, 4f, 2.4f, new Color(214, 140, 104) * 0.45f);

        // Turbína na patce vedle komína.
        c.FillRect(22, 18, 7, 9, new Color(148, 152, 158));
        c.FillRect(22, 18, 7, 2, SubseaTrim);
        c.FillCircle(25.5f, 22.5f, 2.2f, new Color(96, 102, 110));
    }

    /// <summary>Hlubinná huť: tlakový trup s rozžhaveným okem pece.</summary>
    private static void DeepSmelter(PixelCanvas c)
    {
        c.FillRect(2, 27, 28, 3, new Color(84, 76, 66));
        c.FillRect(5, 11, 22, 16, new Color(122, 112, 100)); // trup
        c.FillRect(5, 11, 22, 2, SubseaTrim * 0.85f);
        c.FillRect(5, 25, 22, 2, new Color(88, 80, 72));

        // Otvor pece — jediné teplé místo obrázku, aby bylo poznat, že se taví.
        c.FillRect(11, 16, 10, 7, new Color(60, 46, 40));
        c.FillRect(12, 17, 8, 5, new Color(228, 132, 62));
        c.FillRect(13, 18, 6, 3, new Color(250, 196, 120));

        c.FillRect(8, 5, 3, 6, new Color(104, 96, 88));  // výfuk
        c.FillRect(21, 5, 3, 6, new Color(104, 96, 88));
        Bubbles(c, 9.5f);
        Bubbles(c, 22.5f);
    }

    /// <summary>Obytný dóm: prosklená kupole s okny a spojovacím tunelem.</summary>
    private static void SeaDome(PixelCanvas c)
    {
        c.FillRect(2, 27, 28, 3, new Color(88, 84, 76)); // dno
        c.FillRect(4, 23, 24, 4, new Color(126, 124, 120)); // patka

        c.FillCircle(16f, 22f, 12f, SubseaTrim * 0.45f);   // sklo
        c.FillCircle(16f, 22f, 10f, new Color(96, 146, 164) * 0.6f);

        // Žebra kupole.
        c.FillRect(15, 10, 2, 13, SubseaTrim * 0.8f);
        c.FillTriangle(6f, 22f, 26f, 22f, 16f, 10f, SubseaTrim * 0.18f);

        // Rozsvícená okna — tady někdo bydlí.
        c.FillRect(10, 18, 3, 3, new Color(246, 216, 150));
        c.FillRect(19, 18, 3, 3, new Color(246, 216, 150));
        c.FillRect(14, 14, 4, 3, new Color(246, 226, 176));

        c.FillRect(0, 24, 5, 3, new Color(118, 116, 112)); // tunel k dalšímu dómu
        Bubbles(c, 27f);
    }

    /// <summary>Řasy: tři listy chaluhy s bublinkami vzduchového měchýře.</summary>
    private static void KelpIcon(PixelCanvas c)
    {
        c.FillRect(11, 6, 2, 14, new Color(52, 96, 60));
        c.FillCircle(8f, 10f, 3.2f, new Color(74, 138, 82));
        c.FillCircle(16f, 13f, 3.6f, new Color(63, 122, 74));
        c.FillCircle(9f, 16f, 3f, new Color(84, 152, 90));
        c.FillCircle(15f, 8f, 1.4f, new Color(196, 224, 172)); // měchýř
    }

    /// <summary>Konkrece: tmavé hrudky s kovovým leskem.</summary>
    private static void NodulesIcon(PixelCanvas c)
    {
        c.FillCircle(9f, 15f, 5.5f, new Color(72, 60, 48));
        c.FillCircle(16f, 12f, 4.5f, new Color(88, 74, 58));
        c.FillCircle(13f, 18f, 3.5f, new Color(64, 54, 44));
        c.FillCircle(7.5f, 13f, 1.6f, new Color(134, 118, 92)); // lesk
        c.FillCircle(15f, 10.5f, 1.3f, new Color(148, 130, 100));
    }

    /// <summary>Sklo: tabule s odleskem, lehce modrozelená.</summary>
    private static void GlassIcon(PixelCanvas c)
    {
        c.FillRect(6, 5, 12, 15, new Color(120, 190, 204));
        c.FillRect(7, 6, 10, 13, new Color(168, 220, 230));
        c.FillRect(8, 7, 2, 9, new Color(236, 250, 252));   // odlesk
        c.FillRect(12, 8, 1, 4, new Color(236, 250, 252));
        c.FillRect(6, 19, 12, 1, new Color(84, 140, 156));  // hrana
    }

    /// <summary>Broušený krystal (Mráz): ledově modrý briliant s plôškami.</summary>
    private static void CutCrystalIcon(PixelCanvas c)
    {
        c.FillTriangle(4, 10, 20, 10, 12, 21, new Color(96, 168, 212));   // spodek
        c.FillTriangle(12, 10, 20, 10, 12, 21, new Color(72, 136, 184));  // stín
        c.FillRect(7, 6, 10, 4, new Color(184, 232, 255));                // tabulka
        c.FillTriangle(4, 10, 7, 6, 7, 10, new Color(150, 210, 240));
        c.FillTriangle(17, 6, 20, 10, 17, 10, new Color(120, 190, 228));
        c.FillRect(9, 7, 2, 2, new Color(244, 252, 255));                 // odlesk
    }

    /// <summary>Perly (Souostroví): tři perleťové kuličky v mušli.</summary>
    private static void PearlsIcon(PixelCanvas c)
    {
        c.FillCircle(12f, 17f, 8f, new Color(214, 170, 150));   // mušle
        c.FillCircle(12f, 17f, 6.5f, new Color(236, 204, 190));
        c.FillCircle(9f, 15f, 2.6f, new Color(238, 232, 244));
        c.FillCircle(15f, 15f, 2.6f, new Color(238, 232, 244));
        c.FillCircle(12f, 18.5f, 2.6f, new Color(226, 220, 236));
        c.FillRect(8, 14, 1, 1, Color.White);
        c.FillRect(14, 14, 1, 1, Color.White);
        c.FillRect(11, 17, 1, 1, Color.White);
    }

    /// <summary>Vzácné zeminy (Výheň): fialové kusy rudy s kovovým leskem.</summary>
    private static void RareEarthsIcon(PixelCanvas c)
    {
        c.FillCircle(9f, 15f, 5f, new Color(120, 84, 160));
        c.FillCircle(15f, 13f, 5f, new Color(152, 110, 196));
        c.FillCircle(13f, 18f, 4f, new Color(104, 72, 140));
        c.FillRect(13, 10, 2, 2, new Color(214, 190, 240));    // lesk
        c.FillRect(7, 13, 2, 1, new Color(184, 150, 220));
    }

    /// <summary>Hélium-3 (Nebesa): modře svítící tlaková lahev.</summary>
    private static void Helium3Icon(PixelCanvas c)
    {
        c.FillRect(8, 7, 8, 14, new Color(110, 170, 214));
        c.FillCircle(12f, 7f, 4f, new Color(110, 170, 214));
        c.FillRect(10, 2, 4, 3, new Color(150, 156, 170));     // ventil
        c.FillRect(9, 11, 6, 4, new Color(170, 230, 255));     // štítek
        c.FillRect(9, 8, 1, 11, new Color(196, 236, 255));     // odlesk
    }

    /// <summary>Biokrystal (Xeno): živý krystal, z něhož raší úponek.</summary>
    private static void BiocrystalIcon(PixelCanvas c)
    {
        c.FillTriangle(12, 3, 17, 12, 12, 21, new Color(96, 200, 220));
        c.FillTriangle(12, 3, 7, 12, 12, 21, new Color(150, 236, 250));
        c.FillRect(11, 8, 2, 7, new Color(220, 255, 255));     // jádro září
        c.FillCircle(17f, 18f, 2f, new Color(200, 120, 220));  // úponek
        c.FillCircle(19f, 16f, 1.3f, new Color(200, 120, 220));
    }

    /// <summary>Koření: pytlík s hromádkou rudého prášku.</summary>
    private static void SpiceIcon(PixelCanvas c)
    {
        c.FillCircle(12f, 16f, 6f, new Color(150, 96, 52));   // pytel
        c.FillRect(8, 8, 8, 3, new Color(128, 80, 42));       // zavázané hrdlo
        c.FillCircle(12f, 11.5f, 4f, new Color(210, 85, 43));  // koření navrch
        c.FillCircle(10.5f, 10.5f, 1.4f, new Color(240, 150, 70));
        c.FillCircle(13.5f, 12f, 1f, new Color(176, 52, 30));
    }

    /// <summary>Písek: nízká duna s vlnkami.</summary>
    private static void SandIcon(PixelCanvas c)
    {
        c.FillCircle(12f, 20f, 9f, new Color(214, 178, 112));
        c.FillCircle(12f, 21f, 7f, new Color(232, 200, 136));
        c.FillRect(7, 16, 5, 1, new Color(196, 156, 92));      // vlnky od větru
        c.FillRect(12, 18, 5, 1, new Color(196, 156, 92));
    }

    /// <summary>Hlína: vlhká hrouda s otiskem.</summary>
    private static void ClayIcon(PixelCanvas c)
    {
        c.FillCircle(12f, 14f, 7f, new Color(150, 92, 60));
        c.FillCircle(11f, 13f, 5f, new Color(178, 112, 74));
        c.FillCircle(9.5f, 11f, 1.6f, new Color(206, 146, 104)); // lesk mokré hlíny
        c.FillRect(13, 15, 3, 1, new Color(124, 74, 48));        // otisk prstu
    }

    /// <summary>Nepálená cihla: dvě cihly na sobě, okrové.</summary>
    private static void AdobeIcon(PixelCanvas c)
    {
        c.FillRect(4, 13, 16, 6, new Color(176, 124, 78));
        c.FillRect(6, 7, 13, 6, new Color(198, 146, 96));
        c.FillRect(6, 7, 13, 1, new Color(222, 176, 126));  // světlo shora
        c.FillRect(4, 13, 16, 1, new Color(206, 156, 106));
        c.FillRect(11, 14, 1, 5, new Color(140, 96, 58));   // spára
    }

    /// <summary>Sůl: bílé krystalky na hromádce.</summary>
    private static void SaltIcon(PixelCanvas c)
    {
        c.FillCircle(12f, 17f, 6.5f, new Color(214, 210, 200));
        c.FillCircle(12f, 16f, 5f, new Color(242, 239, 230));
        c.FillRect(9, 12, 2, 2, new Color(255, 255, 255));
        c.FillRect(13, 13, 2, 2, new Color(255, 255, 255));
        c.FillRect(11, 16, 1, 1, new Color(190, 186, 176));
    }

    // ----- orbita -----

    /// <summary>Panel družice — společný tvar, ať je poznat, že patří k sobě.</summary>
    private static void Panels(PixelCanvas c, int y, Color color)
    {
        c.FillRect(2, y, 8, 5, color);
        c.FillRect(22, y, 8, 5, color);
        c.FillRect(3, y + 1, 6, 3, color * 1.35f);
        c.FillRect(23, y + 1, 6, 3, color * 1.35f);
    }

    /// <summary>
    /// Planeta pod dráhou. Nekreslí se z mapy: v orbitálním pohledu jde
    /// o měřítko, ne o to, kde přesně hráč staví.
    /// </summary>
    private static void Planet(PixelCanvas c)
    {
        float r = 54f;
        c.FillCircle(64f, 64f, r + 4f, new Color(84, 150, 200) * 0.22f);   // atmosféra
        c.FillCircle(64f, 64f, r, new Color(34, 78, 124));                 // oceán
        c.FillCircle(56f, 54f, r * 0.5f, new Color(44, 96, 146) * 0.7f);   // světlejší polokoule

        // Pevniny. Pár skvrn stačí — jde o siluetu, ne o zeměpis.
        c.FillCircle(48f, 46f, 15f, new Color(72, 126, 74));
        c.FillCircle(60f, 38f, 9f, new Color(84, 140, 82));
        c.FillCircle(84f, 60f, 13f, new Color(66, 118, 70));
        c.FillCircle(70f, 88f, 16f, new Color(78, 132, 78));
        c.FillCircle(40f, 78f, 8f, new Color(70, 122, 72));

        // Polární čepičky a odlesk na okraji.
        c.FillCircle(64f, 16f, 11f, new Color(226, 236, 242) * 0.8f);
        c.FillCircle(64f, 112f, 9f, new Color(226, 236, 242) * 0.7f);
        c.FillCircle(46f, 44f, 6f, new Color(255, 255, 255) * 0.16f);
    }

    /// <summary>Solární zrcadlo: velká odrazná plocha na krátkém trupu.</summary>
    private static void SolarMirror(PixelCanvas c)
    {
        c.FillRect(12, 12, 8, 8, new Color(148, 152, 160));
        c.FillCircle(16f, 16f, 3f, new Color(250, 236, 178));
        Panels(c, 13, new Color(236, 214, 140));
    }

    /// <summary>Meteorologická: kapkovité tělo a talíř dolů k planetě.</summary>
    private static void WeatherWatch(PixelCanvas c)
    {
        c.FillRect(12, 10, 8, 9, new Color(158, 162, 170));
        c.FillTriangle(11f, 19f, 21f, 19f, 16f, 25f, new Color(120, 176, 208)); // talíř k Zemi
        Panels(c, 12, new Color(96, 150, 200));
    }

    /// <summary>Komunikační: dvě antény do stran a blikající maják.</summary>
    private static void CommArray(PixelCanvas c)
    {
        c.FillRect(13, 12, 6, 10, new Color(150, 154, 162));
        c.FillCircle(16f, 9f, 2.4f, new Color(240, 160, 140)); // maják
        c.FillRect(15, 6, 2, 4, new Color(120, 124, 132));
        Panels(c, 14, new Color(120, 132, 200));
    }

    /// <summary>Průzkumné oko: dlouhý tubus objektivu namířený dolů.</summary>
    private static void SurveyEye(PixelCanvas c)
    {
        c.FillRect(13, 8, 6, 12, new Color(142, 146, 154));
        c.FillRect(14, 20, 4, 5, new Color(96, 100, 108));  // tubus
        c.FillCircle(16f, 25f, 2.6f, new Color(150, 220, 240)); // čočka
        Panels(c, 11, new Color(110, 170, 180));
    }

    /// <summary>Orbitální sklad: hranatý modul s doky.</summary>
    private static void OrbitalDepot(PixelCanvas c)
    {
        c.FillRect(10, 11, 12, 11, new Color(168, 164, 152));
        c.FillRect(10, 11, 12, 3, new Color(198, 194, 182));
        c.FillRect(7, 14, 3, 5, new Color(132, 128, 118));   // dok
        c.FillRect(22, 14, 3, 5, new Color(132, 128, 118));
        c.FillRect(13, 16, 6, 4, new Color(96, 94, 88));     // vrata
        Panels(c, 24, new Color(150, 160, 176));
    }

    // ----- obrana -----

    /// <summary>Strážní věž a bašta: týž tvar, jiná výška a mohutnost.</summary>
    private static void Tower(PixelCanvas c, bool tall)
    {
        int top = tall ? 4 : 10;
        int width = tall ? 16 : 12;
        int left = 16 - (width / 2);

        c.FillRect(left - 2, 27, width + 4, 4, new Color(122, 114, 98));      // patka
        c.FillRect(left, top, width, 27 - top, new Color(158, 150, 132));     // trup
        c.FillRect(left, top, width, 3, new Color(178, 170, 152));

        // Cimbuří — z něj je na první pohled poznat, že to není komín.
        for (int i = 0; i < width; i += 4)
        {
            c.FillRect(left + i, top - 3, 2, 3, new Color(140, 132, 116));
        }

        c.FillRect(16 - 2, top + 6, 4, 5, new Color(64, 58, 50));             // střílna
        if (tall)
        {
            c.FillRect(left - 3, 14, 3, 13, new Color(140, 132, 116));        // opěráky
            c.FillRect(left + width, 14, 3, 13, new Color(140, 132, 116));
        }
    }

    /// <summary>
    /// Útočník. Kreslí se v měřítku chodce, ne domu — je to agent na mapě,
    /// a kdyby byl velký jako budova, vypadal by jako obléhací stroj.
    /// </summary>
    private static void Raider(PixelCanvas c, Color cloth)
    {
        c.FillCircle(7f, 4f, 2.6f, new Color(216, 178, 148)); // hlava
        c.FillRect(5, 6, 5, 6, cloth);                        // tělo
        c.FillRect(4, 12, 2, 2, new Color(72, 60, 50));       // nohy
        c.FillRect(8, 12, 2, 2, new Color(72, 60, 50));
        c.FillRect(10, 3, 1, 9, new Color(150, 150, 156));    // zbraň
    }

    /// <summary>Obr: širší, tmavší a se štítem — má vydržet, ne doběhnout.</summary>
    private static void Brute(PixelCanvas c)
    {
        c.FillCircle(9f, 5f, 3.2f, new Color(198, 162, 134));
        c.FillRect(5, 8, 9, 7, new Color(104, 82, 72));
        c.FillRect(4, 15, 3, 3, new Color(62, 52, 44));
        c.FillRect(11, 15, 3, 3, new Color(62, 52, 44));
        c.FillRect(1, 7, 4, 8, new Color(136, 128, 112));     // štít
        c.FillRect(2, 9, 2, 4, new Color(160, 152, 134));
    }

    /// <summary>Rybář: postava s prutem nataženým nad vodu.</summary>
    private static void Fisherman(PixelCanvas c)
    {
        // Nohy se kreslily na řádky 12-13, jenže plátno mělo dvanáct řádků
        // (0-11), takže je PixelCanvas tiše zahodil a rybář stál na pahýlech.
        // Plátno je teď o tři řádky vyšší: nohy se vejdou a pod ně stín.
        c.FillRect(2, 14, 7, 1, AgentShadow);
        c.FillCircle(5f, 4f, 2.4f, new Color(216, 178, 148));   // hlava
        c.FillRect(3, 6, 5, 6, new Color(94, 118, 84));         // tělo
        c.FillRect(3, 12, 2, 2, new Color(70, 60, 50));         // nohy
        c.FillRect(6, 12, 2, 2, new Color(70, 60, 50));

        // Prut od ramene šikmo nahoru — z něj je poznat, o co jde.
        c.FillTriangle(7f, 7f, 8f, 6f, 12f, 1f, new Color(150, 120, 80));
        c.FillRect(11, 2, 1, 7, new Color(180, 190, 200) * 0.6f); // vlasec
    }

    // ----- fáze stavby -----

    /// <summary>Základy: výkop, značky a hromádky materiálu.</summary>
    private static void Foundation(PixelCanvas c)
    {
        c.FillRect(3, 20, 26, 10, new Color(92, 78, 62));        // výkop
        c.FillRect(5, 22, 22, 6, new Color(74, 62, 50));
        c.FillRect(4, 19, 24, 2, new Color(120, 104, 84));       // obruba

        // Vytyčovací kolíky v rozích — z nich je poznat, co tu poroste.
        foreach (int x in new[] { 3, 28 })
        {
            c.FillRect(x, 14, 1, 6, new Color(180, 160, 120));
            c.FillRect(x - 1, 13, 3, 2, new Color(220, 190, 120));
        }

        c.FillRect(8, 15, 7, 4, new Color(140, 120, 96));        // hromada materiálu
        c.FillRect(18, 16, 6, 3, new Color(126, 108, 88));
    }

    /// <summary>Hrubá stavba: lešení, nosníky a jeřáb.</summary>
    private static void Framework(PixelCanvas c)
    {
        c.FillRect(3, 26, 26, 4, new Color(104, 92, 74));        // patka

        // Nosníky.
        var steel = new Color(136, 132, 128);
        foreach (int x in new[] { 6, 12, 19, 25 })
        {
            c.FillRect(x, 10, 2, 16, steel);
        }

        foreach (int y in new[] { 12, 18, 24 })
        {
            c.FillRect(6, y, 21, 1, steel);
        }

        // Lešení: šikmé vzpěry, ať to nevypadá jako mříž.
        var wood = new Color(190, 160, 104);
        c.FillTriangle(6f, 26f, 13f, 26f, 6f, 18f, wood * 0.55f);
        c.FillTriangle(19f, 26f, 26f, 26f, 26f, 18f, wood * 0.55f);

        // Jeřáb — jediná věc, ze které je na první pohled poznat „staví se".
        c.FillRect(27, 2, 2, 24, new Color(214, 150, 60));
        c.FillRect(14, 3, 15, 2, new Color(214, 150, 60));
        c.FillRect(15, 5, 1, 5, new Color(150, 146, 140));       // lano
        c.FillRect(13, 10, 5, 3, new Color(160, 140, 110));      // břemeno
    }

    private static void OreIcon(PixelCanvas c, Color ore)
    {
        c.FillCircle(9f, 15f, 6f, new Color(112, 106, 100));
        c.FillCircle(16f, 11f, 5f, new Color(128, 122, 116));
        c.FillCircle(8f, 14f, 2.2f, ore);
        c.FillCircle(17f, 10f, 2f, ore);
    }

    /// <summary>Ingot: kovový hranol s odleskem.</summary>
    private static void IngotIcon(PixelCanvas c, Color metal)
    {
        c.FillTriangle(3f, 17f, 21f, 17f, 6f, 9f, metal);
        c.FillRect(6, 9, 12, 8, metal);
        c.FillRect(6, 9, 12, 2, metal * 1.25f); // odlesk na horní hraně
        c.FillRect(3, 17, 18, 2, metal * 0.7f);
    }

    /// <summary>Víra: prostá stavba se štítem a stoupajícím dýmem oběti.</summary>
    private static void Sanctuary(PixelCanvas c, int height)
    {
        int top = 30 - height;
        c.FillRect(7, top + 4, 18, height - 4, new Color(216, 200, 156));
        c.FillTriangle(5f, top + 4f, 27f, top + 4f, 16f, top, new Color(176, 150, 96));
        c.FillRect(15, Math.Max(0, top - 6), 2, 6, new Color(200, 176, 120)); // sloupek
        c.FillRect(13, Math.Max(0, top - 5), 6, 2, new Color(200, 176, 120)); // příčka
        c.FillRect(14, 24, 5, 6, new Color(120, 96, 60));                     // vchod
    }

    /// <summary>Víra: plamínek oběti — teplý bod, čitelný i v malém.</summary>
    private static void FaithIcon(PixelCanvas c)
    {
        c.FillRect(6, 17, 12, 3, new Color(150, 120, 70)); // miska
        c.FillTriangle(12f, 4f, 8f, 16f, 16f, 16f, new Color(240, 190, 90));
        c.FillTriangle(12f, 8f, 10f, 16f, 14f, 16f, new Color(252, 238, 180));
    }

    /// <summary>Věda: otevřená kniha se záložkou — čitelná i na 24 pixelech.</summary>
    private static void ScienceIcon(PixelCanvas c)
    {
        var cover = new Color(74, 116, 168);
        var page = new Color(238, 240, 246);

        c.FillRect(3, 6, 18, 13, cover);
        c.FillRect(4, 7, 7, 11, page);   // levá strana
        c.FillRect(13, 7, 7, 11, page);  // pravá strana
        c.FillRect(11, 6, 2, 13, new Color(52, 84, 126)); // hřbet
        c.FillRect(17, 4, 3, 8, new Color(214, 118, 92)); // záložka
    }

    private static void GearIcon(PixelCanvas c)
    {
        var metal = new Color(150, 156, 166);
        c.FillCircle(12f, 12f, 7f, metal);
        c.FillCircle(12f, 12f, 3f, new Color(70, 74, 82));
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI / 4f;
            c.FillRect((int)(12 + MathF.Cos(angle) * 8) - 1, (int)(12 + MathF.Sin(angle) * 8) - 1, 3, 3, metal);
        }
    }

    /// <summary>Vylepšení: šipka nahoru nad základnou — „tahle budova povyroste".</summary>
    private static void UpgradeIcon(PixelCanvas c)
    {
        var glow = new Color(150, 220, 150);
        for (int i = 0; i < 7; i++)
        {
            c.FillRect(12 - i, 6 + i, 1 + i * 2, 2, glow);
        }

        c.FillRect(9, 13, 6, 6, glow);
        c.FillRect(5, 19, 14, 2, new Color(90, 140, 95));
    }

    /// <summary>Sloučení: čtyři čtverce, které se stáhnou do jednoho většího.</summary>
    private static void MergeIcon(PixelCanvas c)
    {
        var small = new Color(120, 160, 210);
        c.FillRect(3, 3, 6, 6, small);
        c.FillRect(15, 3, 6, 6, small);
        c.FillRect(3, 15, 6, 6, small);
        c.FillRect(15, 15, 6, 6, small);

        // Velký uprostřed překryje rohy — je vidět, že z nich vzniká.
        c.FillRect(8, 8, 8, 8, new Color(230, 200, 110));
    }

    private static void ChipIcon(PixelCanvas c)
    {
        c.FillRect(6, 6, 12, 12, new Color(46, 108, 92));
        c.FillRect(9, 9, 6, 6, new Color(120, 200, 170));
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(3, 8 + i * 4, 3, 2, new Color(210, 190, 90)); // nožičky
            c.FillRect(18, 8 + i * 4, 3, 2, new Color(210, 190, 90));
        }
    }

    private static void ComputerIcon(PixelCanvas c)
    {
        c.FillRect(3, 5, 18, 12, new Color(96, 104, 118)); // monitor
        c.FillRect(5, 7, 14, 8, new Color(110, 180, 220));
        c.FillRect(9, 17, 6, 2, new Color(80, 86, 96));    // stojan
        c.FillRect(5, 19, 14, 2, new Color(96, 104, 118));
    }

    private static void RobotIcon(PixelCanvas c)
    {
        c.FillRect(7, 8, 10, 9, new Color(160, 166, 176)); // trup
        c.FillRect(8, 3, 8, 5, new Color(180, 186, 196));  // hlava
        c.FillCircle(10f, 5.5f, 1.2f, new Color(230, 120, 90)); // oči
        c.FillCircle(14f, 5.5f, 1.2f, new Color(230, 120, 90));
        c.FillRect(4, 9, 3, 6, new Color(140, 146, 156));  // paže
        c.FillRect(17, 9, 3, 6, new Color(140, 146, 156));
        c.FillRect(8, 17, 3, 4, new Color(120, 126, 136)); // nohy
        c.FillRect(13, 17, 3, 4, new Color(120, 126, 136));
    }

}
