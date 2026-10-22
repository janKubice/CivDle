#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Controls
{
    /// <summary>
    /// Jeden graf: řada čísel v čase jako lomená čára s gradientem pod ní
    /// (převod kreslení MonoGame <c>LineChart</c>). Geometrie — rozsah osy,
    /// poloha bodu — je v logice (<see cref="StatsCharts"/>); prvek jen kreslí.
    ///
    /// <para>Výplň pod čarou je opravdový gradient (barva vrcholů od čáry
    /// dolů slábne), čára má měkkou záři pod sebou a konec křivky prstenec —
    /// poslední hodnota je ta, kterou hráč v grafu hledá nejdřív. Kreslí se
    /// jen při změně rozměru; data se po otevření nemění.</para>
    /// </summary>
    public sealed class LineChartElement : VisualElement
    {
        /// <summary>Víc bodů se do pár set pixelů šířky stejně nevejde — řada se proředí.</summary>
        private const int MaxPoints = 600;

        private static readonly Color32 Background = new Color32(16, 20, 27, 255);
        private static readonly Color32 Baseline = new Color32(70, 78, 88, 255);
        private static readonly Color32 Guide = new Color32(44, 52, 62, 255);

        private readonly IReadOnlyList<double> _values;
        private readonly Color _color;

        public LineChartElement(IReadOnlyList<double> values, Rgba color)
        {
            _values = values;
            _color = UiKit.Color(color);
            pickingMode = PickingMode.Ignore;

            // Podklad stylem, ne štětcem: je tak určitě pod výplní z vlastního
            // meshe, ať je pořadí kreslení uvnitř kontextu jakékoli.
            style.backgroundColor = (Color)Background;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            var rect = contentRect;
            float width = rect.width;
            float height = rect.height;
            if (width < 4f || height < 4f)
            {
                return;
            }

            var painter = context.painter2D;
            FillRect(painter, 0f, height - 1f, width, 1f, Baseline);

            // Vodicí linky po čtvrtinách — bez nich se z křivky nedá odhadnout
            // výška. Přerušované, ať konkurují křivce míň než plná linka.
            for (int i = 1; i < 4; i++)
            {
                float y = Mathf.Round(height - height * i / 4f);
                for (float x = 0f; x < width; x += 6f)
                {
                    FillRect(painter, x, y, 3f, 1f, Guide);
                }
            }

            int count = _values.Count;
            if (count == 0)
            {
                return;
            }

            var (min, max) = StatsCharts.RangeOf(_values);
            if (count == 1)
            {
                // Jediný bod nemá co spojovat — aspoň tečka, ať graf nemlčí.
                var only = Point(0, width, height, min, max);
                FillRect(painter, only.x, only.y - 1f, 3f, 3f, _color);
                return;
            }

            int step = Math.Max(1, (count + MaxPoints - 1) / MaxPoints);
            int points = (count - 1) / step + 1 + ((count - 1) % step != 0 ? 1 : 0);
            FillGradient(context, step, points, width, height, min, max);

            // Měkká záře pod čarou + ostrá čára navrch.
            Stroke(painter, step, width, height, min, max, WithAlpha(_color, 0.30f), 4f);
            Stroke(painter, step, width, height, min, max, _color, 2f);

            // Koncová tečka s prstencem a stopkou ke dnu: „tady jsi teď".
            var last = Point(count - 1, width, height, min, max);
            FillRect(painter, last.x, last.y, 1f, Mathf.Max(1f, height - last.y), WithAlpha(_color, 0.4f));
            FillRect(painter, last.x - 5f, last.y - 5f, 10f, 10f, WithAlpha(_color, 0.35f));
            FillRect(painter, last.x - 3f, last.y - 3f, 6f, 6f, new Color(1f, 1f, 1f, 0.9f));
            FillRect(painter, last.x - 2f, last.y - 2f, 4f, 4f, _color);
        }

        /// <summary>Plocha pod čarou: pruh na úsek, nahoře u čáry sytý, dole průhledný.</summary>
        private void FillGradient(MeshGenerationContext context, int step, int points, float width, float height, double min, double max)
        {
            int segments = points - 1;
            var mesh = context.Allocate(segments * 4, segments * 6);
            Color32 top = WithAlpha(_color, 0.26f);
            Color32 bottom = WithAlpha(_color, 0f);
            int previousIndex = 0;
            var previous = Point(0, width, height, min, max);
            for (int s = 0; s < segments; s++)
            {
                int index = Math.Min(_values.Count - 1, previousIndex + step);
                var point = Point(index, width, height, min, max);
                ushort v = (ushort)(s * 4);
                mesh.SetNextVertex(Vertex(previous.x, previous.y, top));
                mesh.SetNextVertex(Vertex(point.x, point.y, top));
                mesh.SetNextVertex(Vertex(point.x, height, bottom));
                mesh.SetNextVertex(Vertex(previous.x, height, bottom));
                mesh.SetNextIndex(v);
                mesh.SetNextIndex((ushort)(v + 1));
                mesh.SetNextIndex((ushort)(v + 2));
                mesh.SetNextIndex(v);
                mesh.SetNextIndex((ushort)(v + 2));
                mesh.SetNextIndex((ushort)(v + 3));
                previous = point;
                previousIndex = index;
            }
        }

        private void Stroke(Painter2D painter, int step, float width, float height, double min, double max, Color color, float lineWidth)
        {
            painter.strokeColor = color;
            painter.lineWidth = lineWidth;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.MoveTo(Point(0, width, height, min, max));
            for (int i = step; ; i += step)
            {
                int index = Math.Min(_values.Count - 1, i);
                painter.LineTo(Point(index, width, height, min, max));
                if (index == _values.Count - 1)
                {
                    break;
                }
            }

            painter.Stroke();
        }

        private Vector2 Point(int index, float width, float height, double min, double max)
        {
            var point = StatsCharts.PointAt(_values, index, 0f, 0f, width, height, min, max);
            return new Vector2(point.X, point.Y);
        }

        private static Vertex Vertex(float x, float y, Color32 tint) =>
            new Vertex { position = new Vector3(x, y, UnityEngine.UIElements.Vertex.nearZ), tint = tint };

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        private static void FillRect(Painter2D painter, float x, float y, float w, float h, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x + w, y));
            painter.LineTo(new Vector2(x + w, y + h));
            painter.LineTo(new Vector2(x, y + h));
            painter.ClosePath();
            painter.Fill();
        }
    }
}
