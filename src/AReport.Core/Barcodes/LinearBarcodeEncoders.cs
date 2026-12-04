using System.Text;
using AReport.Model;

namespace AReport.Barcodes;

/// <summary>Builds the one-row <see cref="BarcodeMatrix"/> of a linear barcode from alternating bar and space widths (in modules).</summary>
internal static class LinearMatrix
{
    /// <summary>Widths start with a bar: bar, space, bar, space ... Wide elements are 3 modules (Code 39, ITF), narrow ones 1.</summary>
    public static BarcodeMatrix FromWidths(IReadOnlyList<int> widths)
    {
        int total = widths.Sum();
        var matrix = new BarcodeMatrix(total, 1);
        int column = 0;
        bool bar = true;
        foreach (int width in widths)
        {
            for (int i = 0; i < width; i++) matrix[column++, 0] = bar;
            bar = !bar;
        }
        return matrix;
    }

    /// <summary>A string of 0 and 1 modules (1 = bar), as used by the EAN/UPC tables.</summary>
    public static BarcodeMatrix FromModules(string modules)
    {
        var matrix = new BarcodeMatrix(modules.Length, 1);
        for (int i = 0; i < modules.Length; i++) matrix[i, 0] = modules[i] == '1';
        return matrix;
    }
}

/// <summary>Code 39: digits, capital letters and <c>- . space $ / + %</c>. No check digit.</summary>
public static class Code39Encoder
{
    // n = narrow, w = wide; nine elements per character, bar first: bar space bar space bar space bar space bar.
    private static readonly Dictionary<char, string> Patterns = new()
    {
        ['0'] = "nnnwwnwnn", ['1'] = "wnnwnnnnw", ['2'] = "nnwwnnnnw", ['3'] = "wnwwnnnnn", ['4'] = "nnnwwnnnw",
        ['5'] = "wnnwwnnnn", ['6'] = "nnwwwnnnn", ['7'] = "nnnwnnwnw", ['8'] = "wnnwnnwnn", ['9'] = "nnwwnnwnn",
        ['A'] = "wnnnnwnnw", ['B'] = "nnwnnwnnw", ['C'] = "wnwnnwnnn", ['D'] = "nnnnwwnnw", ['E'] = "wnnnwwnnn",
        ['F'] = "nnwnwwnnn", ['G'] = "nnnnnwwnw", ['H'] = "wnnnnwwnn", ['I'] = "nnwnnwwnn", ['J'] = "nnnnwwwnn",
        ['K'] = "wnnnnnnww", ['L'] = "nnwnnnnww", ['M'] = "wnwnnnnwn", ['N'] = "nnnnwnnww", ['O'] = "wnnnwnnwn",
        ['P'] = "nnwnwnnwn", ['Q'] = "nnnnnnwww", ['R'] = "wnnnnnwwn", ['S'] = "nnwnnnwwn", ['T'] = "nnnnwnwwn",
        ['U'] = "wwnnnnnnw", ['V'] = "nwwnnnnnw", ['W'] = "wwwnnnnnn", ['X'] = "nwnnwnnnw", ['Y'] = "wwnnwnnnn",
        ['Z'] = "nwwnwnnnn", ['-'] = "nwnnnnwnw", ['.'] = "wwnnnnwnn", [' '] = "nwwnnnwnn", ['*'] = "nwnnwnwnn",
        ['$'] = "nwnwnwnnn", ['/'] = "nwnwnnnwn", ['+'] = "nwnnnwnwn", ['%'] = "nnnwnwnwn",
    };

    public static IReadOnlyDictionary<char, string> Table => Patterns;

    public static BarcodeMatrix Encode(string text)
    {
        if (string.IsNullOrEmpty(text)) throw new ArgumentException("A barcode needs some text.", nameof(text));

        // Lower case is folded to upper case; the start/stop character is added here, never typed.
        var content = text.ToUpperInvariant();
        foreach (var c in content)
            if (c == '*' || !Patterns.ContainsKey(c))
                throw new ArgumentException($"Code 39 supports 0-9, A-Z and - . space $ / + % (found '{c}').", nameof(text));

        var widths = new List<int>();
        foreach (var c in "*" + content + "*")
        {
            foreach (var element in Patterns[c]) widths.Add(element == 'w' ? 3 : 1);
            widths.Add(1);   // narrow gap between characters, also after the last one is harmless but is trimmed below
        }
        widths.RemoveAt(widths.Count - 1);
        return LinearMatrix.FromWidths(widths);
    }
}

/// <summary>Interleaved 2 of 5 (ITF): an even number of digits, pairs interleaved. 13 digits get the GS1 check digit (ITF-14).</summary>
public static class ItfEncoder
{
    private static readonly string[] Digits = ["nnwwn", "wnnnw", "nwnnw", "wwnnn", "nnwnw", "wnwnn", "nwwnn", "nnnww", "wnnwn", "nwnwn"];

    public static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text)) throw new ArgumentException("A barcode needs some text.", nameof(text));
        foreach (var c in text)
            if (!char.IsAsciiDigit(c)) throw new ArgumentException($"Interleaved 2 of 5 supports digits only (found '{c}').", nameof(text));

        if (text.Length == 13) return text + Gs1Check.Digit(text);   // ITF-14
        return text.Length % 2 == 0 ? text : "0" + text;
    }

    public static BarcodeMatrix Encode(string text)
    {
        var digits = Normalize(text);
        var widths = new List<int> { 1, 1, 1, 1 };   // start: bar space bar space, all narrow
        for (int i = 0; i < digits.Length; i += 2)
        {
            var bars = Digits[digits[i] - '0'];
            var spaces = Digits[digits[i + 1] - '0'];
            for (int k = 0; k < 5; k++)
            {
                widths.Add(bars[k] == 'w' ? 3 : 1);
                widths.Add(spaces[k] == 'w' ? 3 : 1);
            }
        }
        widths.AddRange([3, 1, 1]);                  // stop: wide bar, narrow space, narrow bar
        return LinearMatrix.FromWidths(widths);
    }
}

internal static class Gs1Check
{
    /// <summary>The GS1 mod-10 check digit for the digits that precede it (rightmost digit weighs 3).</summary>
    public static char Digit(string digitsWithoutCheck)
    {
        int sum = 0;
        for (int i = 0; i < digitsWithoutCheck.Length; i++)
        {
            int digit = digitsWithoutCheck[digitsWithoutCheck.Length - 1 - i] - '0';
            sum += i % 2 == 0 ? digit * 3 : digit;
        }
        return (char)('0' + (10 - sum % 10) % 10);
    }
}

/// <summary>EAN-13, EAN-8 and UPC-A. Give the digits without the check digit and it is added; give it and it is verified.</summary>
public static class EanUpcEncoder
{
    private static readonly string[] L = ["0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011"];
    private static readonly string[] G = ["0100111", "0110011", "0011011", "0100001", "0011101", "0111001", "0000101", "0010001", "0001001", "0010111"];
    private static readonly string[] R = ["1110010", "1100110", "1101100", "1000010", "1011100", "1001110", "1010000", "1000100", "1001000", "1110100"];
    private static readonly string[] Parity = ["LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"];

    public static IReadOnlyList<string> LeftOdd => L;
    public static IReadOnlyList<string> LeftEven => G;
    public static IReadOnlyList<string> Right => R;
    public static IReadOnlyList<string> FirstDigitParity => Parity;

    /// <summary>The digits as printed: 13, 8 or 12 digits including the check digit. Throws <see cref="ArgumentException"/> for bad input.</summary>
    public static string Normalize(BarcodeSymbology symbology, string text)
    {
        int length = symbology switch
        {
            BarcodeSymbology.Ean13 => 13,
            BarcodeSymbology.Ean8 => 8,
            BarcodeSymbology.UpcA => 12,
            _ => throw new ArgumentOutOfRangeException(nameof(symbology)),
        };
        string name = symbology switch { BarcodeSymbology.Ean13 => "EAN-13", BarcodeSymbology.Ean8 => "EAN-8", _ => "UPC-A" };

        if (string.IsNullOrEmpty(text)) throw new ArgumentException("A barcode needs some text.", nameof(text));
        foreach (var c in text)
            if (!char.IsAsciiDigit(c)) throw new ArgumentException($"{name} supports digits only (found '{c}').", nameof(text));

        if (text.Length == length - 1) return text + Gs1Check.Digit(text);
        if (text.Length == length)
        {
            char expected = Gs1Check.Digit(text[..^1]);
            if (text[^1] != expected)
                throw new ArgumentException($"The {name} check digit should be {expected}, not {text[^1]}.", nameof(text));
            return text;
        }
        throw new ArgumentException($"{name} needs {length - 1} digits (the check digit is added) or {length} digits.", nameof(text));
    }

    public static BarcodeMatrix Encode(BarcodeSymbology symbology, string text)
    {
        var digits = Normalize(symbology, text);
        var modules = new StringBuilder("101");

        if (symbology == BarcodeSymbology.Ean8)
        {
            for (int i = 0; i < 4; i++) modules.Append(L[digits[i] - '0']);
            modules.Append("01010");
            for (int i = 4; i < 8; i++) modules.Append(R[digits[i] - '0']);
        }
        else
        {
            // UPC-A is EAN-13 with a leading zero: the bars are identical.
            if (symbology == BarcodeSymbology.UpcA) digits = "0" + digits;
            var parity = Parity[digits[0] - '0'];
            for (int i = 0; i < 6; i++)
                modules.Append((parity[i] == 'L' ? L : G)[digits[i + 1] - '0']);
            modules.Append("01010");
            for (int i = 7; i < 13; i++) modules.Append(R[digits[i] - '0']);
        }

        modules.Append("101");
        return LinearMatrix.FromModules(modules.ToString());
    }
}
