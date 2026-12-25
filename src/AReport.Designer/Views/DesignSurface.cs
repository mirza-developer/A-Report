using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AReport.Barcodes;
using AReport.Fonts;
using AReport.Model;

namespace AReport.Designer.Views;

/// <summary>
/// Draws the report page at true size and lets the user select, move and resize elements.
/// All editing goes through <see cref="DesignerViewModel"/> (one undo step per gesture).
/// </summary>
public sealed class DesignSurface : FrameworkElement
{
    private IReadOnlySet<string> _flagged = new HashSet<string>();

    /// <summary>Ids of the elements to mark with a warning flag (the ones the Checks list reports).</summary>
    public IReadOnlySet<string> Flagged
    {
        get => _flagged;
        set
        {
            _flagged = value ?? new HashSet<string>();
            InvalidateVisual();
        }
    }

    private const double DipPerMm = 96.0 / 25.4;
    private const double BarcodeTextHeightMm = 3.6;   // the same height the PDF layout reserves under linear barcodes
    private const double HitTolerancePx = 4;
    private const double MinSizeMm = 1;

    private enum DragMode { None, Move, Resize }

    private readonly Dictionary<string, Brush> _brushCache = [];
    private readonly Dictionary<string, BitmapSource?> _imageCache = [];

    private DesignerViewModel? _vm;
    private DragMode _mode;
    private int _handle;
    private Point _startMm;
    private Rect _startRect;
    private ReportElement? _dragged;

    public DesignSurface()
    {
        Focusable = true;
        FocusVisualStyle = null;
        DataContextChanged += OnDataContextChanged;
        GotKeyboardFocus += (_, _) => InvalidateVisual();
        LostKeyboardFocus += (_, _) => InvalidateVisual();
    }

    private double Scale => (_vm?.Zoom ?? 1) * DipPerMm;

    private double Padding => (double)FindResource("Space.6");

    private double CaptionSizePt => (double)FindResource("Font.Size.Caption") * 72 / 96;

    private Brush Res(string key) => (Brush)FindResource(key);

    // ---------- plumbing ----------

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null) _vm.Changed -= OnViewModelChanged;
        _vm = e.NewValue as DesignerViewModel;
        if (_vm is not null) _vm.Changed += OnViewModelChanged;
        OnViewModelChanged(this, EventArgs.Empty);
    }

    private void OnViewModelChanged(object? sender, EventArgs e)
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_vm is null) return new Size(0, 0);
        var page = _vm.Design.Page;
        return new Size(page.WidthMm * Scale + 2 * Padding, page.HeightMm * Scale + 2 * Padding);
    }

    // ---------- drawing ----------

    protected override void OnRender(DrawingContext dc)
    {
        if (_vm is null) return;

        double scale = Scale, pad = Padding;
        var page = _vm.Design.Page;
        var pageRect = new Rect(pad, pad, page.WidthMm * scale, page.HeightMm * scale);

        var shadowOffset = (double)FindResource("Space.1") / 2;
        dc.DrawRectangle(Res("Brush.PageShadow"), null, new Rect(pageRect.X + shadowOffset, pageRect.Y + shadowOffset, pageRect.Width, pageRect.Height));
        dc.DrawRectangle(Res("Brush.Page"), new Pen(Res("Brush.PageBorder"), 1), pageRect);

        var guide = new Pen(Res("Brush.Guide"), 1) { DashStyle = DashStyles.Dash };
        dc.DrawRectangle(null, guide, new Rect(
            pad + page.MarginLeftMm * scale, pad + page.MarginTopMm * scale,
            Math.Max(0, (page.WidthMm - page.MarginLeftMm - page.MarginRightMm) * scale),
            Math.Max(0, (page.HeightMm - page.MarginTopMm - page.MarginBottomMm) * scale)));

        DrawBands(dc);
        foreach (var placed in SectionLayout.Enumerate(_vm.Design))
            DrawElement(dc, placed);

        // Elements where the PDF will differ from this view (clipped text, missing image ...), from the Checks list.
        if (_flagged.Count > 0)
            foreach (var placed in SectionLayout.Enumerate(_vm.Design))
                if (_flagged.Contains(placed.Element.Id))
                    DrawFlag(dc, ViewRect(placed));

        if (_vm.SelectedElement is { } selected)
            DrawSelection(dc, selected);

        if (IsKeyboardFocused)
            dc.DrawRectangle(null, new Pen(Res("Brush.Selection"), 2), pageRect);
    }

    private Rect ViewRect(ReportElement e)
    {
        if (_vm is null || SectionLayout.Find(_vm.Design, e) is not { } placed) return Rect.Empty;
        return ViewRect(placed);
    }

    private Rect ViewRect(PlacedElement placed)
    {
        var bounds = SectionLayout.PageBounds(placed);
        return new Rect(Padding + bounds.X * Scale, Padding + bounds.Y * Scale,
            Math.Max(0, bounds.Width) * Scale, Math.Max(0, bounds.Height) * Scale);
    }

    private void DrawBands(DrawingContext dc)
    {
        var vm = _vm;
        if (vm is null) return;
        foreach (var section in SectionLayout.Bands)
        {
            if (SectionLayout.BandRect(vm.Design, section) is not { } bounds) continue;
            var rect = new Rect(Padding + bounds.X * Scale, Padding + bounds.Y * Scale,
                Math.Max(0, bounds.Width) * Scale, Math.Max(0, bounds.Height) * Scale);
            var outline = new Pen(Res("Brush.Guide"), 1) { DashStyle = DashStyles.Dash };
            dc.DrawRectangle(Res("Brush.PageMuted"), outline, rect);
            DrawText(dc, new Container(section).Title, "Helvetica", CaptionSizePt, true, false,
                Res("Brush.PageTextSecondary"), new Rect(rect.X + Scale, rect.Y, Math.Max(1, rect.Width - 2 * Scale),
                    Math.Min(rect.Height, (double)FindResource("Font.Size.Caption") * (_vm?.Zoom ?? 1))),
                HAlign.Left, VAlign.Top, false);
        }
    }

    private void DrawElement(DrawingContext dc, PlacedElement placed)
    {
        var element = placed.Element;
        var rect = ViewRect(placed);
        switch (element)
        {
            case RectangleElement r:
                dc.DrawRectangle(Optional(r.FillColor), Stroke(r.StrokeColor, r.StrokeWidthMm), rect);
                break;

            case LineElement l:
                dc.DrawLine(Stroke(l.StrokeColor, l.StrokeWidthMm) ?? new Pen(Res("Brush.PageText"), 1), rect.TopLeft, rect.BottomRight);
                break;

            case TextElement t:
                DrawTextElement(dc, t, rect);
                break;

            case ImageElement i:
                DrawImage(dc, i, rect);
                break;

            case TableElement table:
                DrawTable(dc, table, rect);
                break;

            case RepeaterElement repeater:
                var bandPen = new Pen(Res("Brush.PageBorder"), 1) { DashStyle = DashStyles.Dash };
                dc.DrawRectangle(null, bandPen, rect);
                double rowTop = rect.Y + repeater.Header.HeightMm * Scale;
                double footerTop = rowTop + repeater.Row.HeightMm * Scale;
                if (repeater.Header.HeightMm > 0)
                    dc.DrawLine(bandPen, new Point(rect.X, rowTop), new Point(rect.Right, rowTop));
                if (repeater.Footer is not null)
                    dc.DrawLine(bandPen, new Point(rect.X, footerTop), new Point(rect.Right, footerTop));
                break;

            case ShapeElement shape:
                DrawShape(dc, shape, rect);
                break;

            case BarcodeElement barcode:
                DrawBarcode(dc, barcode, rect);
                break;
        }
    }

    private void DrawTextElement(DrawingContext dc, TextElement text, Rect rect)
    {
        dc.DrawRectangle(Optional(text.FillColor), null, rect);
        var border = text.Borders == BorderSides.None ? null : Stroke(text.BorderColor, text.BorderWidthMm);
        if (border is not null)
        {
            if (text.Borders.HasFlag(BorderSides.Left)) dc.DrawLine(border, rect.TopLeft, rect.BottomLeft);
            if (text.Borders.HasFlag(BorderSides.Top)) dc.DrawLine(border, rect.TopLeft, rect.TopRight);
            if (text.Borders.HasFlag(BorderSides.Right)) dc.DrawLine(border, rect.TopRight, rect.BottomRight);
            if (text.Borders.HasFlag(BorderSides.Bottom)) dc.DrawLine(border, rect.BottomLeft, rect.BottomRight);
        }

        double rotation = ((text.Rotation % 360) + 360) % 360;
        bool swapped = Math.Abs(rotation - 90) < 1e-9 || Math.Abs(rotation - 270) < 1e-9;
        double width = swapped ? rect.Height : rect.Width, height = swapped ? rect.Width : rect.Height;
        var center = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        var box = new Rect(center.X - width / 2, center.Y - height / 2, width, height);
        dc.PushTransform(new RotateTransform(-rotation, center.X, center.Y));
        dc.PushClip(new RectangleGeometry(box));
        DrawText(dc, text.Text, text.FontFamily, text.FontSize, text.Bold, text.Italic, Color(text.Color), box,
            text.HorizontalAlignment, text.VerticalAlignment, text.WordWrap,
            text.Direction == TextDirection.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, text.PaddingMm);
        dc.Pop();
        dc.Pop();
    }

    private void DrawText(DrawingContext dc, string text, string family, double sizePt, bool bold, bool italic,
        Brush brush, Rect box, HAlign horizontal, VAlign vertical, bool wrap, FlowDirection flowDirection = FlowDirection.LeftToRight,
        double paddingMm = 1)
    {
        double inset = Math.Max(0, paddingMm) * Scale;
        var typeface = new Typeface(new FontFamily(FamilyName(family)), italic ? FontStyles.Italic : FontStyles.Normal,
            bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);

        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, flowDirection, typeface,
            Math.Max(1, sizePt * 96.0 / 72.0 * (_vm?.Zoom ?? 1)), brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(1, box.Width - 2 * inset),
            TextAlignment = horizontal switch
            {
                HAlign.Center => TextAlignment.Center,
                HAlign.Right => TextAlignment.Right,
                _ => TextAlignment.Left,
            },
        };
        if (!wrap) formatted.MaxLineCount = 1;

        double y = vertical switch
        {
            VAlign.Middle => box.Y + (box.Height - formatted.Height) / 2,
            VAlign.Bottom => box.Bottom - inset - formatted.Height,
            _ => box.Y + inset,
        };
        dc.DrawText(formatted, new Point(box.X + inset, y));
    }

    private void DrawImage(DrawingContext dc, ImageElement element, Rect rect)
    {
        var bitmap = LoadBitmap(element);
        if (bitmap is null)
        {
            var dash = new Pen(Res("Brush.PageBorder"), 1) { DashStyle = DashStyles.Dash };
            dc.DrawRectangle(Res("Brush.PageMuted"), dash, rect);
            dc.DrawLine(dash, rect.TopLeft, rect.BottomRight);
            dc.DrawLine(dash, rect.TopRight, rect.BottomLeft);
            dc.PushClip(new RectangleGeometry(rect));
            DrawText(dc, string.IsNullOrWhiteSpace(element.ImageKey) ? "Image" : "Image: " + element.ImageKey, "Helvetica", CaptionSizePt, false, false,
                Res("Brush.PageTextSecondary"), rect, HAlign.Center, VAlign.Middle, true);
            dc.Pop();
            return;
        }

        var target = rect;
        if (element.Fit == ImageFit.Contain && rect.Width > 0 && rect.Height > 0)
        {
            double ratio = (double)bitmap.PixelWidth / bitmap.PixelHeight;
            if (ratio > rect.Width / rect.Height)
            {
                double h = rect.Width / ratio;
                target = new Rect(rect.X, rect.Y + (rect.Height - h) / 2, rect.Width, h);
            }
            else
            {
                double w = rect.Height * ratio;
                target = new Rect(rect.X + (rect.Width - w) / 2, rect.Y, w, rect.Height);
            }
        }
        dc.DrawImage(bitmap, target);
    }

    private void DrawTable(DrawingContext dc, TableElement table, Rect rect)
    {
        double totalWeight = table.Columns.Sum(c => Math.Max(0, c.Weight));
        if (totalWeight <= 0 || table.Columns.Count == 0)
        {
            dc.DrawRectangle(null, new Pen(Res("Brush.PageBorder"), 1), rect);
            return;
        }

        var grid = Stroke(table.GridColor, 0.2) ?? new Pen(Res("Brush.PageBorder"), 1);
        double headerH = table.HeaderHeightMm * Scale, rowH = Math.Max(1, table.RowHeightMm * Scale);
        int rows = (int)Math.Clamp(Math.Floor((rect.Height - headerH) / rowH), 0, 30);

        double x = rect.X;
        foreach (var column in table.Columns)
        {
            double w = rect.Width * Math.Max(0, column.Weight) / totalWeight;
            var header = new Rect(x, rect.Y, w, headerH);
            dc.DrawRectangle(Optional(table.HeaderFillColor), grid, header);
            dc.PushClip(new RectangleGeometry(header));
            DrawText(dc, column.Header, table.FontFamily, table.FontSize, true, false, Color(table.HeaderTextColor), header, column.Alignment, VAlign.Middle, false);
            dc.Pop();

            for (int r = 0; r < rows; r++)
            {
                var cell = new Rect(x, rect.Y + headerH + r * rowH, w, rowH);
                dc.DrawRectangle(r % 2 == 1 ? Optional(table.ZebraColor) : null, grid, cell);
                dc.PushClip(new RectangleGeometry(cell));
                DrawText(dc, "{" + column.Binding + "}", table.FontFamily, table.FontSize, false, false, Res("Brush.PageTextSecondary"), cell, column.Alignment, VAlign.Middle, false);
                dc.Pop();
            }
            x += w;
        }
    }

    private void DrawShape(DrawingContext dc, ShapeElement shape, Rect rect)
    {
        Geometry geometry;
        if (shape.Shape == ShapeKind.Rectangle)
            geometry = new RectangleGeometry(rect);
        else if (shape.Shape == ShapeKind.RoundedRectangle)
            geometry = new RectangleGeometry(rect, shape.CornerRadiusMm * Scale, shape.CornerRadiusMm * Scale);
        else if (shape.Shape == ShapeKind.Ellipse)
            geometry = new EllipseGeometry(rect);
        else
        {
            Point[] points = shape.Shape switch
            {
                ShapeKind.Triangle => [new Point(rect.X + rect.Width / 2, rect.Y), new Point(rect.Right, rect.Bottom), new Point(rect.X, rect.Bottom)],
                ShapeKind.RightTriangle => [rect.TopLeft, rect.BottomLeft, rect.BottomRight],
                ShapeKind.Diamond => [new Point(rect.X + rect.Width / 2, rect.Y), new Point(rect.Right, rect.Y + rect.Height / 2), new Point(rect.X + rect.Width / 2, rect.Bottom), new Point(rect.X, rect.Y + rect.Height / 2)],
                ShapeKind.Pentagon => RegularPolygon(rect, 5, -Math.PI / 2),
                ShapeKind.Hexagon => RegularPolygon(rect, 6, 0),
                ShapeKind.Star => StarPoints(rect),
                ShapeKind.ArrowLeft => [new Point(rect.X, rect.Y + rect.Height / 2), new Point(rect.X + rect.Width * .35, rect.Y), new Point(rect.X + rect.Width * .35, rect.Y + rect.Height * .3), new Point(rect.Right, rect.Y + rect.Height * .3), new Point(rect.Right, rect.Y + rect.Height * .7), new Point(rect.X + rect.Width * .35, rect.Y + rect.Height * .7), new Point(rect.X + rect.Width * .35, rect.Bottom)],
                ShapeKind.ArrowUp => [new Point(rect.X + rect.Width / 2, rect.Y), new Point(rect.Right, rect.Y + rect.Height * .35), new Point(rect.X + rect.Width * .7, rect.Y + rect.Height * .35), new Point(rect.X + rect.Width * .7, rect.Bottom), new Point(rect.X + rect.Width * .3, rect.Bottom), new Point(rect.X + rect.Width * .3, rect.Y + rect.Height * .35), new Point(rect.X, rect.Y + rect.Height * .35)],
                ShapeKind.ArrowDown => [new Point(rect.X + rect.Width / 2, rect.Bottom), new Point(rect.Right, rect.Y + rect.Height * .65), new Point(rect.X + rect.Width * .7, rect.Y + rect.Height * .65), new Point(rect.X + rect.Width * .7, rect.Y), new Point(rect.X + rect.Width * .3, rect.Y), new Point(rect.X + rect.Width * .3, rect.Y + rect.Height * .65), new Point(rect.X, rect.Y + rect.Height * .65)],
                _ => [new Point(rect.Right, rect.Y + rect.Height / 2), new Point(rect.X + rect.Width * .65, rect.Y), new Point(rect.X + rect.Width * .65, rect.Y + rect.Height * .3), new Point(rect.X, rect.Y + rect.Height * .3), new Point(rect.X, rect.Y + rect.Height * .7), new Point(rect.X + rect.Width * .65, rect.Y + rect.Height * .7), new Point(rect.X + rect.Width * .65, rect.Bottom)],
            };
            var stream = new StreamGeometry();
            using (var context = stream.Open())
            {
                context.BeginFigure(points[0], true, true);
                context.PolyLineTo(points.Skip(1).ToArray(), true, false);
            }
            stream.Freeze();
            geometry = stream;
        }

        dc.DrawGeometry(Optional(shape.FillColor), Stroke(shape.StrokeColor, shape.StrokeWidthMm), geometry);
    }

    private static Point[] RegularPolygon(Rect rect, int sides, double startAngle) => Enumerable.Range(0, sides)
        .Select(i => new Point(rect.X + rect.Width / 2 + rect.Width / 2 * Math.Cos(startAngle + 2 * Math.PI * i / sides),
            rect.Y + rect.Height / 2 + rect.Height / 2 * Math.Sin(startAngle + 2 * Math.PI * i / sides))).ToArray();

    private static Point[] StarPoints(Rect rect) => Enumerable.Range(0, 10)
        .Select(i =>
        {
            double radius = i % 2 == 0 ? 0.5 : 0.22;
            double angle = -Math.PI / 2 + Math.PI * i / 5;
            return new Point(rect.X + rect.Width / 2 + rect.Width * radius * Math.Cos(angle),
                rect.Y + rect.Height / 2 + rect.Height * radius * Math.Sin(angle));
        }).ToArray();

    private void DrawBarcode(DrawingContext dc, BarcodeElement barcode, Rect rect)
    {
        if (string.IsNullOrWhiteSpace(barcode.Content) || barcode.Content.Contains('{') || barcode.Content.Contains('}'))
        {
            DrawBarcodePlaceholder(dc, barcode, rect);
            return;
        }

        BarcodeMatrix matrix;
        try
        {
            matrix = BarcodeEncoder.Encode(barcode.Symbology, barcode.Content, barcode.ErrorCorrection);
        }
        catch (ArgumentException)
        {
            DrawBarcodePlaceholder(dc, barcode, rect);
            return;
        }

        dc.DrawRectangle(Optional(barcode.BackColor) ?? Res("Brush.Page"), null, rect);
        double moduleWidth, moduleHeight, left, top;
        double textHeight = 0;
        if (BarcodeEncoder.IsLinear(barcode.Symbology))
        {
            // Bars with the encoded text under them, laid out like the PDF (3.6 mm for the text).
            textHeight = barcode.ShowText ? Math.Min(rect.Height / 2, BarcodeTextHeightMm * Scale) : 0;
            moduleWidth = rect.Width / (matrix.Columns + 2 * barcode.QuietZoneModules);
            moduleHeight = Math.Max(1, rect.Height - textHeight);
            left = rect.X + barcode.QuietZoneModules * moduleWidth;
            top = rect.Y;
        }
        else
        {
            double module = Math.Min(rect.Width / (matrix.Columns + 2 * barcode.QuietZoneModules), rect.Height / (matrix.Rows + 2 * barcode.QuietZoneModules));
            moduleWidth = moduleHeight = module;
            left = rect.X + (rect.Width - matrix.Columns * module) / 2;
            top = rect.Y + (rect.Height - matrix.Rows * module) / 2;
        }
        if (moduleWidth <= 0 || moduleHeight <= 0) return;
        var brush = Color(barcode.ForeColor);
        foreach (var (row, start, length) in matrix.DarkRuns())
            dc.DrawRectangle(brush, null, new Rect(left + start * moduleWidth, top + row * moduleHeight, length * moduleWidth, moduleHeight));

        if (textHeight > 0)
            DrawText(dc, BarcodeEncoder.HumanReadable(barcode.Symbology, barcode.Content), "Helvetica", 8, false, false, brush,
                new Rect(rect.X, rect.Y + moduleHeight, rect.Width, textHeight), HAlign.Center, VAlign.Middle, false);
    }

    private void DrawBarcodePlaceholder(DrawingContext dc, BarcodeElement barcode, Rect rect)
    {
        var pen = new Pen(Res("Brush.PageBorder"), 1) { DashStyle = DashStyles.Dash };
        dc.DrawRectangle(Res("Brush.PageMuted"), pen, rect);
        DrawText(dc, $"{BarcodeEncoder.DisplayName(barcode.Symbology)} · set content", "Helvetica", CaptionSizePt, false, false,
            Res("Brush.PageTextSecondary"), rect, HAlign.Center, VAlign.Middle, true);
    }

    /// <summary>A dashed outline and a "!" badge: the badge is there so the flag never depends on colour alone.</summary>
    private void DrawFlag(DrawingContext dc, Rect rect)
    {
        var brush = Res("Brush.PageFlag");
        dc.DrawRectangle(null, new Pen(brush, 1.5) { DashStyle = DashStyles.Dash }, rect);

        const double radius = 7;
        var center = new Point(rect.Right - radius, rect.Top + radius);
        dc.DrawEllipse(brush, null, center, radius, radius);
        // The "!" is centred by hand: DrawText pads by 1 mm, which would push it off a badge this small.
        var mark = new FormattedText("!", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(FamilyName("Helvetica")), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            11, Res("Brush.Page"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(mark, new Point(center.X - mark.Width / 2, center.Y - mark.Height / 2));
    }

    private void DrawSelection(DrawingContext dc, ReportElement element)
    {
        var rect = ViewRect(element);
        var pen = new Pen(Res("Brush.Selection"), 1.5);
        dc.DrawRectangle(null, pen, rect);

        double size = (double)FindResource("Size.Handle");
        var centers = element is RepeaterElement
            ? HorizontalHandleCenters(rect)
            : HandleCenters(rect);
        foreach (var center in centers)
            dc.DrawRectangle(Res("Brush.Surface"), pen, new Rect(center.X - size / 2, center.Y - size / 2, size, size));
    }

    // ---------- helpers ----------

    private static IEnumerable<Point> HorizontalHandleCenters(Rect r)
    {
        yield return new Point(r.Right, r.Y + r.Height / 2);
        yield return new Point(r.X, r.Y + r.Height / 2);
    }

    private static IEnumerable<Point> HandleCenters(Rect r)
    {
        // 0 TL, 1 T, 2 TR, 3 R, 4 BR, 5 B, 6 BL, 7 L
        yield return r.TopLeft;
        yield return new Point(r.X + r.Width / 2, r.Y);
        yield return r.TopRight;
        yield return new Point(r.Right, r.Y + r.Height / 2);
        yield return r.BottomRight;
        yield return new Point(r.X + r.Width / 2, r.Bottom);
        yield return r.BottomLeft;
        yield return new Point(r.X, r.Y + r.Height / 2);
    }

    private static string FamilyName(string family)
    {
        if (!StandardFonts.IsStandardAlias(family)) return family;
        return StandardFonts.ResolveFamily(family) switch
        {
            StandardFonts.Family.Courier => "Courier New",
            StandardFonts.Family.Times => "Times New Roman",
            _ => "Arial",
        };
    }

    private Brush Color(string? hex) => Optional(hex) ?? Res("Brush.PageText");

    private Brush? Optional(string? hex)
    {
        if (!RgbColor.TryParse(hex, out var color)) return null;
        if (_brushCache.TryGetValue(hex!, out var cached)) return cached;
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze();
        return _brushCache[hex!] = brush;
    }

    private Pen? Stroke(string? hex, double widthMm)
    {
        var brush = Optional(hex);
        return brush is null || widthMm <= 0 ? null : new Pen(brush, Math.Max(1, widthMm * Scale));
    }

    private BitmapSource? LoadBitmap(ImageElement element)
    {
        if (string.IsNullOrWhiteSpace(element.EmbeddedImageBase64)) return null;
        var key = element.Id + ":" + element.EmbeddedImageBase64.Length;
        if (_imageCache.TryGetValue(key, out var cached)) return cached;

        BitmapSource? bitmap = null;
        try
        {
            using var stream = new MemoryStream(System.Convert.FromBase64String(element.EmbeddedImageBase64));
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            bitmap = image;
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException or IOException)
        {
            // Shown as the "Image" placeholder instead.
        }
        return _imageCache[key] = bitmap;
    }

    // ---------- hit testing ----------

    private Point ToMm(Point view) => new((view.X - Padding) / Scale, (view.Y - Padding) / Scale);

    private ReportElement? ElementAt(Point view)
    {
        if (_vm is null) return null;
        double tolerance = HitTolerancePx;
        var elements = SectionLayout.Enumerate(_vm.Design).ToList();
        for (int i = elements.Count - 1; i >= 0; i--)
        {
            var element = elements[i].Element;
            var rect = ViewRect(elements[i]);
            bool hit = element is LineElement
                ? DistanceToSegment(view, rect.TopLeft, rect.BottomRight) <= tolerance
                : new Rect(rect.X - tolerance, rect.Y - tolerance, rect.Width + 2 * tolerance, rect.Height + 2 * tolerance).Contains(view);
            if (hit) return element;
        }
        return null;
    }

    private int HandleAt(Point view)
    {
        if (_vm?.SelectedElement is not { } selected) return -1;
        double reach = (double)FindResource("Size.Handle") / 2 + HitTolerancePx;
        var rect = ViewRect(selected);
        if (selected is RepeaterElement)
        {
            if (Near(view, new Point(rect.Right, rect.Y + rect.Height / 2), reach)) return 3;
            if (Near(view, new Point(rect.X, rect.Y + rect.Height / 2), reach)) return 7;
            return -1;
        }
        int index = 0;
        foreach (var center in HandleCenters(rect))
        {
            if (Math.Abs(view.X - center.X) <= reach && Math.Abs(view.Y - center.Y) <= reach) return index;
            index++;
        }
        return -1;
    }

    private static bool Near(Point point, Point center, double reach) =>
        Math.Abs(point.X - center.X) <= reach && Math.Abs(point.Y - center.Y) <= reach;

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        var d = b - a;
        double lengthSquared = d.X * d.X + d.Y * d.Y;
        double t = lengthSquared == 0 ? 0 : Math.Clamp(((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / lengthSquared, 0, 1);
        var nearest = new Point(a.X + t * d.X, a.Y + t * d.Y);
        return (p - nearest).Length;
    }

    private static double Snap(double mm) => Math.Round(mm / DesignerViewModel.SnapMm) * DesignerViewModel.SnapMm;

    private static Cursor CursorFor(int handle) => handle switch
    {
        0 or 4 => Cursors.SizeNWSE,
        2 or 6 => Cursors.SizeNESW,
        1 or 5 => Cursors.SizeNS,
        _ => Cursors.SizeWE,
    };

    // ---------- input ----------

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_vm is null) return;
        Focus();

        var view = e.GetPosition(this);
        int handle = HandleAt(view);
        var target = handle >= 0 ? _vm.SelectedElement : ElementAt(view);

        _vm.Select(target);
        if (target is null) return;

        _dragged = target;
        _handle = handle;
        _mode = handle >= 0 ? DragMode.Resize : DragMode.Move;
        _startMm = ToMm(view);
        var bounds = SectionLayout.PageBounds(SectionLayout.Find(_vm.Design, target)!);
        _startRect = new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        _vm.BeginEdit();
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_vm is null) return;

        var view = e.GetPosition(this);
        if (_mode == DragMode.None || _dragged is null)
        {
            int hover = HandleAt(view);
            Cursor = hover >= 0 ? CursorFor(hover) : ElementAt(view) is not null ? Cursors.SizeAll : Cursors.Arrow;
            return;
        }

        var now = ToMm(view);
        double dx = now.X - _startMm.X, dy = now.Y - _startMm.Y;

        if (_mode == DragMode.Move)
        {
            _vm.ApplyPageGeometry(_dragged, Snap(_startRect.X + dx), Snap(_startRect.Y + dy), _startRect.Width, _startRect.Height);
            return;
        }

        bool left = _handle is 0 or 6 or 7, right = _handle is 2 or 3 or 4;
        bool top = _handle is 0 or 1 or 2, bottom = _handle is 4 or 5 or 6;
        double minH = _dragged is LineElement ? 0 : MinSizeMm;

        double l = left ? Snap(_startRect.X + dx) : _startRect.X;
        double r = right ? Snap(_startRect.Right + dx) : _startRect.Right;
        double t = top ? Snap(_startRect.Y + dy) : _startRect.Y;
        double b = bottom ? Snap(_startRect.Bottom + dy) : _startRect.Bottom;

        if (r - l < MinSizeMm) { if (left) l = r - MinSizeMm; else r = l + MinSizeMm; }
        if (b - t < minH) { if (top) t = b - minH; else b = t + minH; }

        _vm.ApplyPageGeometry(_dragged, l, t, r - l, b - t);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_mode == DragMode.None) return;
        _mode = DragMode.None;
        _dragged = null;
        ReleaseMouseCapture();
        _vm?.EndEdit();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_vm is null) return;

        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Delete: _vm.DeleteSelected(); break;
            case Key.Escape: _vm.Select(null); break;
            case Key.Left: _vm.Nudge(-step, 0); break;
            case Key.Right: _vm.Nudge(step, 0); break;
            case Key.Up: _vm.Nudge(0, -step); break;
            case Key.Down: _vm.Nudge(0, step); break;
            default: return;
        }
        e.Handled = true;
    }
}
