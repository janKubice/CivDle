using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Juice (docs/unity/04-roadmapa.md, F4 bod 5): třísky a popisky po kliku,
/// prach nových staveb, hlína po přetvoření, pulz města — bazény bez
/// alokací, které se samy uklidí a přístupnostní volba je vypne.
/// </summary>
public sealed class JuiceTests
{
    [Fact]
    public void BurstsFallAndDieAndNeverOverflow()
    {
        var bursts = new BurstParticles();
        bursts.SpawnBurst(100f, 100f, Rgba.White, 10, 40f, 150f);
        Assert.Equal(10, bursts.Count);

        var sink = new RecordingSink();
        bursts.Paint(sink);
        Assert.Equal(10, sink.Fills.Count);

        bursts.SpawnBurst(0f, 0f, Rgba.White, 1000, 40f, 150f);
        Assert.Equal(BurstParticles.MaxParticles, bursts.Count);

        for (int i = 0; i < 20; i++)
        {
            bursts.Update(0.05f);
        }

        Assert.Equal(0, bursts.Count);

        bursts.Enabled = false;
        bursts.SpawnBurst(0f, 0f, Rgba.White, 10, 40f, 150f);
        Assert.Equal(0, bursts.Count);
    }

    [Fact]
    public void FloatingTextsRiseFadeAndDropTheOldestWhenFull()
    {
        var texts = new FloatingTexts();
        texts.Add(10f, 20f, "+2", Rgba.White);
        Assert.Equal(1f, texts[0].Alpha);
        texts.Update(FloatingTexts.Life * 0.75f);
        Assert.InRange(texts[0].Alpha, 0.4f, 0.6f);
        Assert.True(texts[0].Rise > 0f);
        texts.Update(FloatingTexts.Life);
        Assert.Equal(0, texts.Count);

        for (int i = 0; i < FloatingTexts.MaxEntries + 5; i++)
        {
            texts.Add(i, 0f, "+1", Rgba.White);
        }

        Assert.Equal(FloatingTexts.MaxEntries, texts.Count);
    }

    [Fact]
    public void AHarvestClickSpraysChipsAndShowsTheYield()
    {
        var (content, loc, sim) = World();
        var juice = new JuiceEffects(content, loc);
        int wood = content.Resources.IndexOf("wood");

        juice.OnHarvest(sim, 3, 4, wood, 2, HarvestOutcome.Normal, felled: false);
        Assert.Equal(12, juice.Bursts.Count);
        Assert.Equal("+2", juice.Texts[0].Text);
        Assert.Equal(content.Resources[wood].MapColor.ToRgba(), juice.Texts[0].Color);

        juice.OnHarvest(sim, 3, 4, wood, 9, HarvestOutcome.Crit, felled: true);
        Assert.Equal(12 + 20 + 38, juice.Bursts.Count);
        Assert.Equal(loc.Format("hud.crit", 9), juice.Texts[1].Text);

        // Text „+N" se drží v cache — tentýž výnos = tentýž řetězec.
        juice.OnHarvest(sim, 5, 5, wood, 2, HarvestOutcome.Normal, felled: false);
        Assert.Same(juice.Texts[0].Text, juice.Texts[juice.Texts.Count - 1].Text);
    }

    [Fact]
    public void AStrikeLandsWhereItFellWithAShake()
    {
        var (content, loc, sim) = World();
        var juice = new JuiceEffects(content, loc);

        // Modlitba se pronese až ve vstupní vrstvě; tady stačí, že simulace
        // ví, kam rána dopadla. Rána nejde odepřít — vyslyšená, nebo vedle.
        int deluge = content.Faith.Prayers.IndexOf("deluge");
        var outcome = sim.TryPray(deluge, 1, 20, 20);
        Assert.True(outcome is PrayerOutcome.Answered or PrayerOutcome.Strayed, outcome.ToString());

        Assert.Equal(10f, juice.OnPrayer(sim, "smite_flood", outcome, 0f, 0f));
        Assert.True(juice.Bursts.Count >= 90 + 50);
        Assert.True(PrayerTargeting.OutcomeToast(outcome, out string key, out _));
        Assert.Equal(loc[key], juice.Texts[0].Text);

        // Meteorit má navíc ohňostroj a větší otřes.
        var meteor = new JuiceEffects(content, loc);
        Assert.Equal(22f, meteor.OnPrayer(sim, "smite_meteor", PrayerOutcome.Answered, 0f, 0f));
        Assert.True(meteor.Fireworks.ShellCount > 0);

        // Nevyslyšená modlitba nic nespustí — jen popisek.
        var quiet = new JuiceEffects(content, loc);
        Assert.Equal(0f, quiet.OnPrayer(sim, "smite_meteor", PrayerOutcome.Unanswered, 0f, 0f));
        Assert.Equal(0, quiet.Bursts.Count);
        Assert.Equal(1, quiet.Texts.Count);
    }

    [Fact]
    public void AnEscortNamesTheFriendWhoDrives()
    {
        var (content, loc, _) = World();
        var juice = new JuiceEffects(content, loc);

        juice.OnEscort(10f, 10f);
        juice.OnEscort(10f, 10f, "Petr");

        Assert.Equal(loc["hud.escort"], juice.Texts[0].Text);
        Assert.Equal(loc.Format("hud.escortFriend", "Petr"), juice.Texts[1].Text);
        Assert.Contains("Petr", juice.Texts[1].Text);
    }

    [Fact]
    public void NewBuildingsKickUpDustButALoadedCityDoesNot()
    {
        var (content, loc, sim) = World();
        int house = content.Buildings.IndexOf("house");
        sim.TryPlaceBuildingFree(house, 0, 0);
        var juice = new JuiceEffects(content, loc);

        Assert.Equal(0, juice.OnBuildingsChanged(sim));
        Assert.Equal(0, juice.Bursts.Count);

        sim.TryPlaceBuildingFree(house, 4, 0);
        Assert.Equal(1, juice.OnBuildingsChanged(sim));
        Assert.Equal(20, juice.Bursts.Count);
        Assert.Equal(0, juice.OnBuildingsChanged(sim));
    }

    [Fact]
    public void SimulationEventsPulseAndTerraformingThrowsSoil()
    {
        var (content, loc, _) = World();
        var juice = new JuiceEffects(content, loc);

        Assert.False(juice.OnVisualEvent(new VisualEvent(VisualEventKind.Produced, 2, 2, 0)));
        Assert.Equal(CityPulse.SparksPerCycle, juice.Pulse.SparkCount);

        Assert.False(juice.OnVisualEvent(new VisualEvent(VisualEventKind.RoadBuilt, 2, 3, -1)));
        Assert.Equal(1, juice.Pulse.PopCount);
        var sink = new RecordingSink();
        juice.Pulse.Paint(sink);
        Assert.True(sink.Fills.Count >= CityPulse.SparksPerCycle, "jádra jisker");
        Assert.True(sink.Sprites.Count(s => s.Id == FxImages.MistId) >= CityPulse.SparksPerCycle, "kulatá hala jisker");
        Assert.Single(sink.Sprites, s => s.Id == FxImages.RingId); // jedna kulatá vlna, ne čtyři obdélníky

        Assert.True(juice.OnVisualEvent(new VisualEvent(VisualEventKind.Terraformed, 1, 1, -1)));
        Assert.Equal(18, juice.Bursts.Count);

        juice.Update(CityPulse.SparkLife + 0.01f);
        Assert.Equal(0, juice.Pulse.SparkCount);
        Assert.Equal(0, juice.Pulse.PopCount);
    }

    [Fact]
    public void TheWorldAnswersWithSoundAtTheSameMomentsAsBefore()
    {
        var (content, loc, sim) = World();
        var sounds = new Audio.RecordingSounds();
        var juice = new JuiceEffects(content, loc) { Sounds = sounds };
        int wood = content.Resources.IndexOf("wood");

        // Sběr seká, krit cinkne, padlý strom žuchne.
        juice.OnHarvest(sim, 3, 4, wood, 2, HarvestOutcome.Normal, felled: false);
        Assert.Equal(new[] { "chop" }, sounds.Played);
        juice.OnHarvest(sim, 3, 4, wood, 9, HarvestOutcome.Crit, felled: true);
        Assert.Equal(new[] { "chop", "chime", "chop", "place" }, sounds.Played);

        // Přetvoření stovky dlaždic naráz: jedno seknutí, ne sto.
        sounds.Played.Clear();
        var queue = new VisualEventQueue();
        for (int i = 0; i < 50; i++)
        {
            queue.Add(new VisualEvent(VisualEventKind.Terraformed, i, 0, -1));
        }

        juice.OnVisualEvents(queue);
        Assert.Equal(new[] { "chop" }, sounds.Played);

        // Nové stavby žuchnou jednou za snímek; načtené město ne.
        sounds.Played.Clear();
        int house = content.Buildings.IndexOf("house");
        juice.OnBuildingsChanged(sim);
        Assert.Empty(sounds.Played);
        sim.TryPlaceBuildingFree(house, 0, 0);
        sim.TryPlaceBuildingFree(house, 4, 0);
        juice.OnBuildingsChanged(sim);
        Assert.Equal(new[] { "place" }, sounds.Played);

        // Vyslyšená rána cinkne a dopadne; odměna cinkne; „omezit pohyb" zvuk nevypne.
        sounds.Played.Clear();
        juice.Enabled = false;
        juice.OnPrayer(sim, "smite_meteor", PrayerOutcome.Answered, 0f, 0f);
        juice.OnCollected(0f, 0f, wood, 5);
        Assert.Equal(new[] { "chime", "place", "chime" }, sounds.Played);
    }

    [Fact]
    public void ReducedMotionSwitchesEverythingOff()
    {
        var (content, loc, sim) = World();
        var juice = new JuiceEffects(content, loc) { Enabled = false };
        juice.OnHarvest(sim, 0, 0, 0, 1, HarvestOutcome.Jackpot, felled: true);
        juice.OnVisualEvent(new VisualEvent(VisualEventKind.MilestoneReached, 0, 0, -1));
        juice.OnCollected(0f, 0f, 0, 5);
        Assert.Equal(0, juice.Bursts.Count);
        Assert.Equal(0, juice.Pulse.SparkCount);
        Assert.Equal(0, juice.Texts.Count);
    }

    [Fact]
    public void TheLaserShowsANumberOnlyNowAndThen()
    {
        var (content, loc, _) = World();
        var juice = new JuiceEffects(content, loc);
        for (int i = 0; i < 40; i++)
        {
            juice.OnLaserHit(i, 0, 0, 1);
            juice.Update(0.001f);
        }

        Assert.InRange(juice.Texts.Count, 2, 25);
    }

    [Fact]
    public void AMilestoneFiresASalvoThatRisesBurstsAndFades()
    {
        var (content, loc, _) = World();
        var juice = new JuiceEffects(content, loc);
        juice.OnVisualEvent(new VisualEvent(VisualEventKind.MilestoneReached, 10, 10, -1));
        Assert.Equal(Fireworks.ShellsPerBurst, juice.Fireworks.ShellCount);
        Assert.True(juice.Pulse.PopCount > 0, "i na zemi pulz");

        // Světlice startují postupně a na vrcholu prasknou do jisker (za 2 s
        // prasknou všechny a jiskry první ještě hoří).
        for (int i = 0; i < 40; i++)
        {
            juice.Update(0.05f);
        }

        Assert.Equal(0, juice.Fireworks.ShellCount);
        Assert.Equal(Fireworks.ShellsPerBurst * Fireworks.SparksPerShell, juice.Fireworks.SparkCount);
        var sink = new RecordingSink();
        juice.Fireworks.Paint(sink);
        Assert.Equal(juice.Fireworks.SparkCount, sink.Fills.Count);

        for (int i = 0; i < 60; i++)
        {
            juice.Update(0.05f);
        }

        Assert.False(juice.Fireworks.IsPlaying);
    }

    [Fact]
    public void TheLaserShinesWhileHeldAndFadesOut()
    {
        var (content, loc, _) = World();
        var juice = new JuiceEffects(content, loc);
        juice.AimLaser(4, 4);
        Assert.True(juice.Laser.IsFiring);
        var sink = new RecordingSink();
        juice.Laser.Paint(sink);
        Assert.Equal(3, sink.Fills.Count);
        Assert.Contains(sink.Fills, fill => fill.Rect.Height == (int)OrbitalLaser.BeamHeight);

        juice.Update(OrbitalLaser.FadeSeconds * 0.5f);
        Assert.True(juice.Laser.IsFiring, "dohasíná, nezhasne skokem");
        juice.Update(OrbitalLaser.FadeSeconds);
        Assert.False(juice.Laser.IsFiring);

        juice.Enabled = false;
        juice.AimLaser(4, 4);
        Assert.False(juice.Laser.IsFiring);
    }

    [Fact]
    public void FinishedMegastructuresPutOnAShowOnSchedule()
    {
        var (content, _, sim) = World();
        int beacon = content.Buildings.IndexOf("fusion_beacon");
        Assert.Equal(PlacementResult.Ok, sim.DebugPlaceBuilding(beacon, 0, 0));
        var painter = new SpectaclePainter(content);
        var view = new RectI(-200, -200, 600, 600);

        // Rozestavěný div mlčí.
        bool anyWhileBuilding = false;
        for (int i = 0; i < 40; i++)
        {
            anyWhileBuilding |= sim.Buildings[0].IsComplete is false && painter.Paint(sim, view, 2f, new RecordingSink()) > 0;
            sim.Tick();
        }

        Assert.False(anyWhileBuilding);
        sim.DebugCompleteConstruction();

        // Za jeden interval (4 s) aspoň jednou hraje a aspoň jednou mlčí.
        int played = 0;
        int silent = 0;
        for (int i = 0; i < Simulation.TicksPerSecond * 4; i++)
        {
            if (painter.Paint(sim, view, 2f, new RecordingSink()) > 0)
            {
                played++;
            }
            else
            {
                silent++;
            }

            sim.Tick();
        }

        Assert.True(played > 0, "maják se nadechl");
        Assert.True(silent > 0, "a zase odpočívá");
        Assert.Equal(0, painter.Paint(sim, view, 0.2f, new RecordingSink()));
    }

    [Fact]
    public void WorkingChimneysSmokeAndFlocksCircleSomewhere()
    {
        var (content, _, sim) = World();
        int works = Enumerable.Range(0, content.Buildings.Count)
            .First(i => AmbientLifePainter.StackKind(content.Buildings[i], 0, 0) == AmbientLifePainter.Stack.Works
                && content.Buildings[i].Category == "power");
        Assert.Equal(PlacementResult.Ok, sim.DebugPlaceBuilding(works, 2, 2));
        sim.DebugCompleteConstruction();
        var painter = new AmbientLifePainter(content);
        var view = new RectI(-100, -100, 400, 400);

        var sink = new RecordingSink();
        painter.Paint(sim, view, 2f, time: 1.3f, sink);
        Assert.True(sink.Fills.Count >= 3, "nad pracující elektrárnou stoupá kouř a chvěje se vzduch");

        // Z výšky nic — tam svítí upečená hustota.
        var far = new RecordingSink();
        painter.Paint(sim, view, 0.3f, 1.3f, far);
        Assert.Empty(far.Fills);

        // Hejna jsou vzácná, ale jsou.
        int flocks = 0;
        for (int y = 0; y < 30; y++)
        {
            for (int x = 0; x < 30; x++)
            {
                flocks += AmbientLifePainter.HasFlock(x, y) ? 1 : 0;
            }
        }

        Assert.InRange(flocks, 900 / AmbientLifePainter.FlockChanceOutOf / 2, 900 / AmbientLifePainter.FlockChanceOutOf * 2);
    }

    [Fact]
    public void SmokeGroupsTogetherPaintExactlyTheWholeSmoke()
    {
        // Unity překresluje kouř po skupinách komínů (jednu za snímek) —
        // skupiny se nesmí překrývat ani nic vynechat.
        var (content, _, sim) = World();
        int house = content.Buildings.IndexOf("house");
        for (int y = 0; y < 12; y++)
        {
            for (int x = 0; x < 12; x++)
            {
                sim.DebugPlaceBuilding(house, x, y);
            }
        }

        sim.DebugCompleteConstruction();
        var painter = new AmbientLifePainter(content);
        var view = new RectI(-100, -100, 400, 400);

        var whole = new RecordingSink();
        painter.PaintSmoke(sim, view, 2f, 1.3f, group: -1, whole);
        var parts = new List<(string Id, float X, float Y, float Width, float Height, Rgba Tint, bool FlipX)>();
        for (int group = 0; group < AmbientLifePainter.SmokeGroups; group++)
        {
            var sink = new RecordingSink();
            painter.PaintSmoke(sim, view, 2f, 1.3f, group, sink);
            Assert.NotEmpty(sink.Sprites);
            parts.AddRange(sink.Sprites);
        }

        // Obláčky jsou měkké kulaté skvrny, ne obdélníčky.
        Assert.NotEmpty(whole.Sprites);
        Assert.Empty(whole.Fills);
        Assert.All(whole.Sprites, puff => Assert.Equal(FxImages.MistId, puff.Id));
        Assert.Equal(whole.Sprites.OrderBy(f => (f.X, f.Y, f.Width, f.Tint.A)),
            parts.OrderBy(f => (f.X, f.Y, f.Width, f.Tint.A)));

        // Celek = kouř + ptáci.
        var all = new RecordingSink();
        painter.Paint(sim, view, 2f, 1.3f, all);
        var birds = new RecordingSink();
        painter.PaintBirds(view, 2f, 1.3f, birds);
        Assert.Equal(whole.Sprites.Count + birds.Sprites.Count, all.Sprites.Count);
        Assert.Equal(birds.Fills.Count, all.Fills.Count);
    }

    private static (GameContent Content, Localization Loc, Simulation Sim) World()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var loc = new Localization(content.Languages, content.Languages[0].Id);
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        return (content, loc, sim);
    }
}
