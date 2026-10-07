#nullable enable
using UnityEngine;

namespace CivDle.World.Meshes
{
    /// <summary>
    /// Jedna textura na obdélníku s barvou ve vrcholech — upečené čtverce
    /// (pohled z výšky), kde každý kus má vlastní texturu.
    ///
    /// <para>Barva jde do vrcholů, ne do <see cref="SpriteRenderer.color"/>:
    /// vlastní shadery (záře) tak čtou barvu stejně jako výchozí sprite
    /// materiál. Textura jde přes <see cref="MaterialPropertyBlock"/>, takže
    /// všechny kusy sdílí jeden materiál.</para>
    /// </summary>
    internal sealed class TexturedQuad
    {
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        private readonly GameObject _gameObject;
        private readonly MeshRenderer _renderer;
        private readonly Mesh _mesh;
        private readonly Color[] _colors = new Color[4];
        private readonly Vector2[] _uvs = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private Color32 _color = new Color32(0, 0, 0, 0);
        private Texture? _texture;

        public TexturedQuad(Transform parent, string name, Material material, string sortingLayer, int sortingOrder)
        {
            _gameObject = new GameObject(name);
            _gameObject.transform.SetParent(parent, worldPositionStays: false);
            _mesh = new Mesh { name = "CivDle " + name, hideFlags = HideFlags.DontSave };
            _mesh.vertices = new[] { new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 1f, 0f), new Vector3(0f, 1f, 0f) };
            _mesh.uv = _uvs;
            _mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _mesh.colors = _colors;
            _mesh.bounds = new Bounds(new Vector3(0.5f, 0.5f, 0f), new Vector3(1f, 1f, 0.1f));
            _gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.sortingLayerName = sortingLayer;
            _renderer.sortingOrder = sortingOrder;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        /// <summary>Postaví obdélník (jednotky Unity, levý dolní roh) vůči rodiči.</summary>
        public void Place(Vector2 bottomLeft, Vector2 size)
        {
            _gameObject.transform.localPosition = new Vector3(bottomLeft.x, bottomLeft.y, 0f);
            _gameObject.transform.localScale = new Vector3(size.x, size.y, 1f);
        }

        /// <summary>
        /// Výřez textury (souřadnice Unity, V nahoru): levý dolní a pravý horní
        /// roh. Přes 1 se textura s <c>Repeat</c> opakuje — mraky tak plují
        /// po jedné opakující se textuře.
        /// </summary>
        public void SetUvs(Vector2 bottomLeft, Vector2 topRight)
        {
            _uvs[0] = bottomLeft;
            _uvs[1] = new Vector2(topRight.x, bottomLeft.y);
            _uvs[2] = topRight;
            _uvs[3] = new Vector2(bottomLeft.x, topRight.y);
            _mesh.uv = _uvs;
        }

        public void SetTexture(Texture texture)
        {
            if (_texture == texture)
            {
                return;
            }

            _texture = texture;
            _block.SetTexture(MainTex, texture);
            _renderer.SetPropertyBlock(_block);
        }

        /// <summary>Barva vrcholů; přepisuje se jen při změně.</summary>
        public void SetColor(Color32 color)
        {
            if (color.r == _color.r && color.g == _color.g && color.b == _color.b && color.a == _color.a)
            {
                return;
            }

            _color = color;
            var linear = WorldDraw.Linear(color);
            for (int i = 0; i < 4; i++)
            {
                _colors[i] = linear;
            }

            _mesh.colors = _colors;
        }

        public void SetVisible(bool visible)
        {
            if (_gameObject.activeSelf != visible)
            {
                _gameObject.SetActive(visible);
            }
        }

        public void Destroy()
        {
            UnityObjects.Release(_mesh);
            UnityObjects.Release(_gameObject);
        }
    }
}
