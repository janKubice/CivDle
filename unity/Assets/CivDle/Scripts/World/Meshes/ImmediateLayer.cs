#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using UnityEngine;

namespace CivDle.World.Meshes
{
    /// <summary>
    /// Vrstva, která se kreslí znovu každý snímek — překryvy (zóny, sítě,
    /// znečištění, mlha), pulzující značky a všechno, co se hýbe. Nejbližší
    /// obdoba jednoho <c>SpriteBatch.Begin…End</c> z MonoGame: malíř zavolá
    /// <see cref="Begin"/>, kreslí do vráceného příjemce a <see cref="End"/>
    /// zapíše síť.
    ///
    /// <para>Na vrstvy s tisíci dlaždic, které se nemění, patří
    /// <see cref="ChunkMeshLayer"/>; tahle je na desítky až stovky obdélníků.</para>
    /// </summary>
    public sealed class ImmediateLayer : IDisposable
    {
        private readonly GameObject _gameObject;
        private readonly MeshRenderer _renderer;
        private readonly Mesh _mesh;
        private readonly QuadBatch _batch;
        private readonly WorldMaterials _materials;
        private readonly List<Material> _scratch = new List<Material>();
        private readonly List<Material> _current = new List<Material>();
        private readonly bool _additive;
        private bool _open;

        /// <param name="additive">
        /// Sčítat barvy (světla, záře — MonoGame <c>BlendState.Additive</c>); jinak
        /// obyčejné míchání výchozím sprite materiálem.
        /// </param>
        public ImmediateLayer(string name, Transform parent, string sortingLayer, int sortingOrder, QuadBatch batch, WorldMaterials materials, bool additive = false)
        {
            _additive = additive;
            _gameObject = new GameObject(name);
            _gameObject.transform.SetParent(parent, worldPositionStays: false);
            _mesh = new Mesh { name = "CivDle " + name, hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            _gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _gameObject.AddComponent<MeshRenderer>();
            _renderer.sortingLayerName = sortingLayer;
            _renderer.sortingOrder = sortingOrder;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _batch = batch;
            _materials = materials;
        }

        /// <summary>Obdélníků v posledním snímku (diagnostika, testy).</summary>
        public int QuadCount { get; private set; }

        /// <summary>
        /// Začne snímek vrstvy. <paramref name="originTile"/> je dlaždice, ke
        /// které se síť vztahuje (obvykle střed pohledu) — čísla ve vrcholech
        /// zůstanou malá.
        /// </summary>
        public IQuadSink Begin(Vector2Int originTile)
        {
            _open = true;
            _gameObject.transform.localPosition = new Vector3(originTile.x, -originTile.y, 0f);
            _batch.Begin(new Vector2(originTile.x, -originTile.y), _additive);
            return _batch;
        }

        /// <summary>Zapíše nakreslené do sítě.</summary>
        public void End()
        {
            if (!_open)
            {
                return;
            }

            _open = false;
            QuadCount = _batch.QuadCount;
            _batch.WriteTo(_mesh, _materials, _scratch);
            bool same = _scratch.Count == _current.Count;
            for (int i = 0; same && i < _scratch.Count; i++)
            {
                same = _scratch[i] == _current[i];
            }

            if (!same)
            {
                _current.Clear();
                _current.AddRange(_scratch);
                _renderer.sharedMaterials = _scratch.ToArray();
            }

            if (!_gameObject.activeSelf)
            {
                _gameObject.SetActive(true);
            }
        }

        /// <summary>Tenhle snímek se vrstva nekreslí.</summary>
        public void Hide()
        {
            QuadCount = 0;
            if (_gameObject.activeSelf)
            {
                _gameObject.SetActive(false);
            }
        }

        public void Dispose()
        {
            UnityObjects.Release(_mesh);
            UnityObjects.Release(_gameObject);
        }
    }
}
