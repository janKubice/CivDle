#nullable enable
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Doktríny (převod MonoGame <c>DoctrinesScreen</c>): cesta, kterou se
    /// civilizace vydala. Dokud není vybráno, ukazuje <b>cesty vedle sebe</b>
    /// — hráč potřebuje vidět, co si volbou zavře. Po volbě ukazuje jen
    /// <b>tu jednu</b> a její uzly; nabízet dál i ostatní by slibovalo něco,
    /// co si už koupit nemůže.
    ///
    /// <para>Pravidla (aktivní jen jedna, prerekvizity, cena) jsou v simulaci.</para>
    /// </summary>
    public sealed class DoctrinesScreen : DialogScreen
    {
        private readonly Simulation _simulation;

        public DoctrinesScreen(UiContext ui, Simulation simulation)
            : base(ui, 760f)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["doctrines.title"]);
            Line(Body, loc["doctrines.desc"], UiPalette.Text);
            Line(Body, loc.Format("doctrines.points", Numbers.Format(_simulation.PrestigePoints)), UiPalette.Accent);

            var list = RememberScroll(380f);
            if (_simulation.Doctrine is { } chosen)
            {
                DoctrineCard(list, chosen, _simulation.DoctrineIndex, showNodes: true);
            }
            else
            {
                var catalog = Ui.Content.Doctrines;
                for (int i = 0; i < catalog.Count; i++)
                {
                    DoctrineCard(list, catalog[i], i, showNodes: false);
                }
            }

            Body.Add(list);

            // Věta o vracení bodů je tady schválně: bez ní vypadá volba jako
            // past a hráč si ji radši nechá „na potom", což znamená napořád.
            Line(Body, loc["doctrines.resetHint"], UiPalette.TextDim);
            AddButton(loc["panel.close"], Close);
        }

        private void DoctrineCard(VisualElement list, DoctrineDef doctrine, int index, bool showNodes)
        {
            var loc = Ui.Loc;
            var card = Card(list, UiPalette.PanelDeep);
            Line(card, loc[doctrine.NameKey], UiPalette.TextBright);
            Line(card, loc[doctrine.DescriptionKey], UiPalette.Text);
            if (!showNodes)
            {
                SmallButton(card, loc["doctrines.choose"], () =>
                {
                    _simulation.TryChooseDoctrine(index);
                    Rebuild();
                }).style.alignSelf = Align.FlexStart;
                return;
            }

            Line(card, loc["doctrines.chosen"], UiPalette.Good);
            for (int i = 0; i < doctrine.Nodes.Count; i++)
            {
                NodeRow(card, doctrine, i);
            }
        }

        private void NodeRow(VisualElement card, DoctrineDef doctrine, int nodeIndex)
        {
            var loc = Ui.Loc;
            var node = doctrine.Nodes[nodeIndex];
            bool owned = _simulation.IsDoctrineNodeOwned(nodeIndex);
            var row = Row(card);
            var name = Line(row, loc[doctrine.NodeNameKey(nodeIndex)], owned ? UiPalette.Good : UiPalette.Text);
            name.style.marginRight = 8f;
            if (owned)
            {
                Line(row, loc["doctrines.owned"], UiPalette.Good);
                return;
            }

            // Nesplněná prerekvizita se řekne jménem. „Zamčeno" bez důvodu je
            // ta nejhorší podoba stromu — hráč pak zkouší klikat naslepo.
            if (MissingPrerequisite(doctrine, node) is { } missing)
            {
                Line(row, loc.Format("doctrines.needs", loc[missing]), UiPalette.TextDim);
                return;
            }

            SmallButton(row, loc.Format("doctrines.buy", node.Cost), () =>
            {
                _simulation.TryBuyDoctrineNode(nodeIndex);
                Rebuild();
            }, _simulation.CanBuyDoctrineNode(nodeIndex));
        }

        /// <summary>Klíč jména prvního nekoupeného předchůdce, nebo <c>null</c>.</summary>
        private string? MissingPrerequisite(DoctrineDef doctrine, DoctrineNodeDef node)
        {
            for (int i = 0; i < node.PrerequisiteIndices.Count; i++)
            {
                int required = node.PrerequisiteIndices[i];
                if (!_simulation.IsDoctrineNodeOwned(required))
                {
                    return doctrine.NodeNameKey(required);
                }
            }

            return null;
        }
    }
}
