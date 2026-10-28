#nullable enable
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.App
{
    /// <summary>
    /// Jeden panel UI Toolkit přes celou hru (docs/unity/02-architektura.md §8)
    /// s pevnými vrstvami zdola nahoru: popisky světa → HUD → obrazovky →
    /// vyskakovací (tooltipy, toasty).
    ///
    /// <para>Žije na objektu kompozičního kořene (<c>DontDestroyOnLoad</c>),
    /// takže menu i hra kreslí do téhož panelu a přechod scén UI neblikne.
    /// Panel je kopie assetu — měřítko se mění za běhu a asset v editoru
    /// nesmí zůstat přepsaný.</para>
    ///
    /// <para><b>Měřítko</b> = <c>GameSettings.UiScaleFor(výška okna)</c>, jako
    /// MonoGame verze: obnoví se při změně nastavení i velikosti okna.</para>
    /// </summary>
    public sealed class UiHost : IDisposable
    {
        private readonly GameObject _gameObject;
        private readonly PanelSettings _panel;
        private readonly SettingsService _settings;
        private int _height;

        public UiHost(PanelSettings template, Transform parent, SettingsService settings)
        {
            _settings = settings;
            _panel = UnityEngine.Object.Instantiate(template);
            _panel.name = "CivDle UI (runtime)";
            _gameObject = new GameObject("UI");
            _gameObject.transform.SetParent(parent, worldPositionStays: false);
            var document = _gameObject.AddComponent<UIDocument>();
            document.panelSettings = _panel;
            Pump = _gameObject.AddComponent<FramePump>();
            Root = document.rootVisualElement;
            Root.pickingMode = PickingMode.Ignore;
            Root.AddToClassList("civ-root");

            WorldLabels = Layer("world-labels", picking: false);
            Hud = Layer("hud", picking: false);
            Screens = Layer("screens", picking: false);
            Popups = Layer("popups", picking: false);

            settings.Changed += _ => Rescale(force: true);
            Rescale(force: true);
        }

        /// <summary>Takt po snímcích pro služby UI (export obrázků).</summary>
        public FramePump Pump { get; }

        /// <summary>Kořen panelu.</summary>
        public VisualElement Root { get; }

        /// <summary>Popisky světa (jména sídel, čtvrtí) — nikdy nechytají myš.</summary>
        public VisualElement WorldLabels { get; }

        /// <summary>HUD hry (pruh surovin, nabídky, cíle).</summary>
        public VisualElement Hud { get; }

        /// <summary>Obrazovky (menu, nastavení, dialogy).</summary>
        public VisualElement Screens { get; }

        /// <summary>Tooltipy, toasty, oslavy — nad vším.</summary>
        public VisualElement Popups { get; }

        /// <summary>Měřítko panelu (pixely UI → pixely obrazovky).</summary>
        public float Scale => _panel.scale;

        /// <summary>
        /// Je kurzor nad prvkem UI, který chytá myš? (Vstup do světa pak nejde.)
        /// Pozice v pixelech okna s Y dolů, jak ji dává <see cref="InputService"/>.
        /// </summary>
        public bool IsPointerOverUi(System.Numerics.Vector2 pointer)
        {
            var panel = Root.panel;
            if (panel == null)
            {
                return false;
            }

            var point = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pointer.X, pointer.Y));
            var picked = panel.Pick(point);
            return picked != null && picked != Root && !IsLayer(picked);
        }

        /// <summary>
        /// Stiskne prvek UI pod kurzorem — tlačítko A ovladače. Kurzor vede
        /// pravý stick (systémový kurzor), klik ale přijde z ovladače, ne z myši:
        /// tlačítku, přepínači nebo poli se pošle „potvrzení" (jako Enter na
        /// zaměřeném prvku), plochám, které poslouchají jen ukazatel (graf
        /// výzkumu, planety galaxie, časosběr), krátký klik ukazatelem na
        /// místě kurzoru. Vrací, jestli se něco stisklo.
        /// </summary>
        public bool SubmitAt(System.Numerics.Vector2 pointer)
        {
            var panel = Root.panel;
            if (panel == null)
            {
                return false;
            }

            var point = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pointer.X, pointer.Y));
            var picked = panel.Pick(point);
            if (picked == null || picked == Root || IsLayer(picked))
            {
                return false;
            }

            for (var element = picked; element != null && element != Root; element = element.parent)
            {
                // První prvek, který jde zaměřit — popisek uvnitř tlačítka sám nic nedělá.
                if (element.canGrabFocus && element.enabledInHierarchy)
                {
                    element.Focus();
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = element;
                        element.SendEvent(submit);
                    }

                    return true;
                }
            }

            Click(picked, point);
            return true;
        }

        /// <summary>Krátký klik levým tlačítkem (dolů a hned nahoru) na prvek v bodě panelu.</summary>
        private static void Click(VisualElement target, Vector2 point)
        {
            var down = new Event { type = EventType.MouseDown, mousePosition = point, button = 0, clickCount = 1 };
            using (var pointerDown = PointerDownEvent.GetPooled(down))
            {
                pointerDown.target = target;
                target.SendEvent(pointerDown);
            }

            var up = new Event { type = EventType.MouseUp, mousePosition = point, button = 0, clickCount = 1 };
            using (var pointerUp = PointerUpEvent.GetPooled(up))
            {
                pointerUp.target = target;
                target.SendEvent(pointerUp);
            }
        }

        /// <summary>
        /// Přesměruje UI hry do textury (focení do obchodu: HUD a panely na
        /// snímku v jeho rozlišení), nebo s <c>null</c> zpátky na obrazovku.
        /// Měřítko se přepočítá podle výšky textury.
        /// </summary>
        public void RenderInto(RenderTexture? target)
        {
            _panel.targetTexture = target;

            // Textura se musí každý snímek vyčistit do průhledna — jinak pod
            // novým HUD prosvítá panel z minulého záběru (na obrazovce to dělá kamera).
            _panel.clearColor = target != null;
            _panel.colorClearValue = Color.clear;
            Rescale(force: true);
        }

        /// <summary>
        /// Panel UI kreslený do textury (sdílecí karta, titulky videa) — se
        /// stejným vzhledem jako hra. Měřítko je pevné: rozměry v něm jsou
        /// pixely snímku děleno <paramref name="scale"/>, ať text roste s obrázkem.
        /// </summary>
        public OffscreenPanel CreateOffscreen(RenderTexture target, float scale) => new OffscreenPanel(_panel, target, scale);

        /// <summary>Obnoví měřítko, když se změnila výška okna; volat jednou za snímek.</summary>
        public void Update() => Rescale(force: false);

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_gameObject);
            UnityEngine.Object.Destroy(_panel);
        }

        private void Rescale(bool force)
        {
            // Panel kreslený do textury (focení, testy) má „obrazovku" velkou jako textura.
            int height = _panel.targetTexture != null ? _panel.targetTexture.height : Screen.height;
            if (!force && height == _height)
            {
                return;
            }

            _height = height;
            _panel.scale = _settings.Current.UiScaleFor(height);
        }

        private bool IsLayer(VisualElement element) =>
            element == WorldLabels || element == Hud || element == Screens || element == Popups;

        private VisualElement Layer(string name, bool picking)
        {
            var layer = new VisualElement { name = name, pickingMode = picking ? PickingMode.Position : PickingMode.Ignore };
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            Root.Add(layer);
            return layer;
        }
    }
}
