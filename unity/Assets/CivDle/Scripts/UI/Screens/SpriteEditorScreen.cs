#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Kreslítko spritů pro tvůrce obsahu (převod MonoGame <c>SpriteEditorScreen</c>):
    /// mřížka 32×32 — rozlišení, v jakém hra kreslí budovy — paleta, štětec,
    /// kbelík a guma. Výsledek se uloží jako PNG do <c>sprites/</c> modu a hra
    /// ho při dalším startu použije místo procedurálního modelu.
    ///
    /// <para>Mod bez obrázku je barevný čtvereček; nutit hráče kvůli jedné budově
    /// do externího editoru je překážka, po které nikdo nic neudělá. Pravé
    /// tlačítko maže vždycky — nejčastější oprava nemá stát za výběr gumy.
    /// Model je pole barev (shora dolů), zápis obyčejné PNG.</para>
    /// </summary>
    public sealed class SpriteEditorScreen : DialogScreen
    {
        /// <summary>Rozlišení kresby — musí sedět s rozlišením spritů budov.</summary>
        internal const int Size = 32;

        /// <summary>Kolik pixelů UI zabírá jeden pixel kresby.</summary>
        private const float Scale = 14f;

        private static readonly Color32[] Palette =
        {
            new Color32(0, 0, 0, 0), // průhledná = guma
            new Color32(30, 30, 36, 255), new Color32(90, 90, 100, 255), new Color32(150, 152, 158, 255), new Color32(226, 230, 236, 255),
            new Color32(120, 78, 44, 255), new Color32(176, 122, 62, 255), new Color32(214, 176, 110, 255),
            new Color32(70, 120, 60, 255), new Color32(120, 190, 90, 255), new Color32(180, 220, 120, 255),
            new Color32(60, 100, 160, 255), new Color32(90, 160, 220, 255), new Color32(150, 210, 245, 255),
            new Color32(160, 50, 50, 255), new Color32(220, 100, 70, 255), new Color32(240, 190, 90, 255),
            new Color32(120, 70, 150, 255), new Color32(200, 130, 220, 255), new Color32(240, 240, 250, 255),
        };

        private readonly string _targetPath;
        private readonly Color32[] _pixels = new Color32[Size * Size];
        private readonly Color32[] _upload = new Color32[Size * Size];
        private readonly Texture2D _drawing;
        private readonly Texture2D _checker;
        private int _color = 1;
        private bool _fillMode;
        private bool _painting;
        private bool _erasing;
        private string _status = string.Empty;

        /// <param name="targetPath">Kam se PNG uloží (soubor, ne složka).</param>
        public SpriteEditorScreen(UiContext ui, string targetPath)
            : base(ui, Size * Scale + 40f)
        {
            _targetPath = targetPath;
            _drawing = NewTexture("sprite-edit");
            _checker = Checker();
            LoadExisting();
            Upload();
            Rebuild();
        }

        /// <summary>Kresba (testy): pixel shora dolů.</summary>
        internal Color32 PixelAt(int x, int y) => _pixels[y * Size + x];

        public override void Dispose()
        {
            base.Dispose();
            World.UnityObjects.Release(_drawing);
            World.UnityObjects.Release(_checker);
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["spriteedit.title"], loc["spriteedit.hint"]);
            Body.Add(Canvas());
            Body.Add(PaletteRow());
            if (_status.Length > 0)
            {
                Line(Body, _status, UiPalette.Good, center: true);
            }

            AddButton(_fillMode ? loc["spriteedit.brush"] : loc["spriteedit.fill"], () =>
            {
                _fillMode = !_fillMode;
                Rebuild();
            });
            AddButton(loc["spriteedit.clear"], () =>
            {
                Array.Clear(_pixels, 0, _pixels.Length);
                Upload();
            });
            AddButton(loc["spriteedit.save"], Save);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Plátno: šachovnice pod kresbou (jinak nejde poznat průhledný pixel od bílého).</summary>
        private VisualElement Canvas()
        {
            var frame = new VisualElement();
            frame.style.width = Size * Scale;
            frame.style.height = Size * Scale;
            frame.style.alignSelf = Align.Center;
            frame.style.backgroundImage = new StyleBackground(_checker);
            var image = new Image { image = _drawing, scaleMode = ScaleMode.StretchToFill };
            image.style.flexGrow = 1f;
            frame.Add(image);
            frame.RegisterCallback<PointerDownEvent>(evt =>
            {
                _painting = true;
                _erasing = evt.button == 1;
                frame.CapturePointer(evt.pointerId);
                Paint(evt.localPosition, start: true);
            });
            frame.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_painting)
                {
                    Paint(evt.localPosition, start: false);
                }
            });
            frame.RegisterCallback<PointerUpEvent>(evt =>
            {
                _painting = false;
                frame.ReleasePointer(evt.pointerId);
            });
            return frame;
        }

        private VisualElement PaletteRow()
        {
            var row = new VisualElement();
            row.AddToClassList("civ-row");
            row.style.justifyContent = Justify.Center;
            row.style.marginTop = 10f;
            for (int i = 0; i < Palette.Length; i++)
            {
                int index = i;
                var swatch = new VisualElement();
                swatch.style.width = 22f;
                swatch.style.height = 22f;
                swatch.style.marginRight = 2f;
                swatch.style.backgroundColor = Palette[i].a > 0 ? (Color)Palette[i] : (Color)new Color32(90, 90, 100, 255);
                if (i == _color)
                {
                    swatch.style.borderBottomWidth = 3f;
                    swatch.style.borderBottomColor = UiKit.Color(UiPalette.TextBright);
                }

                swatch.RegisterCallback<PointerDownEvent>(_ =>
                {
                    _color = index;
                    Rebuild();
                });
                row.Add(swatch);
            }

            return row;
        }

        /// <summary>Štětec nebo kbelík na pixel pod ukazatelem (souřadnice plátna v UI).</summary>
        internal void Paint(Vector2 local, bool start)
        {
            int x = (int)(local.x / Scale);
            int y = (int)(local.y / Scale);
            if (x < 0 || y < 0 || x >= Size || y >= Size)
            {
                return;
            }

            var color = _erasing ? new Color32(0, 0, 0, 0) : Palette[_color];
            if (_fillMode && start)
            {
                Fill(x, y, color);
            }
            else if (!_fillMode)
            {
                _pixels[y * Size + x] = color;
            }

            Upload();
        }

        /// <summary>Kbelík: přebarví souvislou plochu stejné barvy (vlnou, bez rekurze).</summary>
        private void Fill(int startX, int startY, Color32 color)
        {
            var from = _pixels[startY * Size + startX];
            if (Same(from, color))
            {
                return;
            }

            var queue = new Queue<(int X, int Y)>();
            queue.Enqueue((startX, startY));
            while (queue.Count > 0)
            {
                var (x, y) = queue.Dequeue();
                if (x < 0 || y < 0 || x >= Size || y >= Size || !Same(_pixels[y * Size + x], from))
                {
                    continue;
                }

                _pixels[y * Size + x] = color;
                queue.Enqueue((x + 1, y));
                queue.Enqueue((x - 1, y));
                queue.Enqueue((x, y + 1));
                queue.Enqueue((x, y - 1));
            }
        }

        private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        /// <summary>Rozkreslený obrázek se při návratu do editoru načte zpátky; nečitelný = prázdné plátno.</summary>
        private void LoadExisting()
        {
            try
            {
                if (!File.Exists(_targetPath))
                {
                    return;
                }

                var texture = new Texture2D(2, 2);
                try
                {
                    if (texture.LoadImage(File.ReadAllBytes(_targetPath)) && texture.width == Size && texture.height == Size)
                    {
                        var loaded = texture.GetPixels32();
                        for (int y = 0; y < Size; y++)
                        {
                            Array.Copy(loaded, (Size - 1 - y) * Size, _pixels, y * Size, Size);
                        }
                    }
                }
                finally
                {
                    World.UnityObjects.Release(texture);
                }
            }
            catch (IOException)
            {
                // Nečitelný soubor = začíná se na prázdném plátně.
            }
        }

        private void Save()
        {
            try
            {
                string? directory = Path.GetDirectoryName(_targetPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(_targetPath, _drawing.EncodeToPNG());
                _status = Ui.Loc.Format("spriteedit.saved", Path.GetFileName(_targetPath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _status = ex.Message;
            }

            Rebuild();
        }

        /// <summary>Kresba do textury — textura má první řádek dole.</summary>
        private void Upload()
        {
            for (int y = 0; y < Size; y++)
            {
                Array.Copy(_pixels, y * Size, _upload, (Size - 1 - y) * Size, Size);
            }

            _drawing.SetPixels32(_upload);
            _drawing.Apply(updateMipmaps: false);
        }

        private static Texture2D NewTexture(string name) =>
            new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name };

        private static Texture2D Checker()
        {
            var texture = NewTexture("sprite-edit-checker");
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    pixels[y * Size + x] = (x + y) % 2 == 0 ? new Color32(60, 62, 70, 255) : new Color32(48, 50, 58, 255);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false);
            return texture;
        }
    }
}
