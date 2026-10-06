#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI
{
    /// <summary>
    /// Katalog UXML šablon obrazovek a HUD (docs/unity/02-architektura.md §8):
    /// asset s odkazy na <see cref="VisualTreeAsset"/> podle jména souboru.
    ///
    /// <para>Plní ho nastavení projektu (<c>ProjectSetup</c> projde
    /// <c>Assets/CivDle/UI</c>) — do buildu se tak dostanou přesně šablony,
    /// které hra používá, bez složky Resources a bez hledání podle cesty.</para>
    /// </summary>
    [CreateAssetMenu(menuName = "CivDle/UI katalog")]
    public sealed class UiCatalog : ScriptableObject
    {
        [SerializeField]
        private List<VisualTreeAsset> _trees = new List<VisualTreeAsset>();

        private Dictionary<string, VisualTreeAsset>? _byName;

        /// <summary>Šablony v katalogu (nastavení projektu, testy).</summary>
        public IReadOnlyList<VisualTreeAsset> Trees => _trees;

        /// <summary>Nahradí obsah katalogu (jen nastavení projektu).</summary>
        public void SetTrees(IEnumerable<VisualTreeAsset> trees)
        {
            _trees = new List<VisualTreeAsset>(trees);
            _byName = null;
        }

        /// <summary>Šablona podle jména souboru (bez přípony).</summary>
        public VisualTreeAsset Get(string name)
        {
            if (_byName == null)
            {
                _byName = new Dictionary<string, VisualTreeAsset>(StringComparer.Ordinal);
                foreach (var tree in _trees)
                {
                    if (tree != null)
                    {
                        _byName[tree.name] = tree;
                    }
                }
            }

            return _byName.TryGetValue(name, out var found)
                ? found
                : throw new InvalidOperationException($"UI šablona '{name}' není v katalogu — spusť CivDle ▸ Nastavit projekt.");
        }

        /// <summary>Naklonuje šablonu do nového prvku.</summary>
        public VisualElement Instantiate(string name)
        {
            var root = Get(name).Instantiate();
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.top = 0;
            root.style.right = 0;
            root.style.bottom = 0;
            return root;
        }
    }
}
