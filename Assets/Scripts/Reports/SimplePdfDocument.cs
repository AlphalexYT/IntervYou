using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

/// <summary>
/// Minimal PDF 1.4 writer (no external dependency): A4 pages, the standard Helvetica and Helvetica-Bold fonts
/// with WinAnsi encoding (French accents supported), text, lines and filled rectangles. Coordinates are in points
/// from the top-left corner of the page.
/// </summary>
public sealed class SimplePdfDocument
{
    public const float PageWidth = 595.28f;
    public const float PageHeight = 841.89f;

    private readonly List<StringBuilder> pages = new List<StringBuilder>();
    private StringBuilder current;

    public int PageCount => pages.Count;

    public void NewPage()
    {
        current = new StringBuilder();
        pages.Add(current);
    }

    // Selects an existing page for further drawing (used to add "Page n / N" once the page count is known).
    public void SelectPage(int index)
    {
        current = pages[index];
    }

    public void Text(float x, float top, string text, float size, bool bold, float r = 0f, float g = 0f, float b = 0f)
    {
        if (string.IsNullOrEmpty(text))
            return;
        text = Printable(text);
        EnsurePage();
        float baseline = PageHeight - top - size * 0.8f;
        current.Append(Fmt(r)).Append(' ').Append(Fmt(g)).Append(' ').Append(Fmt(b)).Append(" rg\n");
        current.Append("BT /").Append(bold ? "F2" : "F1").Append(' ').Append(Fmt(size)).Append(" Tf ")
            .Append(Fmt(x)).Append(' ').Append(Fmt(baseline)).Append(" Td (").Append(Escape(text)).Append(") Tj ET\n");
    }

    public void FillRect(float x, float top, float width, float height, float r, float g, float b)
    {
        EnsurePage();
        current.Append(Fmt(r)).Append(' ').Append(Fmt(g)).Append(' ').Append(Fmt(b)).Append(" rg ")
            .Append(Fmt(x)).Append(' ').Append(Fmt(PageHeight - top - height)).Append(' ')
            .Append(Fmt(width)).Append(' ').Append(Fmt(height)).Append(" re f\n");
    }

    public void StrokeRect(float x, float top, float width, float height, float r, float g, float b, float lineWidth = 0.6f)
    {
        EnsurePage();
        current.Append(Fmt(lineWidth)).Append(" w ").Append(Fmt(r)).Append(' ').Append(Fmt(g)).Append(' ').Append(Fmt(b)).Append(" RG ")
            .Append(Fmt(x)).Append(' ').Append(Fmt(PageHeight - top - height)).Append(' ')
            .Append(Fmt(width)).Append(' ').Append(Fmt(height)).Append(" re S\n");
    }

    public void Line(float x1, float top1, float x2, float top2, float r, float g, float b, float lineWidth = 0.6f)
    {
        EnsurePage();
        current.Append(Fmt(lineWidth)).Append(" w ").Append(Fmt(r)).Append(' ').Append(Fmt(g)).Append(' ').Append(Fmt(b)).Append(" RG ")
            .Append(Fmt(x1)).Append(' ').Append(Fmt(PageHeight - top1)).Append(" m ")
            .Append(Fmt(x2)).Append(' ').Append(Fmt(PageHeight - top2)).Append(" l S\n");
    }

    // ---------------- Measuring and wrapping ----------------

    public static float MeasureWidth(string text, float size, bool bold)
    {
        if (string.IsNullOrEmpty(text))
            return 0f;
        int[] widths = bold ? HelveticaBoldWidths : HelveticaWidths;
        float units = 0f;
        foreach (char c in text)
        {
            char basic = BaseLetter(c);
            units += basic >= 32 && basic <= 126 ? widths[basic - 32] : 556;
        }
        return units * size / 1000f;
    }

    /// <summary>Splits text into lines that fit the width (explicit line breaks are kept; long words are cut).</summary>
    public static List<string> Wrap(string text, float width, float size, bool bold)
    {
        List<string> lines = new List<string>();
        if (string.IsNullOrEmpty(text))
            return lines;
        text = Printable(text);
        foreach (string paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            string line = string.Empty;
            foreach (string rawWord in paragraph.Split(' '))
            {
                string word = rawWord;
                string candidate = line.Length == 0 ? word : line + " " + word;
                if (MeasureWidth(candidate, size, bold) <= width)
                {
                    line = candidate;
                    continue;
                }
                if (line.Length > 0)
                    lines.Add(line);
                while (MeasureWidth(word, size, bold) > width && word.Length > 1)
                {
                    int cut = word.Length - 1;
                    while (cut > 1 && MeasureWidth(word.Substring(0, cut), size, bold) > width)
                        cut--;
                    lines.Add(word.Substring(0, cut));
                    word = word.Substring(cut);
                }
                line = word;
            }
            lines.Add(line);
        }
        return lines;
    }

    // ---------------- Output ----------------

    public byte[] ToBytes()
    {
        EnsurePage();
        List<string> objects = new List<string>();
        int pageCount = pages.Count;
        // 1 catalog, 2 pages, 3 Helvetica, 4 Helvetica-Bold, then (page, content) pairs.
        StringBuilder kids = new StringBuilder();
        for (int i = 0; i < pageCount; i++)
            kids.Append(5 + i * 2).Append(" 0 R ");
        objects.Add("<< /Type /Catalog /Pages 2 0 R >>");
        objects.Add("<< /Type /Pages /Kids [ " + kids + "] /Count " + pageCount + " >>");
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");

        List<byte[]> contents = new List<byte[]>();
        for (int i = 0; i < pageCount; i++)
        {
            byte[] content = ToWinAnsi(pages[i].ToString());
            contents.Add(content);
            objects.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + Fmt(PageWidth) + " " + Fmt(PageHeight) + "] " +
                        "/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents " + (6 + i * 2) + " 0 R >>");
            objects.Add(null); // content stream, written below
        }

        using (MemoryStream stream = new MemoryStream())
        {
            List<long> offsets = new List<long>();
            WriteAscii(stream, "%PDF-1.4\n%âãÏÓ\n");
            for (int i = 0; i < objects.Count; i++)
            {
                offsets.Add(stream.Position);
                WriteAscii(stream, (i + 1) + " 0 obj\n");
                if (objects[i] != null)
                {
                    WriteAscii(stream, objects[i] + "\n");
                }
                else
                {
                    byte[] content = contents[(i - 5) / 2];
                    WriteAscii(stream, "<< /Length " + content.Length + " >>\nstream\n");
                    stream.Write(content, 0, content.Length);
                    WriteAscii(stream, "\nendstream\n");
                }
                WriteAscii(stream, "endobj\n");
            }

            long xref = stream.Position;
            WriteAscii(stream, "xref\n0 " + (objects.Count + 1) + "\n0000000000 65535 f \n");
            foreach (long offset in offsets)
                WriteAscii(stream, offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            WriteAscii(stream, "trailer\n<< /Size " + (objects.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            return stream.ToArray();
        }
    }

    // ---------------- Helpers ----------------

    // Common symbols the standard fonts cannot draw are replaced by a readable equivalent instead of '?'.
    private static readonly Dictionary<char, string> Substitutes = new Dictionary<char, string>
    {
        { '→', "->" }, { '←', "<-" }, { '↔', "<->" }, { '⇒', "=>" },
        { '✓', "v" }, { '✔', "v" }, { '✗', "x" }, { '✘', "x" },
        { '≤', "<=" }, { '≥', ">=" }, { '≠', "!=" }, { '−', "-" },
        { '‐', "-" }, { '‑', "-" }, { ' ', " " }, { ' ', " " }, { ' ', " " }
    };

    private static string Printable(string text)
    {
        StringBuilder builder = null;
        for (int i = 0; i < text.Length; i++)
        {
            if (Substitutes.TryGetValue(text[i], out string replacement))
            {
                if (builder == null)
                    builder = new StringBuilder(text, 0, i, text.Length + 8);
                builder.Append(replacement);
            }
            else
            {
                builder?.Append(text[i]);
            }
        }
        return builder != null ? builder.ToString() : text;
    }

    private void EnsurePage()
    {
        if (current == null)
            NewPage();
    }

    private static string Fmt(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Escape(string text)
    {
        StringBuilder builder = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            if (c == '\\' || c == '(' || c == ')')
                builder.Append('\\');
            builder.Append(c == '\t' ? ' ' : c);
        }
        return builder.ToString();
    }

    private static void WriteAscii(Stream stream, string text)
    {
        byte[] bytes = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
            bytes[i] = (byte)text[i];
        stream.Write(bytes, 0, bytes.Length);
    }

    // Unicode -> Windows-1252 (WinAnsiEncoding). Characters outside the code page become '?'.
    private static byte[] ToWinAnsi(string text)
    {
        byte[] bytes = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x80 || (c >= 0xA0 && c <= 0xFF))
                bytes[i] = (byte)c;
            else if (SpecialWinAnsi.TryGetValue(c, out byte mapped))
                bytes[i] = mapped;
            else
                bytes[i] = (byte)'?';
        }
        return bytes;
    }

    private static readonly Dictionary<char, byte> SpecialWinAnsi = new Dictionary<char, byte>
    {
        { '€', 0x80 }, { '‚', 0x82 }, { 'ƒ', 0x83 }, { '„', 0x84 }, { '…', 0x85 },
        { '†', 0x86 }, { '‡', 0x87 }, { 'ˆ', 0x88 }, { '‰', 0x89 }, { 'Š', 0x8A },
        { '‹', 0x8B }, { 'Œ', 0x8C }, { 'Ž', 0x8E }, { '‘', 0x91 }, { '’', 0x92 },
        { '“', 0x93 }, { '”', 0x94 }, { '•', 0x95 }, { '–', 0x96 }, { '—', 0x97 },
        { '˜', 0x98 }, { '™', 0x99 }, { 'š', 0x9A }, { '›', 0x9B }, { 'œ', 0x9C },
        { 'ž', 0x9E }, { 'Ÿ', 0x9F }
    };

    // Width of accented Latin-1 letters approximated by their base letter.
    private static char BaseLetter(char c)
    {
        if (c < 0xC0)
            return c switch { '’' => '\'', '‘' => '\'', '“' => '"', '”' => '"', '–' => '-', '—' => 'M', '…' => '_', '•' => 'o', _ => c };
        string folded = c.ToString().Normalize(NormalizationForm.FormD);
        return folded.Length > 0 && folded[0] < 128 ? folded[0] : 'o';
    }

    // Standard Adobe font metrics (characters 32..126), in 1/1000 em.
    private static readonly int[] HelveticaWidths =
    {
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
    };

    private static readonly int[] HelveticaBoldWidths =
    {
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
        975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
        333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611,
        611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584
    };
}
