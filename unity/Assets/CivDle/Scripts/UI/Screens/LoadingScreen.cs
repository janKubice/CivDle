#nullable enable
using System;
using System.Diagnostics;
using CivDle.Core.Sim;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Načítání a dohánění offline času (převod MonoGame <c>LoadingScreen</c>):
    /// ukazatel postupu (ne tři tečky — ty se od zamrznutí nedají rozeznat),
    /// řádek, co se počítá, a tlačítko Přeskočit.
    ///
    /// <para>Dohánění běží po dávkách — nejvýš <see cref="CatchUpMillisPerFrame"/>
    /// ms za snímek, zbytek patří obrazovce, takže okno žije. Ukazatel bere to
    /// pomalejší z minimální doby a postupu dohonu. Přehrávka růstu města za
    /// panelem (MonoGame <c>HistoryPlayback</c>) přijde s časosběrem ve F5.</para>
    /// </summary>
    public sealed class LoadingScreen : UiScreen
    {
        /// <summary>Nejkratší doba načítání — skok z menu rovnou do mapy působil jako záseknutí.</summary>
        public const double MinimumSeconds = 1.0;

        /// <summary>Kolik ms snímku smí dohánění zabrat.</summary>
        public const double CatchUpMillisPerFrame = 6.0;

        private readonly OfflineCatchUp? _catchUp;
        private readonly Action<OfflineSummary?> _onDone;
        private readonly VisualElement _fill;
        private readonly Label _status;
        private readonly Stopwatch _clock = new Stopwatch();
        private double _elapsed;
        private bool _handedOver;

        /// <param name="titleKey">Nadpis (lokalizační klíč).</param>
        /// <param name="catchUp">Dohánění offline času; <c>null</c> = jen minimální doba.</param>
        /// <param name="onDone">Co dál — dostane souhrn dohonu (nebo <c>null</c>).</param>
        public LoadingScreen(UiContext ui, string titleKey, OfflineCatchUp? catchUp, Action<OfflineSummary?> onDone)
            : base(ui, "Loading")
        {
            _catchUp = catchUp is { TotalTicks: > 0 } ? catchUp : null;
            _onDone = onDone;
            Q<Label>("title").text = ui.Loc[titleKey];
            _fill = Q<VisualElement>("bar-fill");
            _status = Q<Label>("status");
            _status.text = _catchUp == null ? " " : ui.Loc["loading.catchingUp"];
            var skip = Q<Button>("skip");
            skip.style.display = _catchUp == null ? DisplayStyle.None : DisplayStyle.Flex;
            skip.clicked += () => _catchUp?.Skip();
        }

        public override bool IsOverlay => false;

        /// <summary>Escape při dohánění přeskočí zbytek (jako tlačítko).</summary>
        public override bool HandleEscape()
        {
            _catchUp?.Skip();
            return true;
        }

        /// <summary>Postup 0–1 (testy).</summary>
        public double Progress { get; private set; }

        public override void Update(float deltaTime)
        {
            _elapsed += deltaTime;
            if (_catchUp is { IsDone: false })
            {
                _clock.Restart();
                try
                {
                    while (!_catchUp.IsDone && _clock.Elapsed.TotalMilliseconds < CatchUpMillisPerFrame)
                    {
                        _catchUp.Advance(1);
                    }
                }
                catch (Exception error)
                {
                    // Chyba uprostřed dohonu nesmí shodit hru: rozehraná partie platí,
                    // dohon skončí s tím, co se stihlo. Stopa jde do logu.
                    UnityEngine.Debug.LogError($"CivDle: dohánění offline času selhalo: {error}");
                    _catchUp.Skip();
                }

                _status.text = Ui.Loc.Format("loading.catchingUpPercent", (int)Math.Round(_catchUp.Progress * 100));
            }

            Progress = _catchUp == null
                ? Math.Min(1.0, _elapsed / MinimumSeconds)
                : Math.Min(Math.Min(1.0, _elapsed / MinimumSeconds), _catchUp.Progress);
            _fill.style.width = Length.Percent((float)(Progress * 100.0));

            if (_handedOver || _elapsed < MinimumSeconds || _catchUp is { IsDone: false })
            {
                return;
            }

            _handedOver = true;
            _onDone(_catchUp?.Finish());
        }
    }
}
