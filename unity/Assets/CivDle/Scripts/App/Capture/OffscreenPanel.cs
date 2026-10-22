#nullable enable
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.App
{
    /// <summary>
    /// Panel UI Toolkit, který kreslí do textury místo na obrazovku (karta,
    /// titulky videa). Kopie panelu hry — stejné téma a písmo — s cílovou
    /// texturou a pevným měřítkem; vstup nedostává.
    ///
    /// <para>Kreslí se v herní smyčce jako každý panel: obsah se do textury
    /// dostane až na konci snímku, proto čtenář čeká
    /// (<c>WaitForEndOfFrame</c>), než texturu přečte.</para>
    /// </summary>
    public sealed class OffscreenPanel : IDisposable
    {
        private readonly GameObject _gameObject;
        private readonly PanelSettings _panel;

        internal OffscreenPanel(PanelSettings template, RenderTexture target, float scale)
        {
            _panel = UnityEngine.Object.Instantiate(template);
            _panel.name = "CivDle offscreen";
            _panel.targetTexture = target;
            _panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panel.scale = scale;
            _panel.clearColor = true;
            _panel.colorClearValue = Color.clear;
            _gameObject = new GameObject("Offscreen UI");
            var document = _gameObject.AddComponent<UIDocument>();
            document.panelSettings = _panel;
            Root = document.rootVisualElement;
            Root.pickingMode = PickingMode.Ignore;
            Root.AddToClassList("civ-root");
        }

        /// <summary>Kořen panelu (velký jako textura v jednotkách panelu).</summary>
        public VisualElement Root { get; }

        public void Dispose()
        {
            World.UnityObjects.Release(_gameObject);
            World.UnityObjects.Release(_panel);
        }
    }
}
