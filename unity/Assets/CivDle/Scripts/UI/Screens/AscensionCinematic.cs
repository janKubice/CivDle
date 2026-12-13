#nullable enable
using System;
using CivDle.Core.Sim;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Animace Vzestupu: město se rozzáří a „vystoupá" do světla, pod bílým
    /// zábleskem se provede samotný Vzestup a záblesk pak odhalí novou krajinu.
    ///
    /// <list type="number">
    /// <item><description><b>Stoupání</b> (0–<see cref="RiseEnd"/> s): kamera se
    /// pomalu oddálí nad město, okraje obrazovky zezlátnou a z města stoupají
    /// jiskry světla; zvonkohra hraje stoupající tóny.</description></item>
    /// <item><description><b>Záblesk</b> (do <see cref="FlashPeak"/> s): od středu
    /// se rozběhne zářivý prstenec a obraz se rozzáří do bílé.</description></item>
    /// <item><description><b>Vzestup</b> v nejsvětlejší chvíli — město zmizí pod
    /// bílou, ne před očima, a kamera se přesune na nový začátek.</description></item>
    /// <item><description><b>Odhalení</b> (do <see cref="EndTime"/> s): bílá opadne,
    /// nápis s úrovní Vzestupu a novým měřítkem, pak bilance běhu.</description></item>
    /// </list>
    ///
    /// <para>Dřív Vzestup smazal město okamžitě za dialogem — největší okamžik
    /// hry vypadal jako „smazat save". Klik, Escape, Enter nebo mezerník animaci
    /// zkrátí (Vzestup se provede hned, pak už jen doznění).</para>
    ///
    /// <para>Vrstva: UI. Simulaci mění jen jednou, přes předaný
    /// <c>performAscend</c> (stejná cesta jako dřív z dialogu); kameru jen
    /// posouvá. Textury záře a prstence se generují při otevření a při zavření
    /// uvolní.</para>
    /// </summary>
    public sealed class AscensionCinematic : UiScreen
    {
        /// <summary>Konec stoupání (s).</summary>
        public const float RiseEnd = 2.4f;

        /// <summary>Odkdy se obraz rozzařuje do bílé (prstenec je do té doby vidět sám).</summary>
        public const float FlashStart = 2.85f;

        /// <summary>Nejsilnější zlatý okraj — město uprostřed musí zůstat vidět.</summary>
        private const float VignetteMax = 0.6f;

        /// <summary>Nejsvětlejší chvíle záblesku — tady proběhne Vzestup (s).</summary>
        public const float FlashPeak = 3.3f;

        /// <summary>Konec animace (s).</summary>
        public const float EndTime = 5.4f;

        private const int SparkCount = 90;
        private const float GlowSize = 900f;

        private static readonly int[] Bells = { 0, 2, 4, 7, 9 };

        private readonly Simulation _simulation;
        private readonly Camera2D? _camera;
        private readonly Func<bool> _performAscend;
        private readonly Action _finished;
        private readonly VisualElement _vignette;
        private readonly VisualElement _glow;
        private readonly VisualElement _ring;
        private readonly VisualElement _flash;
        private readonly VisualElement _titleBox;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly Spark[] _sparks = new Spark[SparkCount];
        private readonly Texture2D _vignetteTexture;
        private readonly Texture2D _glowTexture;
        private readonly Texture2D _ringTexture;
        private readonly System.Numerics.Vector2 _startPosition;
        private readonly float _startZoom;
        private float _time;
        private int _bellsPlayed;
        private bool _ascended;
        private bool _succeeded;
        private bool _done;

        /// <param name="ui">Kontext rozhraní.</param>
        /// <param name="simulation">Simulace (jen čte; mění ji <paramref name="performAscend"/>).</param>
        /// <param name="camera">Kamera hry; <c>null</c> = bez pohybu kamery (testy).</param>
        /// <param name="performAscend">Provede Vzestup; <c>false</c> = nepovedl se, animace skončí.</param>
        /// <param name="finished">Po doznění (bilance běhu, návrat do dialogu).</param>
        public AscensionCinematic(UiContext ui, Simulation simulation, Camera2D? camera, Func<bool> performAscend, Action finished)
            : base(ui, "Blank")
        {
            _simulation = simulation;
            _camera = camera;
            _performAscend = performAscend;
            _finished = finished;
            _startPosition = camera?.Position ?? System.Numerics.Vector2.Zero;
            _startZoom = camera?.Zoom ?? 1f;

            Root.AddToClassList("civ-ascend-cinematic");
            Root.pickingMode = PickingMode.Position;
            Root.RegisterCallback<PointerDownEvent>(_ => Skip());

            _vignetteTexture = Radial(256, inner: new Color(1f, 0.8f, 0.4f, 0f), outer: new Color(1f, 0.74f, 0.3f, 1f), power: 3.2f);
            _glowTexture = Radial(256, inner: new Color(1f, 0.97f, 0.86f, 1f), outer: new Color(1f, 0.85f, 0.5f, 0f), power: 1.6f);
            _ringTexture = Ring(256);

            _vignette = Layer("civ-ascend-fill");
            _vignette.style.backgroundImage = new StyleBackground(_vignetteTexture);

            _glow = Centered(GlowSize);
            _glow.style.backgroundImage = new StyleBackground(_glowTexture);
            _ring = Centered(GlowSize);
            _ring.style.backgroundImage = new StyleBackground(_ringTexture);

            var sparkLayer = Layer(null);
            var random = new System.Random(simulation.Seed.GetHashCode() ^ simulation.AscensionLevel);
            for (int i = 0; i < SparkCount; i++)
            {
                var element = new VisualElement { pickingMode = PickingMode.Ignore };
                element.AddToClassList("civ-ascend-spark");
                float size = 3f + (float)random.NextDouble() * 5f;
                element.style.width = size;
                element.style.height = size;
                element.style.borderTopLeftRadius = size / 2f;
                element.style.borderTopRightRadius = size / 2f;
                element.style.borderBottomLeftRadius = size / 2f;
                element.style.borderBottomRightRadius = size / 2f;
                element.style.backgroundColor = random.NextDouble() < 0.6
                    ? new Color(1f, 0.86f, 0.45f)
                    : new Color(1f, 0.98f, 0.9f);
                sparkLayer.Add(element);
                _sparks[i] = new Spark(
                    element,
                    x: (float)random.NextDouble(),
                    y: 0.35f + (float)random.NextDouble() * 0.65f,
                    delay: (float)random.NextDouble() * (RiseEnd - 0.6f),
                    speed: 0.16f + (float)random.NextDouble() * 0.22f,
                    sway: (float)random.NextDouble() * 6.28f);
            }

            _flash = Layer("civ-ascend-flash");

            _titleBox = Layer("civ-ascend-title-box");
            _title = UiKit.Label(string.Empty, "civ-ascend-title");
            _subtitle = UiKit.Label(string.Empty, "civ-ascend-subtitle");
            _titleBox.Add(_title);
            _titleBox.Add(_subtitle);

            Apply();
        }

        /// <summary>Proběhl už Vzestup (testy)?</summary>
        public bool HasAscended => _succeeded;

        /// <summary>Doběhla animace (testy)?</summary>
        public bool IsDone => _done;

        public override bool HandleEscape()
        {
            Skip();
            return true;
        }

        public override void Update(float deltaTime)
        {
            if (_done)
            {
                return;
            }

            var keys = Ui.Keyboard;
            if (keys.WasPressed(GameKey.Enter) || keys.WasPressed(GameKey.Space))
            {
                Skip();
            }
            else
            {
                // Zásek snímku (načítání, GC) nesmí animaci přeskočit.
                _time += Mathf.Min(deltaTime, 0.1f);
            }

            Advance();
        }

        public override void Dispose()
        {
            base.Dispose();
            Release(_vignetteTexture);
            Release(_glowTexture);
            Release(_ringTexture);
        }

        private static void Release(Texture2D texture)
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(texture);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(texture); // EditMode testy
            }
        }

        /// <summary>Zkrácení: Vzestup hned (pod plným zábleskem), pak jen doznění.</summary>
        public void Skip()
        {
            if (_done)
            {
                return;
            }

            _time = _ascended ? EndTime : Mathf.Max(_time, FlashPeak);
            Advance();
        }

        private void Advance()
        {
            PlayBells();
            if (!_ascended && _time >= FlashPeak)
            {
                Ascend();
                if (_done)
                {
                    return;
                }
            }

            MoveCamera();
            Apply();
            if (_time >= EndTime)
            {
                Finish();
            }
        }

        private void Ascend()
        {
            _ascended = true;
            if (!_performAscend())
            {
                Finish(); // nepovedlo se — žádná bilance, zpátky do dialogu
                return;
            }

            _succeeded = true;

            Ui.Sounds.PlayChime();
            var loc = Ui.Loc;
            _title.text = loc.Format("prestige.cinematic.title", _simulation.AscensionLevel);
            int tier = _simulation.CurrentTierIndex;
            _subtitle.text = tier >= 0
                ? loc.Format("prestige.cinematic.subtitle", loc[_simulation.Content.AscensionTiers[tier].NameKey])
                : string.Empty;

            // Pod bílou se kamera přesune na nový začátek.
            if (_camera != null)
            {
                float tile = BuildingGeometry.TileSize;
                _camera.CenterOn(new System.Numerics.Vector2(_simulation.CityCenterX * tile, _simulation.CityCenterY * tile), 1.6f);
            }
        }

        private void Finish()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            Close();
            if (_succeeded)
            {
                _finished();
            }
        }

        private void PlayBells()
        {
            // Stoupající tóny zvonkohry během stoupání — po jednom, jak čas běží.
            while (_bellsPlayed < Bells.Length && _time >= 0.25f + _bellsPlayed * (RiseEnd - 0.4f) / Bells.Length && !_ascended)
            {
                Ui.Sounds.PlayBell(Bells[_bellsPlayed]);
                _bellsPlayed++;
            }
        }

        private void MoveCamera()
        {
            if (_camera == null || _ascended)
            {
                return;
            }

            // Oddálení nad celé město během stoupání a záblesku; geometricky,
            // ať první polovina „nestojí".
            float t = Mathf.Clamp01(_time / FlashPeak);
            float eased = t * t * (3f - 2f * t);
            float targetZoom = Mathf.Max(0.3f, _startZoom * 0.35f);
            float zoom = _startZoom * Mathf.Pow(targetZoom / _startZoom, eased);
            float tile = BuildingGeometry.TileSize;
            var city = new System.Numerics.Vector2(_simulation.CityCenterX * tile, _simulation.CityCenterY * tile);
            _camera.CenterOn(System.Numerics.Vector2.Lerp(_startPosition, city, eased), zoom);
        }

        private void Apply()
        {
            float width = float.IsNaN(Root.layout.width) || Root.layout.width <= 0f ? Screen.width : Root.layout.width;
            float height = float.IsNaN(Root.layout.height) || Root.layout.height <= 0f ? Screen.height : Root.layout.height;

            // Zlatý okraj: nabíhá během stoupání, po Vzestupu odezní.
            float vignette = _ascended
                ? Mathf.Clamp01(1f - (_time - FlashPeak) / 1.2f) * VignetteMax
                : Mathf.SmoothStep(0f, VignetteMax, Mathf.Clamp01(_time / RiseEnd));
            _vignette.style.opacity = vignette;

            // Záře uprostřed roste, prstenec se rozbíhá a slábne.
            float burst = Mathf.Clamp01((_time - (RiseEnd - 0.6f)) / (FlashPeak - RiseEnd + 0.6f));
            float glowScale = Mathf.Lerp(0.15f, 2.6f, burst * burst);
            _glow.style.scale = new Scale(new Vector3(glowScale, glowScale, 1f));
            _glow.style.opacity = _ascended ? 0f : Mathf.Clamp01(burst * 1.4f);

            float ring = Mathf.Clamp01((_time - RiseEnd) / (FlashPeak - RiseEnd));
            float ringScale = Mathf.Lerp(0.1f, 3.2f, ring);
            _ring.style.scale = new Scale(new Vector3(ringScale, ringScale, 1f));
            _ring.style.opacity = _ascended || ring <= 0f ? 0f : (1f - ring) * 0.9f;

            // Bílý záblesk: nahoru ke Vzestupu, pak pomalu dolů.
            float flash = _time < FlashPeak
                ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_time - FlashStart) / (FlashPeak - FlashStart)))
                : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_time - FlashPeak - 0.35f) / 1.6f));
            _flash.style.opacity = flash;

            // Nápis po Vzestupu: náběh, chvíle klidu, doznění.
            float title = _ascended
                ? Mathf.Clamp01(Mathf.Min((_time - FlashPeak) / 0.5f, (EndTime - _time) / 0.6f))
                : 0f;
            _titleBox.style.opacity = title;

            foreach (var spark in _sparks)
            {
                spark.Apply(_time, _ascended, width, height);
            }
        }

        private VisualElement Layer(string? className)
        {
            var layer = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.AddToClassList("civ-ascend-layer");
            if (className != null)
            {
                layer.AddToClassList(className);
            }

            Root.Add(layer);
            return layer;
        }

        private VisualElement Centered(float size)
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList("civ-ascend-centered");
            element.style.width = size;
            element.style.height = size;
            element.style.marginLeft = -size / 2f;
            element.style.marginTop = -size / 2f;
            Root.Add(element);
            return element;
        }

        /// <summary>Kruhový přechod barev (střed → okraj), mocnina tvaruje náběh.</summary>
        private static Texture2D Radial(int size, Color inner, Color outer, float power)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = Color.Lerp(inner, outer, Mathf.Pow(d, power));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }

        /// <summary>Svítící prstenec s měkkými okraji (rázová vlna).</summary>
        private static Texture2D Ring(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float band = Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.12f);
                    float alpha = band * band;
                    pixels[y * size + x] = new Color(1f, 0.93f, 0.72f, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }

        /// <summary>Jiskra světla: stoupá s jemným kýváním a mihotáním.</summary>
        private sealed class Spark
        {
            private readonly VisualElement _element;
            private readonly float _x;
            private readonly float _y;
            private readonly float _delay;
            private readonly float _speed;
            private readonly float _sway;

            public Spark(VisualElement element, float x, float y, float delay, float speed, float sway)
            {
                _element = element;
                _x = x;
                _y = y;
                _delay = delay;
                _speed = speed;
                _sway = sway;
            }

            public void Apply(float time, bool ascended, float width, float height)
            {
                float age = time - _delay;
                if (age <= 0f)
                {
                    _element.style.opacity = 0f;
                    return;
                }

                float y = _y - age * _speed;
                float x = _x + Mathf.Sin(age * 2.2f + _sway) * 0.012f;
                float twinkle = 0.65f + 0.35f * Mathf.Sin(age * 9f + _sway * 3f);
                float fadeIn = Mathf.Clamp01(age / 0.4f);
                float fadeOut = ascended ? Mathf.Clamp01(1f - (time - FlashPeak) / 0.8f) : 1f;
                _element.style.left = x * width;
                _element.style.top = y * height;
                _element.style.opacity = y < -0.05f ? 0f : fadeIn * fadeOut * twinkle;
            }
        }
    }
}
