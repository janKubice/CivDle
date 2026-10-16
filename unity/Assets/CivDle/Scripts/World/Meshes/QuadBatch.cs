#nullable enable
using System.Collections.Generic;
using CivDle.Art.Scene;
using CivDle.Logic.Primitives;
using UnityEngine;
using UnityEngine.Rendering;

namespace CivDle.World.Meshes
{
    /// <summary>
    /// Obdoba MonoGame <c>SpriteBatch</c> pro Unity: sbírá obdélníky a sprity
    /// od malířů scény (<see cref="IQuadSink"/>) a zapíše je do jedné
    /// <see cref="Mesh"/> — co MonoGame kreslil stovkami volání za snímek, je
    /// tady jedna síť a jedno vykreslení.
    ///
    /// <para><b>Souřadnice:</b> malíř kreslí ve world pixelech (Y dolů), síť je
    /// v jednotkách Unity (dlaždice, Y nahoru) relativně k
    /// <see cref="Begin(Vector2, bool)"/> — tak zůstanou čísla ve vrcholech malá
    /// i daleko od počátku nekonečné mapy.</para>
    ///
    /// <para><b>Barvy:</b> malíři píšou barvy jako MonoGame (předvynásobené
    /// krytím); do vrcholů jdou s přímou alfou (<see cref="RuntimeTextures.ToStraight"/>)
    /// a v lineárním prostoru (<see cref="WorldDraw.Linear"/>) — Unity barvy
    /// vrcholů nepřevádí, takže by jinak vyšly přesvětlené.</para>
    ///
    /// <para><b>Aditivní síť</b> (<see cref="Begin(Vector2, bool)"/> s <c>additive</c>):
    /// MonoGame <c>BlendState.Additive</c> přičítá k obrazu <c>rgb × a</c>
    /// předvynásobené barvy v gamma prostoru. Do vrcholu proto jde rovnou
    /// lineární hodnota toho, co se má přičíst (alfa 1), a shader
    /// <c>CivDle/SpriteAdditive</c> ji přičte. Nad tmavým podkladem (noc) to
    /// sedí přesně; nad světlým je přírůstek v lineárním prostoru o něco
    /// jemnější — sčítání ve dvou různých prostorech se shodovat nedá.</para>
    ///
    /// <para><b>Stránky atlasu:</b> každá stránka je vlastní podsíť s vlastním
    /// materiálem. Pořadí mezi stránkami se tím neudrží (Unity kreslí podsítě
    /// po sobě) — v praxi se všechny sprity vejdou do jedné stránky.</para>
    ///
    /// <para><b>Mihotání</b> (<see cref="IFlickerSink"/>): fáze přibalená
    /// k obdélníku jde do druhé sady UV (<c>x</c> = fáze, <c>y</c> = 1) a jas
    /// spočítá aditivní shader podle herního času. Síť bez mihotání druhou sadu
    /// nemá.</para>
    ///
    /// <para>Seznamy se drží mezi použitími, takže opakované plnění nealokuje.</para>
    /// </summary>
    public sealed class QuadBatch : IQuadSink, IFlickerSink
    {
        private readonly RuntimeSpriteAtlas _atlas;
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<Vector2> _flickerUvs = new List<Vector2>();
        private readonly List<Texture2D> _pages = new List<Texture2D>();
        private readonly List<List<int>> _indices = new List<List<int>>();
        private readonly Dictionary<string, Sprite?> _lookup = new Dictionary<string, Sprite?>(System.StringComparer.Ordinal);
        private int _atlasRevision = -1;
        private Vector2 _origin;
        private bool _additive;
        private Vector2 _min;
        private Vector2 _max;
        private Vector2 _flicker;
        private bool _anyFlicker;
        private bool _clip;
        private float _clipMin;
        private float _clipMax;

        public QuadBatch(RuntimeSpriteAtlas atlas) => _atlas = atlas;

        /// <summary>Kolik obdélníků se od <see cref="Begin(Vector2, bool)"/> nasbíralo.</summary>
        public int QuadCount => _vertices.Count / 4;

        /// <summary>Začne novou síť; <paramref name="originUnits"/> je její počátek v jednotkách Unity.</summary>
        /// <param name="additive">Síť se bude sčítat (světla, záře) — jiný převod barev, viz popis třídy.</param>
        public void Begin(Vector2 originUnits, bool additive = false)
        {
            _origin = originUnits;
            _additive = additive;
            _vertices.Clear();
            _colors.Clear();
            _uvs.Clear();
            _flickerUvs.Clear();
            _flicker = Vector2.zero;
            _anyFlicker = false;
            _clip = false;
            _pages.Clear();
            for (int i = 0; i < _indices.Count; i++)
            {
                _indices[i].Clear();
            }

            _min = new Vector2(float.MaxValue, float.MaxValue);
            _max = new Vector2(float.MinValue, float.MinValue);

            if (_atlasRevision != _atlas.Revision)
            {
                _lookup.Clear();
                _atlasRevision = _atlas.Revision;
            }
        }

        /// <summary>
        /// Další obdélníky se oříznou na svislý pás [<paramref name="minPixels"/>,
        /// <paramref name="maxPixels"/>) ve world pixelech (UV se zkrátí s nimi).
        /// Řádky budov tak kreslí každý sloupec jen svou část budovy, která
        /// přesahuje do sousedního — dva sloupce se nikdy nepřekryjí. Otočené
        /// sprity se neořezávají.
        /// </summary>
        public void ClipX(float minPixels, float maxPixels)
        {
            _clip = true;
            _clipMin = minPixels;
            _clipMax = maxPixels;
        }

        /// <summary>Zruší ořez z <see cref="ClipX"/>.</summary>
        public void ClearClip() => _clip = false;

        /// <summary>
        /// Sprite s barvou s <b>přímou</b> alfou (jako <see cref="SpriteRenderer.color"/>)
        /// a volitelným převrácením — pro kresbu budov, která jde stejně do
        /// pohledů ve scéně i do upečených řádků (bajt po bajtu stejné barvy).
        /// </summary>
        public void SpriteStraight(Sprite sprite, RectI rect, Color32 color, bool flipX = false, bool flipY = false)
        {
            if (rect.Width <= 0 || rect.Height <= 0 || color.a == 0)
            {
                return;
            }

            GetUvs(sprite, flipX, out var bottomLeft, out var bottomRight, out var topRight, out var topLeft);
            if (flipY)
            {
                (bottomLeft, topLeft) = (topLeft, bottomLeft);
                (bottomRight, topRight) = (topRight, bottomRight);
            }

            var vertexColor = _additive
                ? AdditiveColor(new Rgba((byte)(color.r * color.a / 255), (byte)(color.g * color.a / 255), (byte)(color.b * color.a / 255), color.a))
                : WorldDraw.Linear(color);
            AddRect(sprite.texture, rect.X, rect.Y, rect.Width, rect.Height, vertexColor, bottomLeft, bottomRight, topRight, topLeft);
        }

        /// <inheritdoc />
        public void SetFlicker(float? phase)
        {
            _flicker = phase is { } value ? new Vector2(value, 1f) : Vector2.zero;
            _anyFlicker |= phase.HasValue;
        }

        /// <inheritdoc />
        public void Fill(RectI rect, Rgba color)
        {
            if (rect.Width <= 0 || rect.Height <= 0 || color.A == 0)
            {
                return;
            }

            // Střed bílého pixelu — bodové vzorkování dá pokaždé bílou.
            var pixel = _atlas.Pixel;
            var center = pixel.rect.center / new Vector2(pixel.texture.width, pixel.texture.height);
            Add(pixel.texture, rect.X, rect.Y, rect.Width, rect.Height, color, center, center, center, center);
        }

        /// <inheritdoc />
        public void Sprite(string id, float x, float y, float width, float height, Rgba tint, bool flipX = false)
        {
            if (width <= 0f || height <= 0f || tint.A == 0)
            {
                return;
            }

            if (!_lookup.TryGetValue(id, out var sprite))
            {
                sprite = _atlas.Get(id);
                _lookup[id] = sprite;
            }

            if (sprite == null)
            {
                return;
            }

            Add(sprite, x, y, width, height, tint, flipX);
        }

        /// <summary>Sprite už vyhledaný v atlasu (bez hledání podle jména).</summary>
        public void Sprite(Sprite sprite, float x, float y, float width, float height, Rgba tint, bool flipX = false)
        {
            if (width > 0f && height > 0f && tint.A != 0)
            {
                Add(sprite, x, y, width, height, tint, flipX);
            }
        }

        /// <summary>
        /// Zapíše nasbírané do sítě a vrátí materiály podsítí (jeden na stránku
        /// atlasu); <paramref name="materials"/> se jen přepíše, nealokuje se.
        /// </summary>
        /// <returns>Počet podsítí (0 = nic se nekreslí).</returns>
        public int WriteTo(Mesh mesh, WorldMaterials worldMaterials, List<Material> materials)
        {
            mesh.Clear();
            materials.Clear();
            if (_vertices.Count == 0)
            {
                return 0;
            }

            mesh.indexFormat = _vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colors);
            mesh.SetUVs(0, _uvs);

            // Mesh.Clear() rozložení vrcholů drží: síť, která kdy mihotala, má
            // druhou sadu UV dál — tu je pak nutné přepsat (nulami), jinak by
            // v ní zůstalo cokoli.
            if (_anyFlicker || mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
            {
                mesh.SetUVs(1, _flickerUvs);
            }
            mesh.subMeshCount = _pages.Count;
            for (int page = 0; page < _pages.Count; page++)
            {
                mesh.SetIndices(_indices[page], MeshTopology.Triangles, page, calculateBounds: false);
                materials.Add(_additive ? worldMaterials.AdditiveFor(_pages[page]) : worldMaterials.For(_pages[page]));
            }

            var size = _max - _min;
            mesh.bounds = new Bounds(new Vector3(_min.x + size.x * 0.5f, _min.y + size.y * 0.5f, 0f), new Vector3(size.x, size.y, 0.1f));
            return _pages.Count;
        }

        /// <inheritdoc />
        public void SpriteRotated(
            string id, float positionX, float positionY, float width, float height,
            float originX, float originY, float rotation, Rgba tint, bool flipX = false)
        {
            if (width <= 0f || height <= 0f || tint.A == 0)
            {
                return;
            }

            if (!_lookup.TryGetValue(id, out var sprite))
            {
                sprite = _atlas.Get(id);
                _lookup[id] = sprite;
            }

            if (sprite == null)
            {
                return;
            }

            // Rohy vůči počátku, otočené jako v XNA SpriteBatch (Y dolů, kladný úhel po směru hodin).
            float cos = Mathf.Cos(rotation);
            float sin = Mathf.Sin(rotation);
            Vector2 Corner(float cornerX, float cornerY)
            {
                float dx = cornerX - originX;
                float dy = cornerY - originY;
                return new Vector2(positionX + dx * cos - dy * sin, positionY + dx * sin + dy * cos);
            }

            GetUvs(sprite, flipX, out var uvBottomLeft, out var uvBottomRight, out var uvTopRight, out var uvTopLeft);
            AddCorners(sprite.texture, Corner(0f, height), Corner(width, height), Corner(width, 0f), Corner(0f, 0f), VertexColor(tint),
                uvBottomLeft, uvBottomRight, uvTopRight, uvTopLeft);
        }

        private void Add(Sprite sprite, float x, float y, float width, float height, Rgba tint, bool flipX)
        {
            GetUvs(sprite, flipX, out var bottomLeft, out var bottomRight, out var topRight, out var topLeft);
            Add(sprite.texture, x, y, width, height, tint, bottomLeft, bottomRight, topRight, topLeft);
        }

        private static void GetUvs(Sprite sprite, bool flipX, out Vector2 bottomLeft, out Vector2 bottomRight, out Vector2 topRight, out Vector2 topLeft)
        {
            var texture = sprite.texture;
            var rect = sprite.rect;
            float u0 = rect.xMin / texture.width;
            float u1 = rect.xMax / texture.width;
            float v0 = rect.yMin / texture.height;
            float v1 = rect.yMax / texture.height;
            if (flipX)
            {
                (u0, u1) = (u1, u0);
            }

            bottomLeft = new Vector2(u0, v0);
            bottomRight = new Vector2(u1, v0);
            topRight = new Vector2(u1, v1);
            topLeft = new Vector2(u0, v1);
        }

        /// <summary>Obdélník ve world pixelech; UV v pořadí levý dolní, pravý dolní, pravý horní, levý horní.</summary>
        private void Add(
            Texture2D texture, float x, float y, float width, float height, Rgba color,
            Vector2 bottomLeft, Vector2 bottomRight, Vector2 topRight, Vector2 topLeft) =>
            AddRect(texture, x, y, width, height, VertexColor(color), bottomLeft, bottomRight, topRight, topLeft);

        /// <summary>Barva vrcholu z barvy kresby (předvynásobené jako v MonoGame).</summary>
        private Color VertexColor(Rgba color) =>
            _additive ? AdditiveColor(color) : WorldDraw.Linear(RuntimeTextures.ToStraight(color));

        /// <summary>Obdélník s hotovou barvou vrcholu; tady se uplatní ořez z <see cref="ClipX"/>.</summary>
        private void AddRect(
            Texture2D texture, float x, float y, float width, float height, Color vertexColor,
            Vector2 bottomLeft, Vector2 bottomRight, Vector2 topRight, Vector2 topLeft)
        {
            if (_clip)
            {
                float left = Mathf.Max(x, _clipMin);
                float right = Mathf.Min(x + width, _clipMax);
                if (right <= left)
                {
                    return;
                }

                if (left > x || right < x + width)
                {
                    // UV jsou v ose x lineární (sprite je obdélník atlasu, případně
                    // převrácený) — zkrátí se ve stejném poměru jako obdélník.
                    float from = (left - x) / width;
                    float to = (right - x) / width;
                    float u0 = bottomLeft.x;
                    float u1 = bottomRight.x;
                    float clippedU0 = u0 + (u1 - u0) * from;
                    float clippedU1 = u0 + (u1 - u0) * to;
                    bottomLeft.x = clippedU0;
                    topLeft.x = clippedU0;
                    bottomRight.x = clippedU1;
                    topRight.x = clippedU1;
                    x = left;
                    width = right - left;
                }
            }

            AddCorners(texture,
                new Vector2(x, y + height), new Vector2(x + width, y + height), new Vector2(x + width, y), new Vector2(x, y),
                vertexColor, bottomLeft, bottomRight, topRight, topLeft);
        }

        /// <summary>Čtyřúhelník z rohů ve world pixelech (Y dolů): levý dolní, pravý dolní, pravý horní, levý horní.</summary>
        private void AddCorners(
            Texture2D texture, Vector2 cornerBottomLeft, Vector2 cornerBottomRight, Vector2 cornerTopRight, Vector2 cornerTopLeft,
            Color vertexColor, Vector2 bottomLeft, Vector2 bottomRight, Vector2 topRight, Vector2 topLeft)
        {
            int page = PageOf(texture);
            int first = _vertices.Count;
            AddVertex(cornerBottomLeft);
            AddVertex(cornerBottomRight);
            AddVertex(cornerTopRight);
            AddVertex(cornerTopLeft);

            _colors.Add(vertexColor);
            _colors.Add(vertexColor);
            _colors.Add(vertexColor);
            _colors.Add(vertexColor);

            _uvs.Add(bottomLeft);
            _uvs.Add(bottomRight);
            _uvs.Add(topRight);
            _uvs.Add(topLeft);

            _flickerUvs.Add(_flicker);
            _flickerUvs.Add(_flicker);
            _flickerUvs.Add(_flicker);
            _flickerUvs.Add(_flicker);

            var indices = _indices[page];
            indices.Add(first);
            indices.Add(first + 2);
            indices.Add(first + 1);
            indices.Add(first);
            indices.Add(first + 3);
            indices.Add(first + 2);
        }

        /// <summary>
        /// Co MonoGame <c>BlendState.Additive</c> přičte (<c>rgb × a</c> předvynásobené
        /// barvy), v lineárním prostoru a s alfou 1.
        /// </summary>
        internal static Color AdditiveColor(Rgba premultiplied)
        {
            // V plovoucí čárce, ne po bajtech: slabá zář (0,07²) by se zaokrouhlila na nulu.
            float alpha = premultiplied.A / (255f * 255f);
            var added = new Color(premultiplied.R * alpha, premultiplied.G * alpha, premultiplied.B * alpha, 1f);
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? added.linear : added;
        }

        private void AddVertex(Vector2 worldPixels)
        {
            var point = new Vector3(worldPixels.x / TileSpace.PixelsPerTile - _origin.x, -worldPixels.y / TileSpace.PixelsPerTile - _origin.y, 0f);
            _vertices.Add(point);
            _min = Vector2.Min(_min, point);
            _max = Vector2.Max(_max, point);
        }

        private int PageOf(Texture2D texture)
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                if (_pages[i] == texture)
                {
                    return i;
                }
            }

            _pages.Add(texture);
            if (_indices.Count < _pages.Count)
            {
                _indices.Add(new List<int>());
            }

            return _pages.Count - 1;
        }
    }
}
