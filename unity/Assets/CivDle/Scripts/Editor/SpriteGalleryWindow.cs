#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.World;
using UnityEditor;
using UnityEngine;

namespace CivDle.Editor
{
    /// <summary>
    /// Galerie spritů (<c>CivDle ▸ Galerie spritů</c>): všechny procedurální
    /// sprity tak, jak je namaluje <see cref="SpriteCatalog"/> — Domovina,
    /// kolonie i ikony planet.
    ///
    /// <para>Náhrada <c>LOOK_PREVIEW_DIR</c> z MonoGame verze: autor vidí
    /// kresbu bez spouštění hry, filtruje podle ID a umí vše vyexportovat do PNG
    /// (kontrola, porovnání, podklad pro lepší pixel art ve fázi F4b).</para>
    /// </summary>
    public sealed class SpriteGalleryWindow : EditorWindow
    {
        private readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private SpriteCatalog? _catalog;
        private string _filter = string.Empty;
        private float _scale = 3f;
        private Vector2 _scroll;
        private string? _error;

        [MenuItem("CivDle/Galerie spritů")]
        public static void Open() => GetWindow<SpriteGalleryWindow>("Galerie spritů");

        private void OnEnable() => Reload();

        private void OnDisable() => ReleaseTextures();

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Znovu namalovat", EditorStyles.toolbarButton, GUILayout.Width(110)))
                {
                    Reload();
                }

                _filter = EditorGUILayout.TextField(_filter, EditorStyles.toolbarSearchField);
                _scale = GUILayout.HorizontalSlider(_scale, 1f, 6f, GUILayout.Width(100));
                if (GUILayout.Button("Export PNG…", EditorStyles.toolbarButton, GUILayout.Width(90)))
                {
                    Export();
                }
            }

            if (_error != null)
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
                return;
            }

            if (_catalog == null)
            {
                return;
            }

            var ids = _catalog.Ids.Where(id => _filter.Length == 0 || id.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            EditorGUILayout.LabelField($"{ids.Count} z {_catalog.Ids.Count} spritů", EditorStyles.miniLabel);

            const float cellLabel = 14f;
            float cell = 32f * _scale + 8f;
            int columns = Mathf.Max(1, (int)((position.width - 20f) / cell));
            int rows = (ids.Count + columns - 1) / columns;

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            var area = GUILayoutUtility.GetRect(columns * cell, rows * (cell + cellLabel));
            for (int i = 0; i < ids.Count; i++)
            {
                var image = _catalog.Get(ids[i])!;
                var texture = TextureFor(ids[i], image);
                float x = area.x + (i % columns) * cell;
                float y = area.y + (i / columns) * (cell + cellLabel);
                float fit = Mathf.Min(1f, (cell - 8f) / (Mathf.Max(image.Width, image.Height) * _scale));
                float w = image.Width * _scale * fit;
                float h = image.Height * _scale * fit;
                GUI.DrawTexture(new Rect(x + (cell - w) * 0.5f, y + (cell - h), w, h), texture, ScaleMode.StretchToFill);
                GUI.Label(new Rect(x, y + cell, cell, cellLabel), new GUIContent(ids[i], ids[i]), EditorStyles.miniLabel);
            }

            EditorGUILayout.EndScrollView();
        }

        private void Reload()
        {
            ReleaseTextures();
            _error = null;
            try
            {
                string data = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));
                var home = new ContentLoader().LoadFrom(data);
                var galaxy = new GalaxyContent(data, Array.Empty<ModPackage>(), home);
                var catalog = new SpriteCatalog(home.Fauna, home.Buildings.All);
                foreach (var world in home.Galaxy.Colonies)
                {
                    catalog.EnsureContent(galaxy.For(world.Id));
                }

                catalog.EnsurePlanets(galaxy.Catalog);
                _catalog = catalog;
            }
            catch (Exception error)
            {
                _error = $"Obsah nejde načíst: {error.Message}";
                _catalog = null;
            }

            Repaint();
        }

        private Texture2D TextureFor(string id, SpriteImage image)
        {
            if (!_textures.TryGetValue(id, out var texture))
            {
                texture = RuntimeTextures.FromImage(image, id);
                _textures[id] = texture;
            }

            return texture;
        }

        private void Export()
        {
            if (_catalog == null)
            {
                return;
            }

            string folder = EditorUtility.SaveFolderPanel("Kam uložit sprity", string.Empty, "sprity");
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            foreach (string id in _catalog.Ids)
            {
                var texture = TextureFor(id, _catalog.Get(id)!);
                File.WriteAllBytes(Path.Combine(folder, id + ".png"), texture.EncodeToPNG());
            }

            EditorUtility.RevealInFinder(folder);
        }

        private void ReleaseTextures()
        {
            foreach (var texture in _textures.Values)
            {
                DestroyImmediate(texture);
            }

            _textures.Clear();
        }
    }
}
