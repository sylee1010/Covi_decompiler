using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using DecompDiff.App.Services;
using DecompDiff.Core.Services;

namespace DecompDiff.App.Views;

public partial class DiffCodeRow : UserControl
{
    public static readonly DependencyProperty LineTextProperty = DependencyProperty.Register(
        nameof(LineText),
        typeof(string),
        typeof(DiffCodeRow),
        new PropertyMetadata(""));

    public static readonly DependencyProperty LayoutWidthProperty = DependencyProperty.Register(
        nameof(LayoutWidth),
        typeof(double),
        typeof(DiffCodeRow),
        new FrameworkPropertyMetadata(480d));

    public static readonly DependencyProperty WrapLinesProperty = DependencyProperty.Register(
        nameof(WrapLines),
        typeof(bool),
        typeof(DiffCodeRow),
        new FrameworkPropertyMetadata(false, OnDisplayTextChanged));

    public static readonly DependencyProperty CodeTextProperty = DependencyProperty.Register(
        nameof(CodeText),
        typeof(string),
        typeof(DiffCodeRow),
        new PropertyMetadata("", OnDisplayTextChanged));

    public static readonly DependencyProperty IsCSharpProperty = DependencyProperty.Register(
        nameof(IsCSharp),
        typeof(bool),
        typeof(DiffCodeRow),
        new PropertyMetadata(false, OnDisplayTextChanged));

    public static readonly DependencyProperty InBlockCommentProperty = DependencyProperty.Register(
        nameof(InBlockComment),
        typeof(bool),
        typeof(DiffCodeRow),
        new PropertyMetadata(false, OnDisplayTextChanged));

    public static readonly DependencyProperty SelectionStartProperty = DependencyProperty.Register(
        nameof(SelectionStart),
        typeof(int),
        typeof(DiffCodeRow),
        new PropertyMetadata(-1, OnDisplayTextChanged));

    public static readonly DependencyProperty SelectionLengthProperty = DependencyProperty.Register(
        nameof(SelectionLength),
        typeof(int),
        typeof(DiffCodeRow),
        new PropertyMetadata(0, OnDisplayTextChanged));

    public static readonly DependencyProperty FindCountProperty = DependencyProperty.Register(
        nameof(FindCount),
        typeof(int),
        typeof(DiffCodeRow),
        new PropertyMetadata(0, OnFindCountChanged));

    private static readonly SolidColorBrush FindDotBrush = CreateFindDotBrush();

    public DiffCodeRow()
    {
        InitializeComponent();
        UpdateCodeText();
    }

    public string LineText
    {
        get => (string)GetValue(LineTextProperty);
        set => SetValue(LineTextProperty, value);
    }

    public string CodeText
    {
        get => (string)GetValue(CodeTextProperty);
        set => SetValue(CodeTextProperty, value);
    }

    public double LayoutWidth
    {
        get => (double)GetValue(LayoutWidthProperty);
        set => SetValue(LayoutWidthProperty, value);
    }

    public bool WrapLines
    {
        get => (bool)GetValue(WrapLinesProperty);
        set => SetValue(WrapLinesProperty, value);
    }

    public bool IsCSharp
    {
        get => (bool)GetValue(IsCSharpProperty);
        set => SetValue(IsCSharpProperty, value);
    }

    public bool InBlockComment
    {
        get => (bool)GetValue(InBlockCommentProperty);
        set => SetValue(InBlockCommentProperty, value);
    }

    public int SelectionStart
    {
        get => (int)GetValue(SelectionStartProperty);
        set => SetValue(SelectionStartProperty, value);
    }

    public int SelectionLength
    {
        get => (int)GetValue(SelectionLengthProperty);
        set => SetValue(SelectionLengthProperty, value);
    }

    public int FindCount
    {
        get => (int)GetValue(FindCountProperty);
        set => SetValue(FindCountProperty, value);
    }

    public TextBlock? CodeHost => CodeBlock;

    private static void OnFindCountChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is DiffCodeRow row)
        {
            row.DrawFindDots((int)args.NewValue);
        }
    }

    private void DrawFindDots(int count)
    {
        FindDots.Children.Clear();
        var dots = Math.Min(Math.Max(count, 0), 8);
        for (var index = 0; index < dots; index++)
        {
            FindDots.Children.Add(new Ellipse
            {
                Width = 7,
                Height = 7,
                Margin = new Thickness(1, 0, 1, 0),
                Fill = FindDotBrush,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
    }

    private static SolidColorBrush CreateFindDotBrush()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xD1, 0x24, 0x2F));
        brush.Freeze();
        return brush;
    }

    public bool IsCodeSource(DependencyObject source)
    {
        var node = source;
        while (node is not null)
        {
            if (ReferenceEquals(node, CodeBlock))
            {
                return true;
            }

            if (node is DiffCodeRow)
            {
                return false;
            }

            node = ElementTree.Parent(node);
        }

        return false;
    }

    public int ColumnAt(Point pointInCode)
    {
        var size = CodeBlock?.FontSize > 0 ? CodeBlock.FontSize : 13;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var width = CodeBlock?.ActualWidth > 1 ? CodeBlock.ActualWidth : LayoutWidth;
        return CodeTextMetrics.ColumnAt(CodeText ?? "", pointInCode.X, pointInCode.Y, size, dpi, WrapLines, width);
    }

    private static void OnDisplayTextChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is DiffCodeRow row)
        {
            row.UpdateCodeText();
        }
    }

    private void UpdateCodeText()
    {
        if (CodeBlock is null)
        {
            return;
        }

        CodeBlock.Inlines.Clear();
        var text = CodeText ?? "";
        if (text.Length == 0)
        {
            return;
        }

        var offset = 0;
        foreach (var token in CodeSyntax.Tokenize(text, IsCSharp, InBlockComment, out _))
        {
            AddToken(token.Text, token.Kind, offset);
            offset += token.Text.Length;
        }
    }

    private void AddToken(string text, CodeTokenKind kind, int offset)
    {
        var selectionStart = SelectionStart;
        var selectionEnd = SelectionStart + Math.Max(0, SelectionLength);
        var tokenEnd = offset + text.Length;
        if (selectionStart < 0 || SelectionLength <= 0 || selectionEnd <= offset || selectionStart >= tokenEnd)
        {
            AddRun(text, kind, selected: false);
            return;
        }

        var localStart = Math.Max(0, selectionStart - offset);
        var localEnd = Math.Min(text.Length, selectionEnd - offset);
        if (localStart > 0)
        {
            AddRun(text[..localStart], kind, selected: false);
        }

        if (localEnd > localStart)
        {
            AddRun(text[localStart..localEnd], kind, selected: true);
        }

        if (localEnd < text.Length)
        {
            AddRun(text[localEnd..], kind, selected: false);
        }
    }

    private void AddRun(string text, CodeTokenKind kind, bool selected)
    {
        if (text.Length == 0)
        {
            return;
        }

        var shown = WrapLines ? CodeTextMetrics.WithSoftBreaks(text) : text;
        var run = new Run(shown) { Foreground = Brush(kind) };
        if (selected)
        {
            run.Background = SelectionBrush;
        }

        CodeBlock.Inlines.Add(run);
    }

    private static Brush Brush(CodeTokenKind kind) => kind switch
    {
        CodeTokenKind.Keyword => KeywordBrush,
        CodeTokenKind.ControlKeyword => ControlBrush,
        CodeTokenKind.String => StringBrush,
        CodeTokenKind.Comment => CommentBrush,
        CodeTokenKind.DocComment => DocCommentBrush,
        CodeTokenKind.Number => NumberBrush,
        CodeTokenKind.Method => MethodBrush,
        CodeTokenKind.Type => TypeBrush,
        CodeTokenKind.Identifier => IdentifierBrush,
        _ => TextBrush
    };

    private static readonly Brush KeywordBrush = Freeze(Color.FromRgb(0x00, 0x00, 0xFF));
    private static readonly Brush ControlBrush = Freeze(Color.FromRgb(0x8F, 0x08, 0xC4));
    private static readonly Brush StringBrush = Freeze(Color.FromRgb(0xA3, 0x15, 0x15));
    private static readonly Brush CommentBrush = Freeze(Color.FromRgb(0x00, 0x80, 0x00));
    private static readonly Brush DocCommentBrush = Freeze(Color.FromRgb(0x60, 0x8B, 0x4E));
    private static readonly Brush NumberBrush = Freeze(Color.FromRgb(0x09, 0x86, 0x58));
    private static readonly Brush MethodBrush = Freeze(Color.FromRgb(0x79, 0x5E, 0x26));
    private static readonly Brush TypeBrush = Freeze(Color.FromRgb(0x2B, 0x91, 0xAF));
    private static readonly Brush IdentifierBrush = Freeze(Color.FromRgb(0x00, 0x10, 0x80));
    private static readonly Brush TextBrush = Freeze(Color.FromRgb(0x00, 0x00, 0x00));
    private static readonly Brush SelectionBrush = Freeze(Color.FromRgb(0xAD, 0xD6, 0xFF));

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
