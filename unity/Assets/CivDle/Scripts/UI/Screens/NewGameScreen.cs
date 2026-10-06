#nullable enable
using CivDle.Core.WorldGen;
using CivDle.UI.Controls;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Vlastní svět (převod MonoGame <c>NewGameScreen</c>): seed, typ světa,
    /// režim (normální / pískoviště) a obrana. Obrana se nabízí, jen když ji
    /// obsah má, a nikdy v demu — ukázka je o jádru hry.
    /// </summary>
    public sealed class NewGameScreen : UiScreen
    {
        private readonly TextField _seed;
        private CycleSelector? _preset;
        private CycleSelector? _mode;
        private CycleSelector? _frontier;
        private int _presetIndex;
        private bool _sandbox;
        private bool _frontierOn;

        public NewGameScreen(UiContext ui)
            : base(ui, "NewGame")
        {
            _presetIndex = ui.Content.WorldGen.DefaultPresetIndex;
            _seed = Q<TextField>("seed");
            _seed.value = SeedUtil.NewRandom().ToString();
            Q<Button>("seed-random").clicked += () => _seed.value = SeedUtil.NewRandom().ToString();
            Build();
        }

        public override bool IsOverlay => false;

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        private void Build()
        {
            var loc = Ui.Loc;
            var worldGen = Ui.Content.WorldGen;
            Replace(ref _preset, "preset-row", new CycleSelector(worldGen.Presets.Count, _presetIndex, i => loc[worldGen.Presets[i].NameKey]));
            _preset!.SelectionChanged += i => _presetIndex = i;
            Replace(ref _mode, "mode-row", new CycleSelector(2, _sandbox ? 1 : 0, i => loc[i == 0 ? "newgame.mode.normal" : "newgame.mode.sandbox"]));
            _mode!.SelectionChanged += i => _sandbox = i == 1;

            bool frontierAvailable = !Ui.IsDemo && Ui.Content.Frontier.IsAvailable;
            Q<VisualElement>("frontier-block").style.display = frontierAvailable ? DisplayStyle.Flex : DisplayStyle.None;
            Replace(ref _frontier, "frontier-row", new CycleSelector(2, _frontierOn ? 1 : 0, i => loc[i == 0 ? "newgame.frontier.off" : "newgame.frontier.on"]));
            _frontier!.SelectionChanged += i => _frontierOn = i == 1;

            var buttons = Q<VisualElement>("buttons");
            buttons.Clear();
            buttons.Add(UiKit.MenuButton(loc["newgame.create"], Start));
            buttons.Add(UiKit.MenuButton(loc["newgame.back"], Close));
        }

        private void Replace(ref CycleSelector? field, string row, CycleSelector selector)
        {
            field?.RemoveFromHierarchy();
            field = selector;
            Q<VisualElement>(row).Add(selector);
        }

        private void Start() =>
            Ui.Flow.StartCustom(SeedUtil.Parse(_seed.value ?? string.Empty), _presetIndex, _sandbox, _frontierOn && !Ui.IsDemo);
    }
}
