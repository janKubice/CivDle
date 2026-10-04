using System.Globalization;
using System.Text;
using CivDle.Rendering.Sprites;

namespace CivDle.Capture;

/// <summary>
/// Otisky všech procedurálních spritů (<c>--dump-sprites &lt;soubor&gt;</c>).
///
/// <para>K čemu: kresba se přenáší do Unity (<c>src/CivDle.Art</c>) a má dát
/// bit po bitu stejný obrázek. Tenhle výpis je reference — test v
/// <c>CivDle.Art.Tests</c> porovná své otisky s ním. Formát řádku:
/// <c>id &lt;TAB&gt; šířka×výška &lt;TAB&gt; otisk &lt;TAB&gt; plochý &lt;TAB&gt; okna</c>,
/// otisk je FNV-1a 64 nad RGBA po řádcích (stejně jako
/// <c>SpriteImage.Fingerprint</c>).</para>
/// </summary>
internal sealed class SpriteDump
{
    private readonly Dictionary<string, string> _lines = new(StringComparer.Ordinal);

    /// <summary>Zapíše otisk jednoho spritu (pozdější přepíše dřívější se stejným ID).</summary>
    public void Record(string id, PixelCanvas canvas)
    {
        ulong hash = 14695981039346656037UL;
        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                var pixel = canvas.At(x, y);
                hash = (hash ^ pixel.R) * 1099511628211UL;
                hash = (hash ^ pixel.G) * 1099511628211UL;
                hash = (hash ^ pixel.B) * 1099511628211UL;
                hash = (hash ^ pixel.A) * 1099511628211UL;
            }
        }

        _lines[id] = string.Create(
            CultureInfo.InvariantCulture,
            $"{id}\t{canvas.Width}x{canvas.Height}\t{hash:x16}\t{(canvas.IsFlat ? 1 : 0)}\t{canvas.Windows.Count}");
    }

    /// <summary>Uloží výpis seřazený podle ID (stabilní diff v gitu).</summary>
    public void Write(string path)
    {
        var text = new StringBuilder();
        foreach (var line in _lines.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value))
        {
            text.Append(line).Append('\n');
        }

        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"otisky spritů: {_lines.Count} → {path}");
    }
}
