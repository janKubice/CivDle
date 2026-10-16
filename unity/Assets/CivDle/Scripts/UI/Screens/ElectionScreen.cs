#nullable enable
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Volby (převod MonoGame <c>ElectionScreen</c>): kandidátka programů,
    /// hráč vybere jeden a ten dává městu bonus po celé volební období.
    ///
    /// <para>Zavřít se dá i bez volby — volby běží na pozadí a když si hráč
    /// nevybere, rozhodne se to za něj. Idle hra nesmí čekat na klik.</para>
    /// </summary>
    public sealed class ElectionScreen : DialogScreen
    {
        /// <summary>Rámeček nezvolených programů (akcent ztlumený na 55 %).</summary>
        private static readonly Rgba DimAccent = new Rgba(96, 196, 220, 140);

        private readonly Simulation _simulation;

        public ElectionScreen(UiContext ui, Simulation simulation)
            : base(ui, 480f)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var elections = Ui.Content.Elections;
            SetTitle(loc["election.title"], loc.Format("election.subtitle", elections.TermDays));
            TitleLabel.style.color = UiKit.Color(UiPalette.Accent);

            // Stav: kdo vládne teď a kolik zbývá — hráč se sem podívá i mimo volby.
            Line(Body, sim.HasElected
                ? loc.Format("election.current", loc[elections.Candidates[sim.ElectedCandidate].NameKey])
                : loc["election.none"], UiPalette.Text, center: true);
            Line(Body, loc.Format("election.daysLeft", sim.DaysUntilElection), LightGray, center: true);

            for (int slot = 0; slot < sim.BallotSize; slot++)
            {
                CandidateCard(Body, slot);
            }

            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Jeden program na kandidátce: jméno, slib a tlačítko zvolit.</summary>
        private void CandidateCard(VisualElement parent, int slot)
        {
            var loc = Ui.Loc;
            int candidateIndex = _simulation.BallotAt(slot);
            var candidate = Ui.Content.Elections.Candidates[candidateIndex];
            bool elected = _simulation.ElectedCandidate == candidateIndex;

            var card = Card(parent, elected ? UiPalette.Panel : UiPalette.PanelDeep, elected ? UiPalette.Good : DimAccent);
            Line(card, loc[candidate.NameKey], elected ? UiPalette.Good : UiPalette.TextBright);
            Line(card, loc[candidate.DescriptionKey], UiPalette.Text);
            if (!elected)
            {
                SmallButton(card, loc["hud.election"], () =>
                {
                    _simulation.ElectCandidate(candidateIndex);
                    Rebuild();
                }, tooltip: loc["tip.election"]).style.alignSelf = Align.FlexStart;
            }
        }
    }
}
