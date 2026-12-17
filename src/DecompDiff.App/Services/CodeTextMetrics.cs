using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

namespace DecompDiff.App.Services;

internal static class CodeTextMetrics
{
    private static readonly FontFamily CodeFont = new("Cascadia Mono, Consolas");
    private static readonly Typeface CodeTypeface = new(CodeFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public static double LineHeight(double fontSize, double pixelsPerDip)
    {
        var formatted = Create("Mg", fontSize, pixelsPerDip);
        return Math.Max(fontSize + 1, Math.Ceiling(formatted.Height));
    }

    public static double Width(string text, double fontSize, double pixelsPerDip)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var formatted = Create(text, fontSize, pixelsPerDip);
        return formatted.WidthIncludingTrailingWhitespace;
    }

    public static double Height(string text, double fontSize, double maxWidth, double pixelsPerDip)
    {
        var sample = string.IsNullOrEmpty(text) ? " " : WithSoftBreaks(text);
        var formatted = Create(sample, fontSize, pixelsPerDip);
        formatted.MaxTextWidth = Math.Max(40, maxWidth);
        return formatted.Height;
    }

    public static int ColumnAt(string text, double x, double y, double fontSize, double pixelsPerDip, bool wrap, double maxWidth)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        if (x < 0)
        {
            x = 0;
        }

        if (y < 0)
        {
            y = 0;
        }

        var display = wrap ? WithSoftBreaks(text) : text;
        var width = wrap ? Math.Max(40, maxWidth) : 100000;
        var source = new CodeTextSource(display, fontSize, pixelsPerDip);
        using var formatter = TextFormatter.Create(TextFormattingMode.Display);
        var properties = new GenericTextParagraphProperties(fontSize, pixelsPerDip);
        var index = 0;
        var top = 0d;
        TextLine? line = null;
        try
        {
            while (index < display.Length)
            {
                line?.Dispose();
                line = formatter.FormatLine(source, index, width, properties, null);
                if (line.Length <= 0)
                {
                    break;
                }

                if (y < top + line.Height || index + line.Length >= display.Length)
                {
                    var hit = line.GetCharacterHitFromDistance(x);
                    var caret = hit.FirstCharacterIndex + hit.TrailingLength;
                    line.Dispose();
                    return wrap ? SourceCaret(text, caret) : Math.Clamp(caret, 0, text.Length);
                }

                index += line.Length;
                top += line.Height;
            }
        }
        finally
        {
            line?.Dispose();
        }

        return text.Length;
    }

    public static string WithSoftBreaks(string text)
    {
        if (text.Length == 0)
        {
            return text;
        }

        var builder = new System.Text.StringBuilder(text.Length * 2);
        foreach (var character in text)
        {
            builder.Append(character);
            if (!char.IsWhiteSpace(character))
            {
                builder.Append('\u200B');
            }
        }

        return builder.ToString();
    }

    private static int SourceCaret(string text, int displayCaret)
    {
        var display = 0;
        var source = 0;
        foreach (var character in text)
        {
            if (display >= displayCaret)
            {
                return source;
            }

            display++;
            source++;
            if (!char.IsWhiteSpace(character))
            {
                if (display >= displayCaret)
                {
                    return source;
                }

                display++;
            }
        }

        return source;
    }

    private static FormattedText Create(string text, double fontSize, double pixelsPerDip) =>
        new(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            CodeTypeface,
            fontSize,
            Brushes.Black,
            pixelsPerDip <= 0 ? 1 : pixelsPerDip);

    private sealed class CodeTextSource : TextSource
    {
        private readonly string _text;
        private readonly CodeRunProperties _properties;

        public CodeTextSource(string text, double fontSize, double pixelsPerDip)
        {
            _text = text;
            _properties = new CodeRunProperties(fontSize, pixelsPerDip);
        }

        public override TextRun GetTextRun(int textSourceCharacterIndex)
        {
            if (textSourceCharacterIndex >= _text.Length)
            {
                return new TextEndOfParagraph(1);
            }

            return new TextCharacters(
                _text,
                textSourceCharacterIndex,
                _text.Length - textSourceCharacterIndex,
                _properties);
        }

        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int textSourceCharacterIndex)
        {
            var length = Math.Clamp(textSourceCharacterIndex, 0, _text.Length);
            return new TextSpan<CultureSpecificCharacterBufferRange>(
                length,
                new CultureSpecificCharacterBufferRange(
                    CultureInfo.CurrentUICulture,
                    new CharacterBufferRange(_text, 0, length)));
        }

        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int textSourceCharacterIndex) =>
            textSourceCharacterIndex;
    }

    private sealed class CodeRunProperties : TextRunProperties
    {
        public CodeRunProperties(double fontSize, double pixelsPerDip)
        {
            FontRenderingEmSize = fontSize;
            FontHintingEmSize = fontSize;
            if (pixelsPerDip > 0)
            {
                PixelsPerDip = pixelsPerDip;
            }
        }

        public override Typeface Typeface => CodeTypeface;

        public override double FontRenderingEmSize { get; }

        public override double FontHintingEmSize { get; }

        public override TextDecorationCollection? TextDecorations => null;

        public override Brush ForegroundBrush => Brushes.Black;

        public override Brush? BackgroundBrush => null;

        public override CultureInfo CultureInfo => CultureInfo.CurrentUICulture;

        public override TextEffectCollection? TextEffects => null;

        public override BaselineAlignment BaselineAlignment => BaselineAlignment.Baseline;
    }

    private sealed class GenericTextParagraphProperties : TextParagraphProperties
    {
        public GenericTextParagraphProperties(double fontSize, double pixelsPerDip)
        {
            DefaultTextRunProperties = new CodeRunProperties(fontSize, pixelsPerDip);
        }

        public override FlowDirection FlowDirection => FlowDirection.LeftToRight;

        public override TextAlignment TextAlignment => TextAlignment.Left;

        public override double LineHeight => 0;

        public override bool FirstLineInParagraph => false;

        public override TextRunProperties DefaultTextRunProperties { get; }

        public override TextWrapping TextWrapping => TextWrapping.Wrap;

        public override TextMarkerProperties? TextMarkerProperties => null;

        public override double Indent => 0;
    }
}
