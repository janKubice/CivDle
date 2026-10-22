#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Sim;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Strom výzkumu jako souhvězdí (převod MonoGame <c>TechScreen</c>): hvězdy
    /// v prstencích kolem kořene, spojené čarami prerekvizit. Barva hvězdy nese
    /// stav (<see cref="TechText.StateOf"/>), dostupná pulzuje a má prstenec,
    /// klik na ni spustí výzkum, najetí ukáže bublinu u kurzoru. Tažení
    /// posouvá, kolečko přibližuje ke kurzoru, WASD a šipky posouvají
    /// (ne při psaní do hledání). Simulace mezitím stojí.
    ///
    /// <para>Kreslí <see cref="TechGraphView"/> přes <c>Painter2D</c>; rozvržení
    /// je čistý výpočet v logice (<see cref="TechGraphLayout"/>).</para>
    /// </summary>
    public sealed class TechScreen : UiScreen
    {
        private const float KeyboardPanSpeed = 600f;

        private readonly Simulation _simulation;
        private readonly TechGraphView _graph;
        private readonly TextField _search;
        private readonly Label _searchResult;
        private readonly Label _auto;
        private readonly VisualElement _hover;
        private readonly Label _hoverTitle;
        private readonly Label _hoverBody;
        private int _hoverShown = -2;

        public TechScreen(UiContext ui, Simulation simulation)
            : base(ui, "Tech")
        {
            _simulation = simulation;
            _search = Q<TextField>("search");
            _searchResult = Q<Label>("search-result");
            _auto = Q<Label>("auto");
            _hover = Q<VisualElement>("hover");
            _hoverTitle = Q<Label>("hover-title");
            _hoverBody = Q<Label>("hover-body");
            _hover.style.display = DisplayStyle.None;
            Q<Button>("close").clicked += Close;

            _graph = new TechGraphView(ui, simulation);
            Q<VisualElement>("graph").Add(_graph);
            _graph.Researched += OnResearched;
            _search.RegisterValueChangedCallback(evt => ApplySearch(evt.newValue));
            RefreshAuto();
        }

        /// <summary>Plátno (testy, smoke).</summary>
        public TechGraphView Graph => _graph;

        /// <summary>Escape napřed zruší hledání a teprve podruhé zavře — kdo hledal, chce zpátky celý strom.</summary>
        public override bool HandleEscape()
        {
            if (_graph.IsSearching)
            {
                _search.value = string.Empty;
                return true;
            }

            Close();
            return true;
        }

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            _graph.RefreshTexts();
            ApplySearch(_search.value);
            RefreshAuto();
        }

        public override void Update(float deltaTime)
        {
            // Když hráč píše do hledání, klávesy patří jemu, ne plátnu.
            if (!IsTyping())
            {
                var keys = Ui.Keyboard;
                var pan = Vector2.zero;
                if (keys.IsDown(GameKey.A) || keys.IsDown(GameKey.Left)) pan.x += 1f;
                if (keys.IsDown(GameKey.D) || keys.IsDown(GameKey.Right)) pan.x -= 1f;
                if (keys.IsDown(GameKey.W) || keys.IsDown(GameKey.Up)) pan.y += 1f;
                if (keys.IsDown(GameKey.S) || keys.IsDown(GameKey.Down)) pan.y -= 1f;
                if (pan != Vector2.zero)
                {
                    _graph.PanBy(pan * (KeyboardPanSpeed * deltaTime));
                }
            }

            _graph.Tick(deltaTime);
            UpdateHover();
        }

        /// <summary>Hledání (smoke test nemá klávesnici); vrací počet nálezů.</summary>
        public int Search(string query)
        {
            _search.value = query;
            return _graph.MatchCount;
        }

        private void ApplySearch(string? query)
        {
            _graph.Search(query);
            _searchResult.text = _graph.IsSearching ? Ui.Loc.Format("search.results", _graph.MatchCount) : string.Empty;
        }

        private void OnResearched(int techIndex)
        {
            // Odemčení musí být slyšet i vidět (neúspěch — drahé, zamčené — se neprojeví).
            Ui.Sounds.PlayChime();

            // Vyzkoumáním se odhalí navazující uzly — rejstřík zestárl.
            _graph.RebuildSearchIndex();
            ApplySearch(_search.value);
            RefreshAuto();
            _hoverShown = -2;
        }

        private void RefreshAuto()
        {
            string line = TechText.AutoResearchLine(Ui.Loc, _simulation);
            _auto.text = line;
            _auto.style.display = line.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Bublina uzlu u kurzoru — hráč nemá očima skákat na spodek obrazovky.</summary>
        private void UpdateHover()
        {
            int hovered = _graph.Hovered;
            if (hovered < 0)
            {
                if (_hoverShown != -1)
                {
                    _hover.style.display = DisplayStyle.None;
                    _hoverShown = -1;
                }

                return;
            }

            if (hovered != _hoverShown)
            {
                _hoverShown = hovered;
                var (title, body, accent) = TechText.Tooltip(Ui.Content, Ui.Loc, _simulation, hovered);
                _hoverTitle.text = title;
                _hoverTitle.style.color = UiKit.Color(accent);
                _hoverBody.text = body;
                _hover.style.display = DisplayStyle.Flex;
            }

            var pointer = _graph.PointerPosition;
            var size = Root.layout.size;
            float x = pointer.x + 18f;
            float y = pointer.y + 18f;
            float width = _hover.layout.width;
            float height = _hover.layout.height;
            if (!float.IsNaN(width) && x + width > size.x)
            {
                x = Mathf.Max(0f, pointer.x - 18f - width);
            }

            if (!float.IsNaN(height) && y + height > size.y)
            {
                y = Mathf.Max(0f, pointer.y - 18f - height);
            }

            _hover.style.left = x;
            _hover.style.top = y;
        }

        private bool IsTyping()
        {
            var focused = Root.panel?.focusController?.focusedElement as VisualElement;
            return focused != null && (focused == _search || _search.Contains(focused));
        }
    }

    /// <summary>
    /// Plátno souhvězdí: hvězdné pozadí, spojnice prerekvizit (lomené po
    /// prstenci — nekříží se), hvězdy jako vrstvené kosočtverce se září,
    /// prstenec u dostupných, záblesk po vyzkoumání a jména pod hvězdami
    /// (prvky z poolu, které se nepřekrývají). Převod kreslení MonoGame
    /// <c>TechScreen.Draw</c>.
    /// </summary>
    public sealed class TechGraphView : VisualElement
    {
        private const float MinZoom = 0.28f;
        private const float MaxZoom = 1.4f;
        private const float WheelStep = 1.2f;

        /// <summary>Pod tímhle přiblížením se jména vynechají — slila by se do šmouhy.</summary>
        private const float LabelZoom = 0.5f;

        /// <summary>Jak dlouho trvá záblesk po dokončení výzkumu.</summary>
        private const float FlashSeconds = 1.1f;

        private const float BaseFontSize = 16f;
        private const int LabelRows = 3;

        private readonly UiContext _ui;
        private readonly Simulation _simulation;
        private readonly TechGraphLayout _layout;
        private readonly List<System.Numerics.Vector2> _edgePoints = new List<System.Numerics.Vector2>();
        private readonly List<Label> _labels = new List<Label>();
        private readonly List<Rect> _labelBoxes = new List<Rect>();
        private readonly string[] _names;
        private readonly Vector2[] _nameSizes;
        private SearchIndex _search = new SearchIndex(Array.Empty<string>());
        private Vector2 _pan;
        private float _zoom = 1f;
        private float _time;
        private bool _dragging;
        private Vector2 _dragOrigin;
        private Vector2 _panOrigin;
        private int _flashNode = -1;
        private float _flashAge;
        private bool _centered;

        public TechGraphView(UiContext ui, Simulation simulation)
        {
            _ui = ui;
            _simulation = simulation;
            _layout = new TechGraphLayout(ui.Content.Techs);
            int count = ui.Content.Techs.Count;
            _names = new string[count];
            _nameSizes = new Vector2[count];
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            pickingMode = PickingMode.Position;
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerLeaveEvent>(_ => Hovered = -1);
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (!_centered && layout.width > 0)
                {
                    _centered = true;
                    CenterOnNextTech();
                }
            });
            RefreshTexts();
        }

        /// <summary>Výzkum spuštěný kliknutím (obrazovka obnoví hledání a cedulky).</summary>
        public event Action<int>? Researched;

        /// <summary>Uzel pod kurzorem; −1 = žádný.</summary>
        public int Hovered { get; private set; } = -1;

        /// <summary>Poslední pozice kurzoru nad plátnem (pixely panelu).</summary>
        public Vector2 PointerPosition { get; private set; }

        public bool IsSearching => _search.IsFiltering;

        public int MatchCount => _search.MatchCount;

        public float Zoom => _zoom;

        /// <summary>Jména a rejstřík po změně jazyka.</summary>
        public void RefreshTexts()
        {
            for (int i = 0; i < _names.Length; i++)
            {
                _names[i] = string.Empty; // změří se znovu při kreslení
            }

            RebuildSearchIndex();
        }

        /// <summary>Rejstřík z toho, co hráč vidí (neodhalené uzly se najít nedají).</summary>
        public void RebuildSearchIndex() => _search = new SearchIndex(TechText.SearchEntries(_ui.Content, _ui.Loc, _simulation));

        /// <summary>Nový dotaz: shody a skok na první nález.</summary>
        public void Search(string? query)
        {
            _search.Search(query);
            int first = _search.FirstMatch();
            if (_search.IsFiltering && first >= 0)
            {
                CenterOn(_layout.Center(first));
            }
        }

        /// <summary>Posun plátna (klávesnice).</summary>
        public void PanBy(Vector2 delta)
        {
            _pan += delta;
            ClampPan();
        }

        /// <summary>Snímek: pulz, záblesk, jména.</summary>
        public void Tick(float deltaTime)
        {
            _time += deltaTime;
            if (_flashNode >= 0 && (_flashAge += deltaTime) >= FlashSeconds)
            {
                _flashNode = -1;
            }

            PlaceLabels();
            MarkDirtyRepaint();
        }

        /// <summary>Spustí výzkum uzlu (klik, testy); vrací, jestli se povedl.</summary>
        public bool TryResearch(int techIndex)
        {
            if (techIndex < 0 || _simulation.TryResearch(techIndex) != PlacementResult.Ok)
            {
                return false;
            }

            // Dokončený výzkum je jeden z mála okamžiků, kdy se něco odemkne — musí být vidět.
            _flashNode = techIndex;
            _flashAge = 0f;
            _names[techIndex] = string.Empty;
            Researched?.Invoke(techIndex);
            return true;
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0)
            {
                return;
            }

            _dragging = true;
            _dragOrigin = evt.localPosition;
            _panOrigin = _pan;
            this.CapturePointer(evt.pointerId);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            PointerPosition = evt.localPosition;
            if (_dragging)
            {
                _pan = _panOrigin + ((Vector2)evt.localPosition - _dragOrigin);
                ClampPan();
            }

            Hovered = NodeAt(evt.localPosition);
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.button != 0 || !_dragging)
            {
                return;
            }

            _dragging = false;
            this.ReleasePointer(evt.pointerId);

            // Krátký klik bez tažení je výzkum; tažení jen posouvá.
            var moved = (Vector2)evt.localPosition - _dragOrigin;
            if (Mathf.Abs(moved.x) < 5f && Mathf.Abs(moved.y) < 5f)
            {
                TryResearch(NodeAt(evt.localPosition));
            }
        }

        /// <summary>Kolečko přibližuje ke kurzoru — hráč neztratí místo, kam koukal.</summary>
        private void OnWheel(WheelEvent evt)
        {
            if (Mathf.Approximately(evt.delta.y, 0f))
            {
                return;
            }

            Vector2 cursor = evt.localMousePosition;
            var canvasUnderCursor = (cursor - _pan) / _zoom;
            _zoom = Mathf.Clamp(evt.delta.y < 0 ? _zoom * WheelStep : _zoom / WheelStep, MinZoom, MaxZoom);
            _pan = cursor - canvasUnderCursor * _zoom;
            ClampPan();
            evt.StopPropagation();
        }

        private int NodeAt(Vector2 local)
        {
            var canvas = (local - _pan) / _zoom;
            for (int i = 0; i < _names.Length; i++)
            {
                if (_layout.Bounds(i).Contains((int)canvas.x, (int)canvas.y))
                {
                    return i;
                }
            }

            return -1;
        }

        private void CenterOnNextTech()
        {
            int next = TechText.NextTech(_ui.Content, _simulation);
            CenterOn(next >= 0 ? _layout.Center(next) : new System.Numerics.Vector2(_layout.Width / 2f, _layout.Height / 2f));
        }

        private void CenterOn(System.Numerics.Vector2 canvasPoint)
        {
            var size = layout.size;
            _pan = new Vector2(size.x / 2f - canvasPoint.X * _zoom, size.y / 2f - canvasPoint.Y * _zoom);
            ClampPan();
        }

        /// <summary>Souhvězdí menší než okno se vycentruje; větší se posouvá jen v rámci svých okrajů.</summary>
        private void ClampPan()
        {
            var size = layout.size;
            if (float.IsNaN(size.x) || size.x <= 0f)
            {
                return;
            }

            _pan.x = ClampAxis(_pan.x, size.x, _layout.Width * _zoom);
            _pan.y = ClampAxis(_pan.y, size.y, _layout.Height * _zoom);
        }

        private static float ClampAxis(float pan, float viewport, float canvas) =>
            canvas <= viewport ? (viewport - canvas) / 2f : Mathf.Clamp(pan, viewport - canvas, 0f);

        private Vector2 Shift(System.Numerics.Vector2 point) => new Vector2(point.X * _zoom + _pan.x, point.Y * _zoom + _pan.y);

        private void Draw(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            var size = layout.size;
            var techs = _ui.Content.Techs;
            DrawStarfield(painter, size);

            // Spojnice pod hvězdami — vazby se čtou jako pozadí.
            for (int i = 0; i < techs.Count; i++)
            {
                foreach (int prerequisite in techs[i].PrerequisiteIndices)
                {
                    bool done = _simulation.IsTechResearched(prerequisite);
                    painter.strokeColor = UiKit.Color(done ? TechText.EdgeDoneColor : TechText.EdgeColor);
                    painter.lineWidth = (done ? 2f : 1f) * Mathf.Max(_zoom, 0.6f);
                    _layout.AppendEdgePoints(prerequisite, i, _edgePoints);
                    painter.BeginPath();
                    painter.MoveTo(Shift(_edgePoints[0]));
                    for (int p = 1; p < _edgePoints.Count; p++)
                    {
                        painter.LineTo(Shift(_edgePoints[p]));
                    }

                    painter.Stroke();
                }
            }

            float pulse = 0.75f + 0.25f * Mathf.Sin(_time * 2.4f);
            float star = TechGraphLayout.StarSize * _zoom;
            float margin = TechGraphLayout.HitSize * _zoom;
            for (int i = 0; i < techs.Count; i++)
            {
                var center = Shift(_layout.Center(i));
                if (center.x < -margin || center.x > size.x + margin || center.y < -margin || center.y > size.y + margin)
                {
                    continue;
                }

                // Hledání uzel neschová, jen ztlumí — spojnice by jinak vedly odnikud nikam.
                if (_search.IsFiltering && !_search.IsMatch(i))
                {
                    Diamond(painter, center, star * 0.5f, new Rgba(TechText.UnknownColor, 0.6f));
                    continue;
                }

                var state = TechText.StateOf(_simulation, i);
                if (state == TechNodeState.Unknown)
                {
                    // Dál než krok dopředu se strom nečte — neznámý uzel je tečka v mlze.
                    Diamond(painter, center, star * 0.55f, TechText.UnknownColor);
                    continue;
                }

                var color = TechText.ColorOf(state);
                bool hovered = i == Hovered;
                bool beckons = state == TechNodeState.Available;
                bool affordableSoon = state == TechNodeState.Unaffordable;
                float halo = hovered ? 1.4f : beckons ? pulse : affordableSoon ? 0.9f : 0.7f;
                Diamond(painter, center, star * 2.4f * halo, new Rgba(color, 0.22f));
                Diamond(painter, center, star * 1.5f * halo, new Rgba(color, 0.4f));
                Diamond(painter, center, star * halo, color);
                if (beckons)
                {
                    Ring(painter, center, star * 1.9f * pulse, new Rgba(TechText.AvailableColor, 0.9f));
                }

                if (hovered)
                {
                    Diamond(painter, center, star * 0.45f, new Rgba(255, 255, 255));
                }

                if (i == _flashNode)
                {
                    float t = _flashAge / FlashSeconds;
                    float fade = 1f - t;
                    Ring(painter, center, star * (1.5f + 7f * t), new Rgba(TechText.ResearchedColor, fade));
                    Ring(painter, center, star * (1f + 4f * t), new Rgba(new Rgba(255, 255, 255), fade * 0.7f));
                    Diamond(painter, center, star * (1f + 2f * fade), new Rgba(new Rgba(255, 255, 255), fade * 0.5f));
                }
            }
        }

        /// <summary>
        /// Jména pod hvězdami. Když se jméno nevejde, zkusí se o řádek níž, pak se
        /// vynechá — radši méně jmen než slepenec. Uzel pod kurzorem má přednost;
        /// při hledání se jméno nálezu ukáže i z dálky.
        /// </summary>
        private void PlaceLabels()
        {
            var techs = _ui.Content.Techs;
            var size = layout.size;
            float star = TechGraphLayout.StarSize * _zoom;
            float margin = TechGraphLayout.HitSize * _zoom;
            _labelBoxes.Clear();
            int used = 0;

            // Uzel pod kurzorem první, ať dostane místo vždycky.
            if (Hovered >= 0)
            {
                used = PlaceLabel(Hovered, used, size, star, margin, force: true);
            }

            for (int i = 0; i < techs.Count; i++)
            {
                if (i == Hovered)
                {
                    continue;
                }

                bool found = _search.IsFiltering && _search.IsMatch(i);
                if ((_zoom < LabelZoom && !found) || (_search.IsFiltering && !found))
                {
                    continue;
                }

                used = PlaceLabel(i, used, size, star, margin, force: false);
            }

            for (int i = used; i < _labels.Count; i++)
            {
                if (_labels[i].style.display.value != DisplayStyle.None)
                {
                    _labels[i].style.display = DisplayStyle.None;
                }
            }
        }

        private int PlaceLabel(int techIndex, int used, Vector2 viewport, float star, float margin, bool force)
        {
            var center = Shift(_layout.Center(techIndex));
            if (center.x < -margin || center.x > viewport.x + margin || center.y < -margin || center.y > viewport.y + margin)
            {
                return used;
            }

            var state = TechText.StateOf(_simulation, techIndex);
            if (state == TechNodeState.Unknown)
            {
                return used; // neznámý uzel neprozradí ani jméno
            }

            var label = LabelAt(used);
            if (_names[techIndex].Length == 0)
            {
                _names[techIndex] = TechText.Name(_ui.Content, _ui.Loc, _simulation, techIndex);
                _nameSizes[techIndex] = Vector2.zero;
            }

            if (_nameSizes[techIndex].x <= 0f)
            {
                // Změří se až v panelu (dřív písmo není známé); do té doby se zkusí příště.
                // Měří se ve velikosti písma, kterou prvek právě má, a přepočte na základní.
                var measured = label.MeasureTextSize(_names[techIndex], 0, MeasureMode.Undefined, 0, MeasureMode.Undefined);
                float resolved = label.resolvedStyle.fontSize;
                _nameSizes[techIndex] = resolved > 0f ? measured * (BaseFontSize / resolved) : measured;
            }

            var textSize = _nameSizes[techIndex] * _zoom;
            for (int row = 0; row < LabelRows; row++)
            {
                var at = new Vector2(center.x - textSize.x / 2f, center.y + star * 1.1f + row * textSize.y * 1.15f);
                var box = new Rect(at, textSize);
                if (force || !Collides(box))
                {
                    _labelBoxes.Add(box);
                    if (label.text != _names[techIndex])
                    {
                        label.text = _names[techIndex];
                    }

                    label.style.fontSize = BaseFontSize * _zoom;
                    label.style.left = at.x;
                    label.style.top = at.y;
                    label.style.color = UiKit.Color(techIndex == Hovered ? new Rgba(255, 255, 255) : TechText.NameColor(state));
                    if (label.style.display.value != DisplayStyle.Flex)
                    {
                        label.style.display = DisplayStyle.Flex;
                    }

                    return used + 1;
                }
            }

            return used;
        }

        private bool Collides(Rect box)
        {
            for (int i = 0; i < _labelBoxes.Count; i++)
            {
                if (_labelBoxes[i].Overlaps(box))
                {
                    return true;
                }
            }

            return false;
        }

        private Label LabelAt(int index)
        {
            while (_labels.Count <= index)
            {
                var label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList("civ-tech-label");
                label.style.display = DisplayStyle.None;
                Add(label);
                _labels.Add(label);
            }

            return _labels[index];
        }

        /// <summary>
        /// Hvězdné pozadí — body v souřadnicích plátna (posouvají se se
        /// souhvězdím). Pozice jsou funkce indexu, nic se neukládá.
        /// </summary>
        private void DrawStarfield(Painter2D painter, Vector2 size)
        {
            const int count = 260;
            int span = Math.Max(_layout.Width, _layout.Height);
            for (int i = 0; i < count; i++)
            {
                uint hash = Hash((uint)i);
                float x = (hash % 65521u) / 65521f * span;
                float y = ((hash >> 11) % 65521u) / 65521f * span;
                var point = Shift(new System.Numerics.Vector2(x, y));
                if (point.x < 0 || point.x > size.x || point.y < 0 || point.y > size.y)
                {
                    continue;
                }

                float brightness = 0.12f + (hash >> 24) / 255f * 0.28f;
                float dot = 1f + ((hash >> 22) & 1);
                painter.fillColor = new Color(1f, 1f, 1f, brightness);
                painter.BeginPath();
                painter.MoveTo(point);
                painter.LineTo(point + new Vector2(dot, 0f));
                painter.LineTo(point + new Vector2(dot, dot));
                painter.LineTo(point + new Vector2(0f, dot));
                painter.ClosePath();
                painter.Fill();
            }
        }

        /// <summary>Kosočtverec = čtverec otočený o 45° — levná hvězda; vrstvením vznikne zář.</summary>
        private static void Diamond(Painter2D painter, Vector2 center, float size, Rgba color)
        {
            float half = size * 0.7071f; // úhlopříčka čtverce o hraně size
            painter.fillColor = UiKit.Color(color);
            painter.BeginPath();
            painter.MoveTo(center + new Vector2(0f, -half));
            painter.LineTo(center + new Vector2(half, 0f));
            painter.LineTo(center + new Vector2(0f, half));
            painter.LineTo(center + new Vector2(-half, 0f));
            painter.ClosePath();
            painter.Fill();
        }

        /// <summary>Prstenec z dvanácti drobných kosočtverců kolem hvězdy.</summary>
        private static void Ring(Painter2D painter, Vector2 center, float radius, Rgba color)
        {
            const int segments = 12;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Diamond(painter, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, radius * 0.22f, color);
            }
        }

        private static uint Hash(uint x)
        {
            x ^= 0x5EEDu;
            x *= 0x9E3779B1u;
            x ^= x >> 15;
            x *= 0x85EBCA77u;
            x ^= x >> 13;
            return x;
        }
    }
}
