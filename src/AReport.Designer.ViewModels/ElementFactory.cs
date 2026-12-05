using AReport.Barcodes;
using AReport.Imaging;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Designer;

/// <summary>Creates and copies elements for the designer.</summary>
public static class ElementFactory
{
    public static readonly IReadOnlyList<string> Kinds =
    [
        "text", "rectangle", "line", "image", "table", "repeater",
        "barcode-qr", "barcode-datamatrix", "barcode-code128",
        .. Enum.GetValues<ShapeKind>().Select(k => "shape-" + k.ToString().ToLowerInvariant()),
    ];

    /// <summary>Kinds that flow over pages and can only live in the body.</summary>
    public static bool IsBodyOnly(string kind) => kind is "table" or "repeater";

    public static ReportElement Create(string kind, double x, double y) => kind switch
    {
        "text" => new TextElement { Name = "Text", Text = "Text", X = x, Y = y },
        "rectangle" => new RectangleElement { Name = "Rectangle", X = x, Y = y },
        "line" => new LineElement { Name = "Line", X = x, Y = y },
        "image" => new ImageElement { Name = "Image", X = x, Y = y },
        "table" => new TableElement
        {
            Name = "Table",
            X = x,
            Y = y,
            DataSource = "Items",
            Columns =
            [
                new TableColumn { Header = "Description", Binding = "Description", Weight = 3 },
                new TableColumn { Header = "Amount", Binding = "Amount", Weight = 1, Alignment = HAlign.Right, Format = "N2" },
            ],
        },
        "repeater" => DataBand(x, y),
        "barcode-qr" => new BarcodeElement { Name = "QR code", X = x, Y = y, Symbology = BarcodeSymbology.QrCode, Width = 25, Height = 25 },
        "barcode-datamatrix" => new BarcodeElement { Name = "Data Matrix", X = x, Y = y, Symbology = BarcodeSymbology.DataMatrix, Width = 25, Height = 25 },
        "barcode-code128" => new BarcodeElement { Name = "Code 128", X = x, Y = y, Symbology = BarcodeSymbology.Code128, Width = 60, Height = 18 },
        "barcode-code39" => Linear("Code 39", x, y, BarcodeSymbology.Code39, "ABC-123"),
        "barcode-ean13" => Linear("EAN-13", x, y, BarcodeSymbology.Ean13, "590123412345"),
        "barcode-ean8" => Linear("EAN-8", x, y, BarcodeSymbology.Ean8, "7351353", width: 45),
        "barcode-upca" => Linear("UPC-A", x, y, BarcodeSymbology.UpcA, "03600029145"),
        "barcode-itf" => Linear("ITF", x, y, BarcodeSymbology.Itf, "123456"),
        _ when kind.StartsWith("shape-", StringComparison.Ordinal) && Enum.TryParse<ShapeKind>(kind[6..], true, out var shape) =>
            new ShapeElement { Name = shape.ToString(), X = x, Y = y, Shape = shape, FillColor = null },
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown element kind."),
    };

    /// <summary>A one-dimensional barcode with sample content that encodes, so it draws at once and the quiet zone scanners need.</summary>
    private static BarcodeElement Linear(string name, double x, double y, BarcodeSymbology symbology, string content, double width = 60) => new()
    {
        Name = name, X = x, Y = y, Symbology = symbology, Content = content, Width = width, Height = 18,
        QuietZoneModules = BarcodeEncoder.DefaultQuietZoneModules(symbology),
    };

    private static RepeaterElement DataBand(double x, double y)
    {
        TextElement Cell(string text, double cx, double width, double height, bool header, HAlign align) => new()
        {
            Name = header ? "Header cell" : "Cell",
            Text = text, X = cx, Y = 0, Width = width, Height = height, Bold = header,
            HorizontalAlignment = align, VerticalAlignment = VAlign.Middle,
            Borders = BorderSides.All, BorderColor = "#9CA3AF", PaddingMm = 1.5, WordWrap = !header, CanGrow = !header, GrowToHeight = true,
            FillColor = header ? "#E5E7EB" : null,
        };

        return new RepeaterElement
        {
            Name = "Data band", X = x, Y = y, Width = 190, DataSource = "Items", ZebraColor = "#F3F4F6",
            Header = new Band { HeightMm = 8, Elements = [Cell("Description", 0, 110, 8, true, HAlign.Left), Cell("Qty", 110, 30, 8, true, HAlign.Right), Cell("Amount", 140, 50, 8, true, HAlign.Right)] },
            Row = new Band { HeightMm = 7, Elements = [Cell("{Items.Description}", 0, 110, 7, false, HAlign.Left), Cell("{Items.Qty}", 110, 30, 7, false, HAlign.Right), Cell("{Items.Amount:N2}", 140, 50, 7, false, HAlign.Right)] },
        };
    }

    /// <summary>A deep copy with a new id, moved by <paramref name="offsetMm"/>.</summary>
    public static ReportElement Clone(ReportElement element, double offsetMm = 5)
    {
        var serializer = new ArtSerializer();
        var wrapper = serializer.Deserialize(serializer.Serialize(new ReportDesign { Elements = [element] }));
        var copy = wrapper.Elements[0];
        copy.Id = Guid.NewGuid().ToString("N");
        copy.X += offsetMm;
        copy.Y += offsetMm;
        return copy;
    }

    /// <summary>Reads a PNG/JPEG file into an image element's embedded data. Returns an error message on failure.</summary>
    public static string? Embed(ImageElement element, byte[] bytes)
    {
        if (!ImageReader.TryRead(bytes, out var image, out var error))
            return error;

        element.EmbeddedImageBase64 = Convert.ToBase64String(bytes);
        // Keep the aspect ratio of the picture: 40 mm wide.
        element.Width = 40;
        element.Height = Math.Round(40.0 * image!.HeightPx / image.WidthPx, 1);
        return null;
    }
}
