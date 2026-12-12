#nullable enable
using System;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Potvrzení nevratné akce (přepsání uložené hry): nadpis, vysvětlení
    /// a dvě tlačítka. Escape i „Zpět" nic neudělají - výchozí volba je ta
    /// bezpečná.
    /// </summary>
    public sealed class ConfirmScreen : DialogScreen
    {
        private readonly string _title;
        private readonly string _text;
        private readonly string _confirm;
        private readonly Action _onConfirm;

        public ConfirmScreen(UiContext ui, string title, string text, string confirm, Action onConfirm)
            : base(ui, 480f)
        {
            _title = title;
            _text = text;
            _confirm = confirm;
            _onConfirm = onConfirm;
            Rebuild();
        }

        protected override void Build()
        {
            SetTitle(_title);
            Line(Body, _text, UiPalette.Text, center: true);
            var confirm = AddButton(_confirm, () =>
            {
                Close();
                _onConfirm();
            });
            confirm.AddToClassList("civ-danger");
            AddButton(Ui.Loc["panel.back"], Close);
        }
    }
}
