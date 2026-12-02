using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace WarehouseInventory.Desktop.Controls;

public class BarcodeControl : FrameworkElement
{
    private static readonly string[] CodeL =
    [
        "0001101", "0011001", "0010011", "0111101", "0100011",
        "0110001", "0101111", "0111011", "0110111", "0001011"
    ];

    private static readonly string[] CodeG =
    [
        "0100111", "0110011", "0011011", "0100001", "0011101",
        "0111001", "0000101", "0010001", "0001001", "0010111"
    ];

    private static readonly string[] CodeR =
    [
        "1110010", "1100110", "1101100", "1000010", "1011100",
        "1001110", "1010000", "1000100", "1001000", "1110100"
    ];

    private static readonly string[] Parity =
    [
        "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG",
        "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"
    ];

    public static readonly DependencyProperty CodeProperty = DependencyProperty.Register(
        nameof(Code), typeof(string), typeof(BarcodeControl),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(BarcodeControl),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Code
    {
        get => (string)GetValue(CodeProperty);
        set => SetValue(CodeProperty, value);
    }

    public Brush BarBrush
    {
        get => (Brush)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        var code = Code;
        if (code.Length != 13 || !code.All(char.IsDigit))
        {
            return;
        }

        var pattern = Encode(code);
        var unit = ActualWidth / (pattern.Length + 4);
        var height = ActualHeight - 16;
        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] != '1')
            {
                continue;
            }

            var guard = i < 3 || (i >= 45 && i < 50) || i >= 92;
            context.DrawRectangle(BarBrush, null, new Rect((i + 2) * unit, 0, unit, guard ? height + 8 : height));
        }

        var typeface = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        DrawDigits(context, code[..1], 0, unit, typeface, dpi);
        DrawDigits(context, code[1..7], 3, unit, typeface, dpi);
        DrawDigits(context, code[7..], 50, unit, typeface, dpi);
    }

    private void DrawDigits(DrawingContext context, string digits, int startBar, double unit, Typeface typeface, double dpi)
    {
        var width = digits.Length == 1 ? 3 * unit : digits.Length * 7 * unit;
        var text = new FormattedText(string.Join(" ", digits.Select(x => x.ToString())),
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, BarBrush, dpi);
        var left = digits.Length == 1 ? 0 : (startBar + 2) * unit + (width - text.Width) / 2;
        context.DrawText(text, new Point(left, ActualHeight - 14));
    }

    private static string Encode(string code)
    {
        var parity = Parity[code[0] - '0'];
        var result = new System.Text.StringBuilder("101");
        for (var i = 0; i < 6; i++)
        {
            var digit = code[i + 1] - '0';
            result.Append(parity[i] == 'L' ? CodeL[digit] : CodeG[digit]);
        }

        result.Append("01010");
        for (var i = 7; i < 13; i++)
        {
            result.Append(CodeR[code[i] - '0']);
        }

        result.Append("101");
        return result.ToString();
    }
}
