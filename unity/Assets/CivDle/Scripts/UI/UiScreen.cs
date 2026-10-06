#nullable enable
using System;
using UnityEngine.UIElements;

namespace CivDle.UI
{
    /// <summary>
    /// Obrazovka v <see cref="ScreenStack"/> — obdoba MonoGame <c>IScreen</c>:
    /// strom prvků UI, informace, jestli je překryvem nad předchozí obrazovkou,
    /// a snímek (kvůli klávesám a živým číslům).
    /// </summary>
    public interface IUiScreen : IDisposable
    {
        /// <summary>Kořen obrazovky (vloží ho zásobník do vrstvy obrazovek).</summary>
        VisualElement Root { get; }

        /// <summary>Překryv nechá předchozí obrazovku vidět (pauza nad hrou); jinak ji skryje.</summary>
        bool IsOverlay { get; }

        /// <summary>Obrazovka je zase nahoře (přišla nebo se nad ní něco zavřelo).</summary>
        void OnActivated();

        /// <summary>Snímek, dokud je obrazovka nahoře.</summary>
        void Update(float deltaTime);

        /// <summary>Hráč stiskl Escape; vrací, jestli ho obrazovka spotřebovala.</summary>
        bool HandleEscape();

        /// <summary>Jazyk se změnil — dynamické texty se mají přestavět.</summary>
        void OnLanguageChanged();
    }

    /// <summary>
    /// Základ obrazovky z UXML šablony: naklonuje šablonu z katalogu,
    /// přeloží <c>LocLabel</c>/<c>LocButton</c>, Escape ji zavře.
    /// Controller potomka jen naváže data a akce (§8 architektury).
    /// </summary>
    public abstract class UiScreen : IUiScreen
    {
        protected UiScreen(UiContext ui, string template)
        {
            Ui = ui;
            Root = ui.Catalog.Instantiate(template);
            Root.name = template;
            Root.AddToClassList("civ-screen");
            UiKit.Localize(Root, ui.Loc, ui.Tooltips);
        }

        protected UiContext Ui { get; }

        public VisualElement Root { get; }

        public virtual bool IsOverlay => true;

        public virtual void OnActivated()
        {
        }

        public virtual void Update(float deltaTime)
        {
        }

        /// <summary>Výchozí: Escape obrazovku zavře.</summary>
        public virtual bool HandleEscape()
        {
            Close();
            return true;
        }

        public virtual void OnLanguageChanged() => UiKit.Localize(Root, Ui.Loc, Ui.Tooltips);

        public virtual void Dispose()
        {
        }

        /// <summary>Zavře tuhle obrazovku, je-li nahoře.</summary>
        protected void Close()
        {
            if (Ui.Screens.Top == this)
            {
                Ui.Screens.Pop();
            }
        }

        /// <summary>Prvek šablony podle jména — chybějící prvek je chyba šablony, ne tichý null.</summary>
        protected T Q<T>(string name) where T : VisualElement =>
            Root.Q<T>(name) ?? throw new InvalidOperationException($"Šablona {Root.name} nemá prvek '{name}' ({typeof(T).Name}).");
    }
}
