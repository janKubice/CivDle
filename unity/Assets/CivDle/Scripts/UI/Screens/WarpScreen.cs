#nullable enable
using System;
using CivDle.Art.Galaxy;
using CivDle.Core.Content;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Krátký přelet mezi světy (svety-design.md 5.5; převod MonoGame
    /// <c>WarpScreen</c>): hvězdy se roztáhnou do čar, uprostřed vyroste
    /// cílová planeta a obraz přejde do jejích mraků.
    ///
    /// <para>Trvá necelé dvě sekundy a klik nebo Escape ho přeskočí —
    /// přepínání světů se dělá často a nesmí zdržovat. Herní scéna se načte
    /// až na konci (<c>next</c>).</para>
    /// </summary>
    public sealed class WarpScreen : UiScreen
    {
        /// <summary>Délka přeletu v sekundách.</summary>
        public const float DurationSeconds = 1.6f;

        private readonly Action _next;
        private readonly StarfieldElement _stars;
        private readonly PlanetView _planet;
        private readonly VisualElement _mist;
        private float _time;
        private bool _done;

        public WarpScreen(UiContext ui, WorldDef target, Action next)
            : base(ui, "Blank")
        {
            _next = next;
            var canvas = Q<VisualElement>("canvas");
            canvas.style.backgroundColor = (Color)new Color32(4, 6, 14, 255);
            _stars = new StarfieldElement(warp: true);
            canvas.Add(_stars);

            var look = target.Planet;
            _planet = new PlanetView(PlanetSurface.FromLook(look, target.Order * 7919L), 256, new Rgba(look.Accent.R, look.Accent.G, look.Accent.B), smooth: true);
            _planet.style.position = Position.Absolute;
            _planet.style.left = Length.Percent(50);
            _planet.style.top = Length.Percent(50);
            _planet.style.translate = new Translate(Length.Percent(-50), Length.Percent(-50));
            canvas.Add(_planet);

            // Na konci přikryjí obraz mraky světa.
            var mist = Color.Lerp(new Color32(look.Accent.R, look.Accent.G, look.Accent.B, 255), Color.white, 0.5f);
            _mist = new VisualElement { pickingMode = PickingMode.Ignore };
            _mist.style.position = Position.Absolute;
            _mist.style.left = 0;
            _mist.style.top = 0;
            _mist.style.right = 0;
            _mist.style.bottom = 0;
            _mist.style.backgroundColor = mist;
            _mist.style.opacity = 0f;
            canvas.Add(_mist);
            canvas.RegisterCallback<PointerDownEvent>(_ => Finish());
            Advance(0f);
        }

        public override bool IsOverlay => false;

        public override void Update(float deltaTime)
        {
            Advance(deltaTime);
            if (_time >= DurationSeconds || Ui.Keyboard.WasPressed(GameKey.Space))
            {
                Finish();
            }
        }

        /// <summary>Escape přelet přeskočí — zavřít ho nejde, cesta už běží.</summary>
        public override bool HandleEscape()
        {
            Finish();
            return true;
        }

        public override void Dispose()
        {
            base.Dispose();
            _planet.Dispose();
            _stars.Dispose();
        }

        private void Advance(float deltaTime)
        {
            _time += deltaTime;
            float t = Mathf.Clamp01(_time / DurationSeconds);

            // Rychlost roste v první polovině a v druhé klesá, jak loď brzdí.
            _stars.WarpSpeed = Mathf.Sin(t * Mathf.PI);
            _stars.Tick(deltaTime);
            _planet.Tick(deltaTime, 0.05f);

            // Planeta roste z tečky do celé obrazovky.
            var size = Root.layout.size;
            float screen = float.IsNaN(size.x) || size.x < 1f ? 1280f : Mathf.Max(size.x, size.y);
            float diameter = 16f + t * t * screen * 1.4f;
            float scale = diameter / _planet.Diameter;
            _planet.style.scale = new Scale(new Vector3(scale, scale, 1f));
            _mist.style.opacity = Mathf.Clamp01((t - 0.7f) / 0.3f);
        }

        private void Finish()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            _next();
        }
    }
}
