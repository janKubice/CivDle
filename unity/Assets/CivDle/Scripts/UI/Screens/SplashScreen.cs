#nullable enable
using CivDle.Logic.Input;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Úvod při spuštění hry: logo studia StarSoftware, pak znak a jméno hry
    /// s pruhem načítání, nakonec se celé rozplyne do hlavního menu, které už
    /// pod ním stojí. Hra je v té chvíli načtená - úvod je „falešné" načítání,
    /// které dá logům chvíli, ne čekání na data.
    ///
    /// <para>Klik, Escape, Enter nebo mezerník úvod přeskočí. Neukazuje se
    /// v testech ani nástrojích (focení, smoke) - spouští ho jen
    /// <c>GameBootstrap</c> při běžném startu.</para>
    ///
    /// <para>Obrázky jsou v <c>Resources/Brand</c> (vyrábí je
    /// <c>tools/make_brand_assets.py</c>); když chybí, úvod ukáže jen texty.</para>
    /// </summary>
    public sealed class SplashScreen : UiScreen
    {
        /// <summary>Jak dlouho svítí logo studia (s).</summary>
        public const float StudioSeconds = 1.8f;

        /// <summary>Jak dlouho trvá „načítání" se znakem hry (s).</summary>
        public const float GameSeconds = 2.0f;

        /// <summary>Rozplynutí do menu (s).</summary>
        public const float FadeSeconds = 0.6f;

        private readonly VisualElement _studio;
        private readonly VisualElement _game;
        private readonly VisualElement _fill;
        private float _time;

        public SplashScreen(UiContext ui)
            : base(ui, "Blank")
        {
            Root.AddToClassList("civ-splash");
            Root.pickingMode = PickingMode.Position;
            Root.RegisterCallback<PointerDownEvent>(_ => Skip());

            _studio = new VisualElement { pickingMode = PickingMode.Ignore };
            _studio.AddToClassList("civ-splash-layer");
            var studioLogo = new VisualElement { pickingMode = PickingMode.Ignore };
            studioLogo.AddToClassList("civ-splash-studio");
            if (Resources.Load<Texture2D>("Brand/starsoftware") is { } studio)
            {
                studioLogo.style.backgroundImage = new StyleBackground(studio);
            }

            _studio.Add(studioLogo);
            Root.Add(_studio);

            _game = new VisualElement { pickingMode = PickingMode.Ignore };
            _game.AddToClassList("civ-splash-layer");
            var emblem = new VisualElement { pickingMode = PickingMode.Ignore };
            emblem.AddToClassList("civ-splash-emblem");
            if (Resources.Load<Texture2D>("Brand/emblem") is { } texture)
            {
                emblem.style.backgroundImage = new StyleBackground(texture);
            }

            _game.Add(emblem);
            var title = UiKit.Label("CivDle", "civ-splash-title");
            title.pickingMode = PickingMode.Ignore;
            _game.Add(title);
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("civ-splash-bar");
            _fill = new VisualElement { pickingMode = PickingMode.Ignore };
            _fill.AddToClassList("civ-splash-fill");
            bar.Add(_fill);
            _game.Add(bar);
            var loading = UiKit.Label(ui.Loc["splash.loading"], "civ-splash-loading");
            loading.pickingMode = PickingMode.Ignore;
            _game.Add(loading);
            Root.Add(_game);
            Apply();
        }

        public override bool HandleEscape()
        {
            Skip();
            return true;
        }

        public override void Update(float deltaTime)
        {
            var keys = Ui.Keyboard;
            if (keys.WasPressed(GameKey.Enter) || keys.WasPressed(GameKey.Space))
            {
                Skip();
                return;
            }

            _time += Mathf.Min(deltaTime, 0.1f); // hitch při načítání menu nesmí úvod přeskočit
            Apply();
            if (_time >= StudioSeconds + GameSeconds + FadeSeconds)
            {
                Close();
            }
        }

        private void Skip()
        {
            _time = Mathf.Max(_time, StudioSeconds + GameSeconds);
            Apply();
        }

        private void Apply()
        {
            // Logo studia: náběh, chvíle klidu, doznění.
            float studio = _time < StudioSeconds
                ? Mathf.Clamp01(Mathf.Min(_time / 0.45f, (StudioSeconds - _time) / 0.45f))
                : 0f;
            _studio.style.opacity = studio;

            float game = _time < StudioSeconds ? 0f : Mathf.Clamp01((_time - StudioSeconds) / 0.4f);
            _game.style.opacity = game;
            float progress = Mathf.Clamp01((_time - StudioSeconds) / GameSeconds);
            _fill.style.width = Length.Percent(Mathf.SmoothStep(0f, 1f, progress) * 100f);

            float fade = Mathf.Clamp01((_time - StudioSeconds - GameSeconds) / FadeSeconds);
            Root.style.opacity = 1f - fade;
        }
    }
}
