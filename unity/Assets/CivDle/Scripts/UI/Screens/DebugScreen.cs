#nullable enable
using System;
using System.Diagnostics;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Skryté ladicí menu (Ctrl+Shift+D; převod MonoGame <c>DebugScreen</c>) —
    /// <b>nástroj pro vývoj, testování a natáčení</b>, ne herní obsah. Dostat
    /// se k pozdní hře poctivě trvá hodiny; bez tohohle se nedá vyzkoušet nic,
    /// co se děje po pár Vzestupech, ani připravit scéna na video. V žádné
    /// nabídce na něj nevede tlačítko.
    ///
    /// <para>Páky po sekcích v posuvném seznamu; po kliknutí se nic
    /// nepřestavuje (mění se jen popisek přepínače a řádek výsledku). Sahá
    /// jen na veřejné příkazy simulace a galaxie a jejich <c>Debug*</c> páky.
    /// Texty nejsou lokalizované schválně — hráč je nevidí.</para>
    /// </summary>
    public sealed class DebugScreen : DialogScreen
    {
        /// <summary>Nadpis sekce galaxie.</summary>
        internal const string GalaxySectionTitle = "Galaxie";

        private const float PanelWidth = 680f;
        private const int ButtonsPerRow = 3;

        /// <summary>Jak velký kus mapy odhalí „okolí" (v dlaždicích).</summary>
        private const int RevealRadius = 220;

        /// <summary>Jak velký kus odhalí „velký kus světa" (mlha se ukládá po čtvercích 8×8).</summary>
        private const int WideRevealRadius = 1000;

        /// <summary>Kolik milisekund snímku smí přetáčení zabrat — zbytek patří oknu.</summary>
        private const double SkipMillisPerFrame = 12.0;

        // Denní doby pro natáčení — sedí na přechody v DayNightCycle.
        private const double Dawn = 0.26;
        private const double Noon = 0.50;
        private const double Dusk = 0.79;
        private const double Night = 0.95;

        private readonly Simulation _simulation;
        private readonly Camera2D _camera;
        private readonly CheatMode? _cheats;
        private readonly Action? _spawnGolden;
        private readonly GalaxySession? _session;
        private readonly Stopwatch _skipClock = new Stopwatch();
        private Label? _status;
        private OfflineCatchUp? _skip;
        private double _skipSeconds;

        /// <param name="cheats">Přepínače na natáčení; <c>null</c> mimo rozehranou hru.</param>
        /// <param name="spawnGolden">Pošle zlatý úlovek hned (úlovky žijí ve světě, ne v simulaci).</param>
        /// <param name="session">Galaxie téhle hry; <c>null</c> ve výzvě.</param>
        public DebugScreen(UiContext ui, Simulation simulation, Camera2D camera, CheatMode? cheats = null,
            Action? spawnGolden = null, GalaxySession? session = null)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            _camera = camera;
            _cheats = cheats;
            _spawnGolden = spawnGolden;
            _session = session;
            Rebuild();
        }

        /// <summary>Poslední hláška (testy).</summary>
        internal string Status => _status?.text ?? string.Empty;

        /// <summary>Jedna páka: popisek, co udělá, a jestli ji smí zmáčknout test všech pák.</summary>
        private readonly struct Lever
        {
            public Lever(string label, Action run, bool inSmoke = true)
            {
                Label = label;
                Run = run;
                InSmoke = inSmoke;
            }

            public string Label { get; }

            public Action Run { get; }

            /// <summary>Ne u pák, které otevírají okno nebo končí kapitolu.</summary>
            public bool InSmoke { get; }
        }

        public override void Update(float deltaTime) => AdvanceSkip();

        /// <summary>Escape během přetáčení nezavře — přetáčení by zůstalo napůl.</summary>
        public override bool HandleEscape() => _skip != null || base.HandleEscape();

        protected override void Build()
        {
            SetTitle("DEBUG", "Ladicí nástroje pro testování a natáčení. Nepatří k hraní.");
            TitleLabel.style.color = UiKit.Color(UiPalette.Bad);
            var list = RememberScroll(560f);

            // Trvalé přepínače nahoře: jednorázová páka uprostřed záběru nepomůže.
            if (_cheats is { } cheats)
            {
                Header(list, "Natáčení");
                Toggle(list, "debug.cheatResources", () => cheats.Resources, cheats.ToggleResources);
                Toggle(list, "debug.cheatGovernor", () => cheats.Governor, cheats.ToggleGovernor);
            }

            foreach (var (title, levers) in Sections())
            {
                Header(list, title);
                var row = ChipRow(list);
                foreach (var lever in levers)
                {
                    var button = UiKit.SmallButton(lever.Label, lever.Run);
                    button.style.width = (PanelWidth - 60f) / ButtonsPerRow;
                    button.style.marginRight = 6f;
                    button.style.marginBottom = 5f;
                    row.Add(button);
                }
            }

            Body.Add(list);
            _status = Line(Body, string.Empty, UiPalette.Good);
            AddButton(Ui.Loc["panel.close"], Close);
        }

        /// <summary>Všechny páky po sekcích — jedno místo pro UI i test všech pák.</summary>
        private (string Title, Lever[] Levers)[] Sections() => new[]
        {
            ("Prestiž", new[]
            {
                new Lever("+1 000 bodů Vzestupu", () => GrantAscensionPoints(1_000)),
                new Lever("+1 mil. bodů Vzestupu", () => GrantAscensionPoints(1_000_000)),
                new Lever("+1 mld. bodů Vzestupu", () => GrantAscensionPoints(1_000_000_000)),
                new Lever("+1 000 bodů Odkazu", () => GrantLegacy(1_000)),
                new Lever("+1 mil. bodů Odkazu", () => GrantLegacy(1_000_000)),
                new Lever("+1 mld. bodů Odkazu", () => GrantLegacy(1_000_000_000)),
                new Lever("+1 úroveň Vzestupu", () => GrantAscensionLevels(1)),
                new Lever("+5 úrovní Vzestupu", () => GrantAscensionLevels(5)),
                new Lever("+25 úrovní Vzestupu", () => GrantAscensionLevels(25)),
                new Lever("+1 hloubka Odkazu", DeepenLegacy),
                new Lever("Vzestup: vše na max", MaxPrestigeUpgrades),
                new Lever("Odkaz: vše na max", MaxLegacyUpgrades),
            }),
            ("Suroviny", new[]
            {
                new Lever("+10 tis. od všeho", () => GrantResources(10_000)),
                new Lever("+1 mil. od všeho", () => GrantResources(1_000_000)),
                new Lever("Naplnit sklady", () =>
                {
                    _simulation.DebugFillStorages();
                    Report("sklady naplněny na maximum");
                }),
                new Lever("Vyprázdnit sklady", () =>
                {
                    _simulation.DebugEmptyStorages();
                    Report("sklady jsou prázdné");
                }),
            }),
            ("Výzkum", new[]
            {
                new Lever("Vyzkoumat, na co mám", ResearchReachable),
                new Lever("Vyzkoumat vše zdarma", ResearchEverything),
            }),
            ("Město", new[]
            {
                new Lever("+10 tis. obyvatel", () => AddPopulation(10_000)),
                new Lever("+1 mil. obyvatel", () => AddPopulation(1_000_000)),
                new Lever("Dostavět rozestavěné", () =>
                {
                    _simulation.DebugCompleteConstruction();
                    Report("všechno rozestavěné je dostavěné");
                }),
                new Lever("Auto-stavba ×20 / 1 min", () => BoostBuilding(20, 60)),
                new Lever("Auto-stavba ×100 / 10 s", () => BoostBuilding(100, 10)),
            }),
            ("Čas", new[]
            {
                new Lever("Přetočit o hodinu", () => SkipTime(3600)),
                new Lever("Přetočit o 8 hodin", () => SkipTime(8 * 3600), inSmoke: false),
                new Lever("Přetočit o 12 hodin", () => SkipTime(12 * 3600), inSmoke: false),
                new Lever("Další roční období", NextSeason),
                new Lever("Svítání", () => SetTimeOfDay(Dawn, "svítání")),
                new Lever("Poledne", () => SetTimeOfDay(Noon, "poledne")),
                new Lever("Soumrak", () => SetTimeOfDay(Dusk, "soumrak")),
                new Lever("Noc", () => SetTimeOfDay(Night, "noc")),
            }),
            ("Svět", new[]
            {
                new Lever("Odhalit okolí", () => RevealMap(RevealRadius)),
                new Lever("Odhalit velký kus světa", () => RevealMap(WideRevealRadius)),
                new Lever("Spustit náhodnou událost", TriggerEvent, inSmoke: false),
                new Lever("Zlatý úlovek hned", SpawnGolden),
            }),
            (GalaxySectionTitle, new[]
            {
                new Lever("Otevřít Hvězdnou bránu", OpenGate, inSmoke: false),
                new Lever("Odemknout všechny světy", UnlockAllWorlds),
                new Lever("Hotová kolonizační loď", ReadyShip),
                new Lever("Postavit Souhvězdí", UniteGalaxy, inSmoke: false),
            }),
        };

        /// <summary>
        /// Zmáčkne každou páku kromě těch, které otevírají okno, trvají dlouho
        /// nebo končí kapitolu; přetáčení dotáhne do konce. Páka, která spadne,
        /// spadne tady — ne autorovi uprostřed natáčení.
        /// </summary>
        internal void PullEveryLever(string? onlySection = null)
        {
            foreach (var (title, levers) in Sections())
            {
                if (onlySection != null && title != onlySection)
                {
                    continue;
                }

                foreach (var lever in levers)
                {
                    if (lever.InSmoke)
                    {
                        lever.Run();
                    }
                }
            }

            while (_skip != null)
            {
                AdvanceSkip();
            }
        }

        /// <summary>Řádek s přepínačem: popisek nese stav — jinak by autor hádal, proč se sklady samy plní.</summary>
        private void Toggle(VisualElement list, string labelKey, Func<bool> isOn, Action toggle)
        {
            string Caption() => $"{Ui.Loc[labelKey]} - {Ui.Loc[isOn() ? "common.on" : "common.off"]}";
            Button? button = null;
            button = SmallButton(list, Caption(), () =>
            {
                toggle();
                button!.text = Caption();
            });
            button.style.alignSelf = Align.FlexStart;
            button.style.marginBottom = 4f;
        }

        // ----- prestiž -----

        private void GrantAscensionPoints(long amount)
        {
            _simulation.DebugGrantPrestigePoints(amount);
            Report($"+{Numbers.Format(amount)} bodů Vzestupu (celkem {Numbers.Format(_simulation.PrestigePoints)})");
        }

        private void GrantLegacy(long amount)
        {
            _simulation.DebugGrantLegacyPoints(amount);
            Report($"+{Numbers.Format(amount)} bodů Odkazu (celkem {Numbers.Format(_simulation.LegacyPoints)})");
        }

        private void GrantAscensionLevels(int levels)
        {
            _simulation.DebugGrantAscensionLevels(levels);
            Report($"úroveň Vzestupu je {_simulation.AscensionLevel}, strop měřítka {Numbers.Format(_simulation.PopulationCap)}");
        }

        private void DeepenLegacy()
        {
            _simulation.DebugDeepenLegacy(1);
            Report($"hloubka Odkazu {_simulation.LegacyDepth}, další Odkaz od {_simulation.LegacyRequirement()}");
        }

        private void MaxPrestigeUpgrades()
        {
            _simulation.DebugMaxPrestigeUpgrades();
            Report("všechny upgrady Vzestupu jsou na maximu");
        }

        private void MaxLegacyUpgrades()
        {
            _simulation.DebugMaxLegacyUpgrades();
            Report("všechny upgrady Odkazu jsou na maximu");
        }

        // ----- suroviny, výzkum, město -----

        private void GrantResources(double amount)
        {
            _simulation.DebugGrantEveryResource(amount);
            Report($"+{Numbers.Format(amount)} od každé z {_simulation.ResourceCount} surovin (sklady se zvětšily, aby se to vešlo)");
        }

        /// <summary>Vyzkoumá všechno, co jde zaplatit — opakovaně, každý hotový uzel odemkne další.</summary>
        private void ResearchReachable()
        {
            int done = 0;
            bool progressed = true;
            while (progressed)
            {
                progressed = false;
                for (int i = 0; i < _simulation.Content.Techs.Count; i++)
                {
                    if (_simulation.TryResearch(i) == PlacementResult.Ok)
                    {
                        done++;
                        progressed = true;
                    }
                }
            }

            Report($"vyzkoumáno {done} technologií");
        }

        /// <summary>Celý strom bez placení; uzly mimo výřez dema zůstanou zamčené — hranice dema nejde obejít.</summary>
        private void ResearchEverything()
        {
            int done = 0;
            int locked = 0;
            for (int i = 0; i < _simulation.Content.Techs.Count; i++)
            {
                if (_simulation.IsTechResearched(i))
                {
                    continue;
                }

                if (_simulation.DebugGrantTech(i))
                {
                    done++;
                }
                else
                {
                    locked++;
                }
            }

            Report(locked > 0 ? $"vyzkoumáno {done} technologií, {locked} je mimo demo" : $"vyzkoumáno {done} technologií");
        }

        private void AddPopulation(double amount)
        {
            double before = _simulation.Population;
            _simulation.DebugAddPopulation(amount);
            Report($"populace {Numbers.Format(before)} → {Numbers.Format(_simulation.Population)} (strop drží měřítko i bydlení)");
        }

        private void BoostBuilding(double multiplier, double seconds)
        {
            _simulation.DebugBoostAutoBuild(multiplier, seconds);
            Report($"auto-stavba jede ×{multiplier:0} po dobu {seconds:0} s");
        }

        // ----- čas -----

        /// <summary>
        /// Přetočí čas stejnou cestou jako dohánění offline — po krocích, s postupem
        /// v řádku výsledku. Odtikat všechno naráz by u velkého města zmrazilo okno.
        /// </summary>
        private void SkipTime(double seconds)
        {
            if (_skip != null)
            {
                return; // jedno přetáčení stačí
            }

            var now = DateTime.UtcNow;
            _skip = new OfflineCatchUp(_simulation, now.AddSeconds(-seconds), now);
            _skipSeconds = seconds;
        }

        private void AdvanceSkip()
        {
            if (_skip == null)
            {
                return;
            }

            _skipClock.Restart();
            while (!_skip.IsDone && _skipClock.Elapsed.TotalMilliseconds < SkipMillisPerFrame)
            {
                _skip.Advance(1);
            }

            if (!_skip.IsDone)
            {
                Report($"přetáčím o {_skipSeconds / 3600:0.#} h… {(int)Math.Round(_skip.Progress * 100)} %");
                return;
            }

            _skip.Finish();
            Report($"přetočeno o {_skipSeconds / 3600:0.#} h" + (_skip.IsEstimated ? " (část odhadem po úsecích)" : string.Empty));
            _skip = null;
        }

        private void SetTimeOfDay(double timeOfDay01, string name)
        {
            _simulation.DebugSetTimeOfDay(timeOfDay01);
            Report($"je {name}, den {_simulation.DayNumber}");
        }

        private void NextSeason()
        {
            int before = _simulation.CurrentSeasonIndex;
            _simulation.DebugAdvanceSeason();
            var season = _simulation.CurrentSeason;
            Report(season == null || before == _simulation.CurrentSeasonIndex
                ? "hra nemá roční období"
                : $"nové období: {Ui.Loc[season.NameKey]}, den {_simulation.DayNumber}");
        }

        // ----- svět -----

        private void RevealMap(int radius)
        {
            int tileX = (int)(_camera.Position.X / BuildingGeometry.TileSize);
            int tileY = (int)(_camera.Position.Y / BuildingGeometry.TileSize);
            _simulation.Fog.Reveal(tileX, tileY, radius);
            Report($"odhaleno {radius} dlaždic kolem {tileX},{tileY}");
        }

        /// <summary>Náhodná událost hned — mimo ředitele, který hlídá rozestupy (právě ty se tu přeskakují).</summary>
        private void TriggerEvent()
        {
            int count = _simulation.Content.Events.Count;
            if (count == 0)
            {
                Report("hra nemá žádné události");
                return;
            }

            Ui.Screens.Push(new EventScreen(Ui, _simulation, new Random().Next(count)));
        }

        private void SpawnGolden()
        {
            if (_spawnGolden == null)
            {
                Report("zlatý úlovek jde poslat jen ze hry");
                return;
            }

            _spawnGolden();
            Report("zlatý úlovek je na cestě - zavři menu a hledej ho na obrazovce");
        }

        // ----- galaxie -----

        /// <summary>Galaxie téhle hry — jen když menu běží nad jejím aktivním světem.</summary>
        private GalaxySession? Galaxy => _session != null && ReferenceEquals(_session.Active, _simulation) ? _session : null;

        /// <summary>
        /// Hvězdná brána hotová u města. Dostavba jde cestou stavebního systému,
        /// takže po zavření menu proběhne průlet a konec kapitoly jako ve hře.
        /// </summary>
        private void OpenGate()
        {
            if (_simulation.IsGateOpened)
            {
                Report("brána už je otevřená - galaxie je v Přehledech → Galaxie");
                return;
            }

            if (!BuildProject("star_gate", "Hvězdnou bránu"))
            {
                return;
            }

            Galaxy?.State.Refresh(_simulation); // ať další páky vidí otevřenou galaxii hned
            Report("brána je otevřená - zavři menu: průlet, konec kapitoly a pak Přehledy → Galaxie");
        }

        /// <summary>Světy za bránou bez hvězd (do načtení hry).</summary>
        private void UnlockAllWorlds()
        {
            if (OpenGalaxy() is not { } galaxy)
            {
                return;
            }

            galaxy.State.DebugAllWorldsOpen = true;
            Report("všechny světy jsou dostupné bez hvězd (do příštího načtení hry)");
        }

        /// <summary>Hotová kolonizační loď — místo přistání vybírá hráč na mapě galaxie.</summary>
        private void ReadyShip()
        {
            if (OpenGalaxy() is not { } galaxy)
            {
                return;
            }

            if (galaxy.State.ActiveWorldId != WorldScope.HomeId)
            {
                Report("loď se staví na Domovině - přepni se na ni");
                return;
            }

            var world = galaxy.DebugReadyShip();
            Report(world == null
                ? "žádný další svět není dostupný - zkus „Odemknout všechny světy“"
                : $"loď k světu {Ui.Loc[world.NameKey]} je hotová - Přehledy → Galaxie → místo přistání");
        }

        /// <summary>Souhvězdí hotové u města: po zavření menu průlet a epilog galaxie.</summary>
        private void UniteGalaxy()
        {
            if (OpenGalaxy() == null)
            {
                return;
            }

            if (_simulation.IsGalaxyUnited)
            {
                Report("galaxie už je sjednocená");
                return;
            }

            if (BuildProject("constellation", "Souhvězdí"))
            {
                Report("Souhvězdí stojí - zavři menu: průlet a epilog galaxie");
            }
        }

        private GalaxySession? OpenGalaxy()
        {
            var galaxy = Galaxy;
            if (galaxy == null)
            {
                Report("v téhle hře galaxie není (výzva nebo data bez světů)");
                return null;
            }

            if (!galaxy.IsOpen)
            {
                Report("napřed otevři Hvězdnou bránu - bez ní galaxie není");
                return null;
            }

            return galaxy;
        }

        /// <summary>Projekt hotový u města (bez ceny a odemčení); projekty patří Domovině.</summary>
        private bool BuildProject(string id, string what)
        {
            var content = _simulation.Content;
            if (!content.Buildings.TryIndexOf(id, out int index))
            {
                Report(content.World.IsHome ? $"{what} data neobsahují" : $"{what} jde postavit jen na Domovině - přepni se na ni");
                return false;
            }

            if (_simulation.DebugBuildNearCity(index) < 0)
            {
                var def = content.Buildings[index];
                Report($"kolem města není volná souš {def.FootprintWidth}×{def.FootprintHeight} pro {what}");
                return false;
            }

            return true;
        }

        private void Report(string text)
        {
            if (_status != null)
            {
                _status.text = text;
            }
        }
    }
}
