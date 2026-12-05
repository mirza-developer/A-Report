using AReport.Model;

namespace AReport.Barcodes;

/// <summary>The one place that turns a symbology and a text into modules. The layout engine and the designer canvas both use it.</summary>
public static class BarcodeEncoder
{
    /// <summary>One-dimensional barcodes are drawn as bars with the text below; the others as a square of modules.</summary>
    public static bool IsLinear(BarcodeSymbology symbology) => symbology is not (BarcodeSymbology.QrCode or BarcodeSymbology.DataMatrix);

    /// <summary>Throws <see cref="ArgumentException"/> when the text cannot be encoded in the symbology.</summary>
    public static BarcodeMatrix Encode(BarcodeSymbology symbology, string content, string? errorCorrection = null) => symbology switch
    {
        BarcodeSymbology.QrCode => QrEncoder.Encode(content, Enum.TryParse<QrEccLevel>(errorCorrection, true, out var level) ? level : QrEccLevel.Medium),
        BarcodeSymbology.DataMatrix => DataMatrixEncoder.Encode(content),
        BarcodeSymbology.Code39 => Code39Encoder.Encode(content),
        BarcodeSymbology.Ean13 or BarcodeSymbology.Ean8 or BarcodeSymbology.UpcA => EanUpcEncoder.Encode(symbology, content),
        BarcodeSymbology.Itf => ItfEncoder.Encode(content),
        _ => Code128Encoder.Encode(content),
    };

    /// <summary>The text printed under a linear barcode: what is actually encoded (EAN/UPC with the check digit, ITF padded to pairs).</summary>
    public static string HumanReadable(BarcodeSymbology symbology, string content) => symbology switch
    {
        BarcodeSymbology.Ean13 or BarcodeSymbology.Ean8 or BarcodeSymbology.UpcA => EanUpcEncoder.Normalize(symbology, content),
        BarcodeSymbology.Itf => ItfEncoder.Normalize(content),
        BarcodeSymbology.Code39 => content.ToUpperInvariant(),
        _ => content,
    };

    /// <summary>Quiet zone (empty modules on each side) that scanners need for the symbology.</summary>
    public static double DefaultQuietZoneModules(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.QrCode => 1,
        BarcodeSymbology.DataMatrix => 1,
        BarcodeSymbology.Ean13 or BarcodeSymbology.Ean8 or BarcodeSymbology.UpcA => 9,
        _ => 10,
    };

    public static string DisplayName(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.QrCode => "QR code",
        BarcodeSymbology.DataMatrix => "Data Matrix",
        BarcodeSymbology.Code128 => "Code 128",
        BarcodeSymbology.Code39 => "Code 39",
        BarcodeSymbology.Ean13 => "EAN-13",
        BarcodeSymbology.Ean8 => "EAN-8",
        BarcodeSymbology.UpcA => "UPC-A",
        BarcodeSymbology.Itf => "ITF",
        _ => symbology.ToString(),
    };
}
