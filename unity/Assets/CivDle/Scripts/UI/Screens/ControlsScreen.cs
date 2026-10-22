#nullable enable
using System;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Ovládání (převod MonoGame <c>ControlsScreen</c>): seznam akcí s klávesou
    /// a přemapování „klikni a zmáčkni". Hráč, který si nepamatuje, že
    /// inspektor hrdel je na B, ho jinak nemá jak najít — a kdo má jiné
    /// rozložení než QWERTY, nemá jak si ho přendat.
    ///
    /// <para>Escape čekání zruší — právě Escape se přemapovat nedá a je to
    /// jediná klávesa, kterou má každý v ruce jistě. Obsazená klávesa se
    /// odmítne i s tím, kdo ji drží: tiše přebít jinou akci by znamenalo
    /// přijít o zkratku, o které hráč neví. Mapu drží <see cref="KeyMap"/>,
    /// ukládá se s profilem.</para>
    /// </summary>
    public sealed class ControlsScreen : DialogScreen
    {
        /// <summary>Co se přemapovat nedá, ale hráč to musí vědět.</summary>
        private static readonly string[] FixedControls =
        {
            "controls.fixed.escape",
            "controls.fixed.mouse",
            "controls.fixed.wheel",
            "controls.fixed.rightClick",
            "controls.fixed.drag",
            "controls.fixed.pad",
        };

        private static readonly GameKey[] AllKeys = (GameKey[])Enum.GetValues(typeof(GameKey));
        private static readonly GameAction[] AllActions = (GameAction[])Enum.GetValues(typeof(GameAction));

        /// <summary>Na kterou akci se právě čeká stisk; <c>null</c> = na žádnou.</summary>
        private GameAction? _waitingFor;

        private string _note = string.Empty;
        private Rgba _noteColor = UiPalette.Text;

        public ControlsScreen(UiContext ui)
            : base(ui, 640f)
        {
            Rebuild();
        }

        /// <summary>Escape při čekání na klávesu čekání zruší, jinak zavře obrazovku.</summary>
        public override bool HandleEscape()
        {
            if (_waitingFor != null)
            {
                _waitingFor = null;
                Note(Ui.Loc["controls.cancelled"], UiPalette.Text);
                return true;
            }

            return base.HandleEscape();
        }

        public override void Update(float deltaTime)
        {
            if (_waitingFor is not { } action)
            {
                return;
            }

            foreach (var key in AllKeys)
            {
                if (key is GameKey.None or GameKey.Escape || !Ui.Keyboard.WasPressed(key))
                {
                    continue;
                }

                Assign(action, key);
                return;
            }
        }

        /// <summary>Začne čekat na klávesu pro akci (tlačítko, testy).</summary>
        internal void Listen(GameAction action)
        {
            _waitingFor = action;
            _note = string.Empty;
            Rebuild();
        }

        /// <summary>Přiřadí klávesu akci, nebo odmítne obsazenou (testy, stisk).</summary>
        internal void Assign(GameAction action, GameKey key)
        {
            _waitingFor = null;
            var keys = Ui.Profile.Keys;
            if (keys.ConflictOf(key, action) is { } taken)
            {
                Note(Ui.Loc.Format("controls.conflict", KeyName(key), Ui.Loc[LabelKey(taken)]), UiPalette.Warn);
                return;
            }

            keys.Rebind(action, key);
            Ui.Profile.Save();
            Note(Ui.Loc["controls.changed"], UiPalette.Good);
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var keys = Ui.Profile.Keys;
            SetTitle(loc["controls.title"], loc["controls.hint"]);
            var list = RememberScroll(400f);
            foreach (var action in AllActions)
            {
                var captured = action;
                var row = Row(Card(list));
                Cell(row, loc[LabelKey(action)], 300f, UiPalette.Text);
                SmallButton(row, _waitingFor == action ? loc["controls.press"] : KeyCaption(keys, action), () => Listen(captured)).style.marginRight = 8f;

                // „Výchozí" jen u přemapovaných: u ostatních by nic nedělalo.
                if (keys.KeyFor(action) != KeyMap.DefaultFor(action))
                {
                    SmallButton(row, loc["controls.reset"], () =>
                    {
                        keys.Reset(captured);
                        Ui.Profile.Save();
                        Rebuild();
                    });
                }
            }

            // Myš a ovladač se nepřemapovávají, ale hráč musí vědět, že existují.
            Header(list, loc["controls.fixed"]);
            foreach (string key in FixedControls)
            {
                Line(list, loc[key], UiPalette.Text);
            }

            Body.Add(list);
            if (_note.Length > 0)
            {
                Line(Body, _note, _noteColor);
            }

            AddButton(loc["controls.resetAll"], () =>
            {
                keys.ResetAll();
                Ui.Profile.Save();
                Note(loc["controls.reset"], UiPalette.Good);
            });
            AddButton(loc["panel.close"], Close);
        }

        private void Note(string text, Rgba color)
        {
            _note = text;
            _noteColor = color;
            Rebuild();
        }

        /// <summary>Klávesa akce i s alternativou („W nebo ↑").</summary>
        private string KeyCaption(KeyMap keys, GameAction action)
        {
            string primary = KeyName(keys.KeyFor(action));
            return keys.AlternateFor(action) is { } alternate
                ? Ui.Loc.Format("controls.orKey", primary, KeyName(alternate))
                : primary;
        }

        /// <summary>Jméno klávesy pro hráče — šipky jako šipky, číslice jako číslice.</summary>
        internal static string KeyName(GameKey key) => key switch
        {
            GameKey.Up => "↑",
            GameKey.Down => "↓",
            GameKey.Left => "←",
            GameKey.Right => "→",
            GameKey.OemComma => ",",
            GameKey.OemPeriod => ".",
            GameKey.Space => "Space",
            >= GameKey.D0 and <= GameKey.D9 => ((int)(key - GameKey.D0)).ToString(),
            _ => key.ToString(),
        };

        private static string LabelKey(GameAction action)
        {
            string name = action.ToString();
            return $"controls.action.{char.ToLowerInvariant(name[0])}{name.Substring(1)}";
        }
    }
}
