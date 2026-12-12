#nullable enable
using CivDle.Logic.Input;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Rychlost hry pod kartou města: čtyři tlačítka vedle sebe - pauza, 1×,
    /// 2×, 4× - s písmenem klávesy v rohu (mezerník, 1, 2, 3; přenastavitelné
    /// v Ovládání). Dřív jedna ikona v odbočkách, která rychlosti prostřídávala
    /// dokola: hráč musel klikat, aby zjistil, kde je, a do pauzy se dostal
    /// jen přes 4×.
    /// </summary>
    public sealed class SpeedBarView
    {
        private static readonly GameAction[] Actions =
            { GameAction.PauseGame, GameAction.SpeedNormal, GameAction.SpeedFast, GameAction.SpeedFastest };

        private readonly HudContext _hud;
        private readonly Button[] _buttons = new Button[GameSpeed.StepCount];
        private int _shownStep = -1;

        public SpeedBarView(HudContext hud, VisualElement root)
        {
            _hud = hud;
            var bar = root.Q<VisualElement>("speed-bar");
            var loc = hud.Ui.Loc;
            for (int step = 0; step < _buttons.Length; step++)
            {
                int captured = step;
                var button = new Button(() => SetStep(captured)) { text = step == 0 ? string.Empty : $"{GameSpeed.MultiplierOf(step):0}×" };
                button.AddToClassList("civ-button");
                button.AddToClassList("civ-speed-button");
                if (step == 0 && hud.Ui.Icon("ui.pause") is { } pause)
                {
                    var icon = UiKit.Icon(pause, 20f);
                    icon.pickingMode = PickingMode.Ignore;
                    button.Add(icon);
                    button.style.alignItems = Align.Center;
                    button.style.justifyContent = Justify.Center;
                }

                // Číslice jako malý roh tlačítka; mezerník by se do rohu nevešel
                // (ležel přes ikonu pauzy), proto je jen v popisku.
                string keyName = string.Empty;
                if (step < Actions.Length)
                {
                    var key = hud.Ui.Profile.Keys.KeyFor(Actions[step]);
                    if (key != GameKey.None)
                    {
                        keyName = KeyLabel(key);
                        if (key != GameKey.Space)
                        {
                            var hint = new Label(keyName) { pickingMode = PickingMode.Ignore };
                            hint.AddToClassList("civ-speed-key");
                            button.Add(hint);
                        }
                    }
                }

                string tip = (step == 0 ? loc["hud.speed.pause"] : loc["tip.speed"]) + (keyName.Length > 0 ? $"  [{keyName}]" : string.Empty);
                hud.Ui.Tooltips.Attach(button, () => tip);
                bar.Add(button);
                _buttons[step] = button;
            }

            Refresh();
        }

        /// <summary>Přímá volba rychlosti (tlačítko nebo klávesa).</summary>
        public void SetStep(int step)
        {
            _hud.Speed.SetStep(step);
            Refresh();
        }

        /// <summary>Mezerník: pauza a zpět na rychlost, u které hráč byl.</summary>
        public void TogglePause()
        {
            _hud.Speed.TogglePause();
            Refresh();
        }

        /// <summary>Zvýrazní aktuální rychlost (jen při změně).</summary>
        public void Refresh()
        {
            int step = _hud.Speed.Step;
            if (step == _shownStep)
            {
                return;
            }

            _shownStep = step;
            for (int i = 0; i < _buttons.Length; i++)
            {
                _buttons[i].EnableInClassList("civ-selected", i == step && step != 0);
                _buttons[i].EnableInClassList("civ-paused", i == step && step == 0);
            }
        }

        private static string KeyLabel(GameKey key) => key switch
        {
            GameKey.Space => "Space",
            >= GameKey.D0 and <= GameKey.D9 => ((int)(key - GameKey.D0)).ToString(),
            _ => key.ToString(),
        };
    }
}
