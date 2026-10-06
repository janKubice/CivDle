#nullable enable
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Jak hrát (převod MonoGame <c>HowToPlayScreen</c>): šest kroků jádra,
    /// vrstvy nad ním (obrana, pískoviště…), o kterých by se hráč jinak
    /// nedozvěděl, a režimy. Přes hru ztmaví pozadí, z menu ne.
    /// </summary>
    public sealed class HowToPlayScreen : UiScreen
    {
        private const int StepCount = 6;
        private const int ExtraCount = 7;

        public HowToPlayScreen(UiContext ui, bool dimBackground = true)
            : base(ui, "HowToPlay")
        {
            Root.Q<VisualElement>("howto-root")?.EnableInClassList("civ-dim", dimBackground);
            Build();
        }

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        private void Build()
        {
            var loc = Ui.Loc;
            var steps = Q<VisualElement>("steps");
            steps.Clear();
            for (int i = 1; i <= StepCount; i++)
            {
                steps.Add(UiKit.Label(loc[$"howto.{i}"], "civ-wrap"));
            }

            var more = Q<VisualElement>("more");
            more.Clear();
            for (int i = 1; i <= ExtraCount; i++)
            {
                more.Add(UiKit.Label(loc[$"howto.more.{i}"], "civ-wrap"));
            }

            var buttons = Q<VisualElement>("buttons");
            buttons.Clear();
            buttons.Add(UiKit.MenuButton(loc["settings.back"], Close));
        }
    }
}
