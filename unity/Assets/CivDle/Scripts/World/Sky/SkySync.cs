#nullable enable
using System;
using CivDle.Art.Scene;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Sky
{
    /// <summary>
    /// Nebe a vzduch (docs/unity/04-roadmapa.md, F4 bod 2) — všechno, co
    /// v MonoGame leželo mezi kamerou a zemí, nebo jako povrch přes mapu:
    ///
    /// <list type="bullet">
    /// <item><description><b>Stíny mraků</b> plující po zemi i po střechách
    /// (vrstva <see cref="SortingLayers.Air"/> nahoře) a <b>mraky nad městem</b>
    /// s paralaxou (<see cref="SortingLayers.Weather"/>). Obojí je jeden
    /// obdélník přes výřez s opakující se texturou šumu, posun dělají UV —
    /// žádné částice, žádný stav na mrak.</description></item>
    /// <item><description><b>Mlha v údolích</b> pod budovami (<see cref="ValleyMistPainter"/>).</description></item>
    /// <item><description><b>Poletující drobnosti</b> období a <b>částice
    /// světa</b> (<see cref="AmbientMotes"/>).</description></item>
    /// <item><description><b>Polární záře</b> a <b>sluneční paprsky</b> —
    /// aditivně, světlo se přičítá (<see cref="AuroraPainter"/>,
    /// <see cref="GodRayPainter"/>).</description></item>
    /// <item><description><b>Papír z výšky</b> násobením přes terén (<see cref="Parchment"/>).</description></item>
    /// <item><description><b>Počasí</b> — závoj a srážky (déšť, sníh, písek)
    /// nad vším ve vzduchu (<see cref="WeatherParticles"/>). Oproti plánu
    /// (Unity <c>ParticleSystem</c>) je to pevný bazén v Art: stejný pohyb
    /// jako MonoGame, opakovatelný test a žádná alokace.</description></item>
    /// </list>
    ///
    /// <para>Mraky, mlha a drobnosti kreslí výchozí lit materiál, takže je
    /// Global Light 2D ztmaví jako MonoGame (stíny ležely pod světlem, mraky
    /// dostávaly jeho barvu ručně). Záře a paprsky jsou zdroje světla —
    /// neosvětlené. Čas běží herní rychlostí: při pauze stojí i mraky.</para>
    ///
    /// <para>Simulaci jen čte. Textury se vyrobí jednou; za snímek se mění
    /// jen UV, barvy a pár set obdélníků okamžitých vrstev.</para>
    /// </summary>
    public sealed class SkySync : IDisposable
    {
        /// <summary>Řazení stínů mraků — nahoře ve vrstvě vzduchu, nad vším, co stojí na zemi.</summary>
        public const int CloudShadowOrder = 1000;

        /// <summary>Řazení drobností ve vrstvě počasí (pod mraky).</summary>
        public const int MotesOrder = 0;

        /// <summary>Řazení mraků nad městem.</summary>
        public const int CloudOrder = 100;

        /// <summary>Řazení záře a paprsků (nad mraky — záře je vysoko, paprsky letí vzduchem).</summary>
        public const int GlowOrder = 200;

        /// <summary>Řazení počasí — závoj a srážky nad mraky, září i paprsky.</summary>
        public const int WeatherOrder = 300;

        /// <summary>Řazení papíru ve vrstvě země — hned nad terénem, pod porostem.</summary>
        public const int ParchmentOrder = 5;

        /// <summary>Řazení mlhy ve vrstvě země — nad porostem, pod zpevněnou zemí a vším, co stojí.</summary>
        public const int MistOrder = 15;

        private const float PixelsPerUnit = TileSpace.PixelsPerTile;

        private readonly Transform _root;
        private readonly Texture2D _shadowTexture;
        private readonly Texture2D _cloudTexture;
        private readonly Texture2D _grainTexture;
        private readonly TexturedQuad _shadows;
        private readonly TexturedQuad _clouds;
        private readonly TexturedQuad _parchment;
        private readonly ImmediateLayer _mist;
        private readonly ImmediateLayer _motes;
        private readonly ImmediateLayer _glow;
        private readonly ImmediateLayer _weatherLayer;
        private readonly WeatherParticles _weather;
        private readonly ValleyMistPainter _mistPainter = new ValleyMistPainter();
        private readonly AmbientMotes _seasonMotes;
        private readonly AmbientMotes _worldMotes;
        private float _time;

        /// <param name="content">Obsah světa (druhy počasí).</param>
        /// <param name="seed">Seed světa (rozsypání drobností a srážek).</param>
        public SkySync(Core.Content.GameContent content, long seed, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _root = new GameObject("Sky").transform;
            _root.SetParent(parent, worldPositionStays: false);

            _shadowTexture = CloudTexture(CloudLayers.Shadows, "CivDle cloud shadows");
            _cloudTexture = CloudTexture(CloudLayers.OverCity, "CivDle clouds");
            _grainTexture = GrainTexture();

            _shadows = new TexturedQuad(_root, "Cloud shadows", materials.Sprite, SortingLayers.Air, CloudShadowOrder);
            _shadows.SetTexture(_shadowTexture);
            _clouds = new TexturedQuad(_root, "Clouds", materials.Sprite, SortingLayers.Weather, CloudOrder);
            _clouds.SetTexture(_cloudTexture);
            _parchment = new TexturedQuad(_root, "Parchment", materials.Multiply, SortingLayers.Ground, ParchmentOrder);
            _parchment.SetTexture(_grainTexture);

            _mist = new ImmediateLayer("Valley mist", _root, SortingLayers.Ground, MistOrder, batch, materials);
            _motes = new ImmediateLayer("Motes", _root, SortingLayers.Weather, MotesOrder, batch, materials);
            _glow = new ImmediateLayer("Aurora and rays", _root, SortingLayers.Weather, GlowOrder, batch, materials, additive: true);
            _weatherLayer = new ImmediateLayer("Weather", _root, SortingLayers.Weather, WeatherOrder, batch, materials);
            _weather = new WeatherParticles(content, seed);

            _seasonMotes = new AmbientMotes(seed);
            _worldMotes = new AmbientMotes(seed ^ 0x5A17);
        }

        /// <summary>Krytí stínů mraků v posledním snímku (testy).</summary>
        public float ShadowOpacity { get; private set; }

        /// <summary>Krytí mraků nad městem v posledním snímku (testy).</summary>
        public float CloudOpacity { get; private set; }

        /// <summary>Síla papíru v posledním snímku (testy).</summary>
        public float ParchmentStrength { get; private set; }

        /// <summary>Skvrn mlhy v posledním snímku (testy).</summary>
        public int MistBlobs => _mistPainter.LastBlobs;

        /// <summary>Drobností v posledním snímku (testy).</summary>
        public int MoteQuads => _motes.QuadCount;

        /// <summary>Obdélníků záře a paprsků v posledním snímku (testy).</summary>
        public int GlowQuads => _glow.QuadCount;

        /// <summary>Obdélníků počasí (závoj + srážky) v posledním snímku (testy).</summary>
        public int WeatherQuads => _weatherLayer.QuadCount;

        /// <param name="worldDeltaTime">Herní čas od minula (0 při pauze) — vzduch stojí s hrou.</param>
        public void Present(Simulation simulation, Camera2D camera, float worldDeltaTime)
        {
            _time += worldDeltaTime;
            var content = simulation.Content;
            double timeOfDay = simulation.TimeOfDay01;
            var (min, max) = camera.VisibleWorldBounds();
            float width = max.X - min.X;
            float height = max.Y - min.Y;
            var view = new RectI((int)Math.Floor(min.X), (int)Math.Floor(min.Y), (int)Math.Ceiling(width), (int)Math.Ceiling(height));
            var tiles = CameraRig.VisibleTiles(camera);
            var center = new Vector2Int(tiles.xMin + tiles.width / 2, tiles.yMin + tiles.height / 2);

            float coverage = CloudLayers.Coverage(content, simulation.CurrentWeatherIndex);
            float night = DayNightCycle.NightFactor(timeOfDay);
            ShadowOpacity = PresentClouds(_shadows, CloudLayers.Shadows, coverage, night, min.X, min.Y, width, height);
            CloudOpacity = PresentClouds(_clouds, CloudLayers.OverCity, coverage, night, min.X, min.Y, width, height);
            PresentParchment(camera.Zoom, min.X, min.Y, width, height);

            var mist = _mist.Begin(center);
            _mistPainter.Paint(simulation.Terrain, view, camera.Zoom, timeOfDay, _time, mist);
            _mist.End();
            if (_mistPainter.LastBlobs == 0)
            {
                _mist.Hide();
            }

            PresentMotes(simulation, camera.Zoom, min.X, min.Y, max.X, max.Y, worldDeltaTime, center);

            float dusk = DayNightCycle.DuskFactor(timeOfDay);
            bool aurora = content.Atmosphere.Aurora && night >= 0.05f;
            if (aurora || dusk > 0.02f)
            {
                var glow = _glow.Begin(center);
                if (aurora)
                {
                    AuroraPainter.Paint(view, camera.Zoom, night, _time, glow);
                }

                var light = SeasonBlend.Of(simulation).LightColor(timeOfDay, content.Gameplay.DayNight, content.Atmosphere);
                GodRayPainter.Paint(view, camera.Zoom, dusk, light, _time, glow);
                _glow.End();
            }
            else
            {
                _glow.Hide();
            }

            _weather.Update(worldDeltaTime, simulation.CurrentWeatherIndex, width * camera.Zoom, height * camera.Zoom);
            if (_weather.Shown >= 0 && _weather.Strength > 0f)
            {
                var sink = _weatherLayer.Begin(center);
                _weather.Paint(view, camera.Zoom, sink);
                _weatherLayer.End();
            }
            else
            {
                _weatherLayer.Hide();
            }
        }

        public void Dispose()
        {
            _shadows.Destroy();
            _clouds.Destroy();
            _parchment.Destroy();
            _mist.Dispose();
            _motes.Dispose();
            _glow.Dispose();
            _weatherLayer.Dispose();
            UnityObjects.Release(_shadowTexture);
            UnityObjects.Release(_cloudTexture);
            UnityObjects.Release(_grainTexture);
            UnityObjects.Release(_root.gameObject);
        }

        private float PresentClouds(
            TexturedQuad quad, CloudLayerSpec layer, float coverage, float night, float minX, float minY, float width, float height)
        {
            float opacity = CloudLayers.Opacity(layer, coverage, night);
            if (opacity <= 0f)
            {
                quad.SetVisible(false);
                return 0f;
            }

            var window = CloudLayers.Window(layer, minX, minY, width, height, _time);
            Cover(quad, minX, minY, width, height);
            quad.SetUvs(new Vector2(window.U0, -window.V1), new Vector2(window.U1, -window.V0));
            var color = CloudLayers.ColorAt(layer, coverage);
            quad.SetColor(new Color32(color.R, color.G, color.B, (byte)Mathf.RoundToInt(opacity * 255f)));
            quad.SetVisible(true);
            return opacity;
        }

        /// <summary>Papír sedí na obrazovce: UV podle velikosti výřezu v pixelech obrazovky, ne podle polohy.</summary>
        private void PresentParchment(float zoom, float minX, float minY, float width, float height)
        {
            ParchmentStrength = Parchment.StrengthAt(zoom);
            if (ParchmentStrength <= 0.01f)
            {
                _parchment.SetVisible(false);
                return;
            }

            float texels = Parchment.TextureSize * Parchment.ScreenPixelsPerTexel;
            Cover(_parchment, minX, minY, width, height);
            _parchment.SetUvs(Vector2.zero, new Vector2(width * zoom / texels, height * zoom / texels));
            var tint = Parchment.Tint(ParchmentStrength);
            _parchment.SetColor(new Color32(tint.R, tint.G, tint.B, 255));
            _parchment.SetVisible(true);
        }

        private void PresentMotes(
            Simulation simulation, float zoom, float minX, float minY, float maxX, float maxY, float worldDeltaTime, Vector2Int center)
        {
            // Co poletuje vzduchem, říká období (na jaře plátky, v zimě sníh)…
            // a na začátku období se jedno do druhého přelévá (listí zbělá ve vločky).
            var season = SeasonBlend.Of(simulation);
            _seasonMotes.Update(
                worldDeltaTime, minX, minY, maxX, maxY,
                season.MoteDensity, season.MoteFall,
                AmbientWind.DirectionX, AmbientWind.DirectionY);

            // …a vzduch světa (písek na Duně, popel ve Výhni) — nezávisle na období.
            var atmosphere = simulation.Content.Atmosphere;
            var style = AmbientMotes.AtmosphereStyle(atmosphere.HasParticles ? atmosphere.Particles : "none");
            _worldMotes.Update(
                worldDeltaTime, minX, minY, maxX, maxY,
                atmosphere.HasParticles ? (float)atmosphere.ParticleDensity : 0f, style.Fall,
                AmbientWind.DirectionX * style.Wind, AmbientWind.DirectionY * style.Wind);

            bool seasonal = season.HasMotes && _seasonMotes.ActiveCount > 0;
            bool worldly = atmosphere.HasParticles && _worldMotes.ActiveCount > 0;
            if (!seasonal && !worldly)
            {
                _motes.Hide();
                return;
            }

            var sink = _motes.Begin(center);
            if (seasonal)
            {
                _seasonMotes.Paint(zoom, season.MoteColor!.Value, sink);
            }

            if (worldly)
            {
                _worldMotes.Paint(zoom, style.Color, sink);
            }

            _motes.End();
        }

        private static void Cover(TexturedQuad quad, float minX, float minY, float width, float height) =>
            quad.Place(new Vector2(minX / PixelsPerUnit, -(minY + height) / PixelsPerUnit), new Vector2(width / PixelsPerUnit, height / PixelsPerUnit));

        /// <summary>Textura mraků: bílá s hustotou v alfě, opakující se, bilineární.</summary>
        private static Texture2D CloudTexture(CloudLayerSpec layer, string name)
        {
            int size = layer.TextureSize;
            var densities = CloudNoise.Densities(size, layer.Threshold, layer.Softness, layer.Seed);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Řádky Unity jdou zdola; textura se opakuje, takže na tom nezáleží, ale ať je konzistentní.
                    byte alpha = (byte)Mathf.RoundToInt(densities[y * size + x] * 255f);
                    pixels[(size - 1 - y) * size + x] = new Color32(255, 255, 255, alpha);
                }
            }

            return Repeating(size, size, pixels, name);
        }

        private static Texture2D GrainTexture()
        {
            var grain = Parchment.Grain();
            int size = Parchment.TextureSize;
            var pixels = new Color32[grain.Length];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var pixel = grain[y * size + x];
                    pixels[(size - 1 - y) * size + x] = new Color32(pixel.R, pixel.G, pixel.B, 255);
                }
            }

            return Repeating(size, size, pixels, "CivDle parchment");
        }

        private static Texture2D Repeating(int width, int height, Color32[] pixels, string name)
        {
            var texture = RuntimeTextures.Create(width, height, name);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }
    }
}
