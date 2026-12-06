#nullable enable
using System.Collections.Generic;
using CivDle.Logic.Input;
using UnityEngine.UIElements;

namespace CivDle.UI
{
    /// <summary>
    /// Zásobník obrazovek (MonoGame <c>ScreenManager.Push/Pop/ReplaceAll</c>)
    /// nad vrstvou obrazovek panelu.
    ///
    /// <list type="bullet">
    /// <item><description>Překryv (<see cref="IUiScreen.IsOverlay"/>) nechá
    /// obrazovky pod sebou vidět; ne-překryv je schová — přesně jako MonoGame
    /// kreslil od poslední ne-překryvové obrazovky nahoru.</description></item>
    /// <item><description>Klávesy dostává jen vrchní obrazovka (Escape přes
    /// <see cref="IUiScreen.HandleEscape"/>); myš řeší UI Toolkit sám —
    /// zakryté obrazovky jsou skryté, takže na ně nejde kliknout.</description></item>
    /// <item><description>Při změně jazyka se všem obrazovkám přeloží texty.</description></item>
    /// </list>
    /// </summary>
    public sealed class ScreenStack
    {
        private readonly UiContext _ui;
        private readonly List<IUiScreen> _screens = new List<IUiScreen>();

        public ScreenStack(UiContext ui)
        {
            _ui = ui;
            ui.Loc.LanguageChanged += OnLanguageChanged;
        }

        /// <summary>Počet obrazovek.</summary>
        public int Count => _screens.Count;

        /// <summary>Vrchní obrazovka; <c>null</c>, když je zásobník prázdný (hraje se bez obrazovky).</summary>
        public IUiScreen? Top => _screens.Count > 0 ? _screens[_screens.Count - 1] : null;

        /// <summary>Je nějaká obrazovka, která chytá vstup (hra pod ní nemá reagovat na klávesy)?</summary>
        public bool IsBlocking => _screens.Count > 0;

        public void Push(IUiScreen screen)
        {
            _ui.Tooltips.HideAll();
            _screens.Add(screen);
            _ui.ScreenLayer.Add(screen.Root);
            Refresh();
            screen.OnActivated();
        }

        public void Pop()
        {
            if (_screens.Count == 0)
            {
                return;
            }

            _ui.Tooltips.HideAll();
            var top = _screens[_screens.Count - 1];
            _screens.RemoveAt(_screens.Count - 1);
            top.Root.RemoveFromHierarchy();
            top.Dispose();
            Refresh();
            Top?.OnActivated();
        }

        /// <summary>Zavře všechno a otevře <paramref name="screen"/> (přechod menu ↔ hra).</summary>
        public void ReplaceAll(IUiScreen? screen)
        {
            _ui.Tooltips.HideAll();
            foreach (var existing in _screens)
            {
                existing.Root.RemoveFromHierarchy();
                existing.Dispose();
            }

            _screens.Clear();
            if (screen != null)
            {
                Push(screen);
            }
        }

        /// <summary>Zavře všechny obrazovky daného typu nad hrou (návrat do hry).</summary>
        public void Clear() => ReplaceAll(null);

        /// <summary>Je obrazovka typu <typeparamref name="T"/> nahoře?</summary>
        public bool IsTop<T>() where T : IUiScreen => Top is T;

        /// <summary>Je obrazovka typu <typeparamref name="T"/> kdekoli v zásobníku (třeba pod dialogem)?</summary>
        public bool Contains<T>() where T : IUiScreen
        {
            for (int i = 0; i < _screens.Count; i++)
            {
                if (_screens[i] is T)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Snímek: Escape a obnova vrchní obrazovky. Vrací, jestli nějaká obrazovka vstup vzala.</summary>
        public bool Update(float deltaTime)
        {
            var top = Top;
            if (top == null)
            {
                return false;
            }

            if (_ui.Keyboard.WasPressed(GameKey.Escape))
            {
                top.HandleEscape();
                return true;
            }

            top.Update(deltaTime);
            return true;
        }

        private void Refresh()
        {
            int first = _screens.Count - 1;
            while (first > 0 && _screens[first].IsOverlay)
            {
                first--;
            }

            for (int i = 0; i < _screens.Count; i++)
            {
                _screens[i].Root.style.display = i >= first ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void OnLanguageChanged()
        {
            foreach (var screen in _screens)
            {
                screen.OnLanguageChanged();
            }
        }
    }
}
