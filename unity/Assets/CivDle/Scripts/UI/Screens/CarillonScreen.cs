#nullable enable
using CivDle.Core.Sim;
using CivDle.Logic.Audio;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Notový editor zvonohry (převod MonoGame <c>CarillonScreen</c>): osm
    /// tónů, které město zahraje, když se slaví.
    ///
    /// <para>Idle hra je hodiny tiché práce s čísly, kde je každé rozhodnutí
    /// lepší, nebo horší. Melodie je jediná věc, u které <b>není správná
    /// odpověď</b> — a proto je jediná, která je hráčova.</para>
    ///
    /// <para>Editor je záměrně hloupý: osm sloupců, v každém tlačítko, které
    /// tón posune o stupeň výš a nahoře přeteče do pauzy. Tón se ozve hned po
    /// kliknutí; ukázka celé melodie jde přes přehrávač hry
    /// (<see cref="CarillonPlayer"/>), který hraje i s otevřeným panelem —
    /// právě znějící tón se zvýrazní.</para>
    /// </summary>
    public sealed class CarillonScreen : DialogScreen
    {
        private readonly Simulation _simulation;
        private readonly CarillonPlayer _player;
        private readonly Button?[] _notes = new Button?[Carillon.NoteCount];
        private int _shownNote = -1;

        public CarillonScreen(UiContext ui, Simulation simulation, CarillonPlayer player)
            : base(ui, 620f)
        {
            _simulation = simulation;
            _player = player;
            Rebuild();
        }

        /// <summary>Tlačítko tónu (testy).</summary>
        public Button? NoteButton(int index) => _notes[index];

        /// <summary>Klik na tón: o stupeň výš, z nejvyššího do pauzy, z pauzy na nejnižší.</summary>
        public void Cycle(int index)
        {
            var carillon = _simulation.Carillon;
            carillon.Set(index, Next(carillon[index]));

            // Ozve se hned: bez toho by hráč skládal poslepu.
            Ui.Sounds.PlayBell(carillon[index]);
            Rebuild();
        }

        /// <summary>Zahraje celou melodii (stejně jako o slavnosti).</summary>
        public void PlayPreview() => _player.Play(_simulation.Carillon.Notes);

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            int current = _player.SoundingNote;
            if (current != _shownNote)
            {
                Highlight(_shownNote, on: false);
                _shownNote = current;
                Highlight(_shownNote, on: true);
            }
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["carillon.title"]);
            TitleLabel.style.color = UiKit.Color(UiPalette.TextBright);
            Line(Body, loc["carillon.desc"], UiPalette.Text);

            var row = ChipRow(Body);
            row.style.justifyContent = Justify.Center;
            var carillon = _simulation.Carillon;
            for (int i = 0; i < Carillon.NoteCount; i++)
            {
                int index = i;
                int note = carillon[i];
                var button = SmallButton(row, note == Carillon.Rest ? loc["carillon.rest"] : (note + 1).ToString(), () => Cycle(index));
                button.style.minWidth = 52f;
                _notes[i] = button;
            }

            _shownNote = -1;
            AddButton(loc["carillon.play"], PlayPreview);
            AddButton(loc["carillon.reset"], () =>
            {
                _simulation.Carillon.Reset();
                Rebuild();
            });
            AddButton(loc["panel.close"], Close);
        }

        private void Highlight(int index, bool on)
        {
            if (index >= 0 && index < _notes.Length && _notes[index] is { } button)
            {
                button.style.color = on ? UiKit.Color(UiPalette.Accent) : new StyleColor(StyleKeyword.Null);
            }
        }

        private static int Next(int note) => note + 1 >= Carillon.Degrees ? Carillon.Rest : note + 1;
    }
}
