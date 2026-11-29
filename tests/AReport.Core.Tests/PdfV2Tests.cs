using System.Text.RegularExpressions;
using AReport.Barcodes;
using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Fonts;
using AReport.Layout;
using AReport.Model;
using AReport.Pdf;

namespace AReport.Core.Tests;

public class PdfFontEmbeddingTests
{
    private static PdfInspector Render(string text, string family = "AReport Test Sans", bool bold = false, bool italic = false, bool compress = false, params TextElement[] more)
    {
        var elements = new List<ReportElement> { new TextElement { Text = text, FontFamily = family, Bold = bold, Italic = italic, X = 10, Y = 10, Width = 120, Height = 10 } };
        elements.AddRange(more);
        var doc = TestKit.Layout().Layout(TestKit.Design([.. elements]), new ReportData());
        return PdfInspector.Parse(new PdfRenderer(TestKit.Options(compress), TestKit.Time).Render(doc));
    }

    [Fact]
    public void Embeds_a_truetype_font_as_a_subset_cid_font_with_the_identity_encoding()
    {
        var pdf = Render("سلام");
        pdf.VerifyStructure();
        Assert.Contains("/Subtype /Type0", pdf.Text);
        Assert.Contains("/Encoding /Identity-H", pdf.Text);
        Assert.Contains("/Subtype /CIDFontType2", pdf.Text);
        Assert.Contains("/CIDToGIDMap /Identity", pdf.Text);
        Assert.Contains("/FontFile2 ", pdf.Text);
        Assert.Contains("/ToUnicode ", pdf.Text);
        Assert.Matches(new Regex(@"/BaseFont /[A-Z]{6}\+AReportTestSans"), pdf.Text);
    }

    [Fact]
    public void The_embedded_font_is_a_small_subset_of_the_font_file()
    {
        var full = new FileInfo(Path.Combine(TestFonts.Directory, "AReportTestSans-Regular.ttf")).Length;
        var pdf = Render("سلام", compress: true);
        Assert.True(pdf.Bytes.Length < full / 2, $"PDF {pdf.Bytes.Length} bytes vs font file {full}");
    }

    [Fact]
    public void Glyph_widths_are_written_for_the_used_glyphs()
    {
        var pdf = Render("AB", "AReport Test Sans");
        Assert.Matches(new Regex(@"/W \[ \d+ \[\d+(\.\d)?\] \d+ \[\d+(\.\d)?\]"), pdf.Text);
        Assert.Contains("/DW 1000", pdf.Text);
    }

    [Fact]
    public void The_to_unicode_map_gives_the_original_letters_not_the_presentation_forms()
    {
        var pdf = Render("ب");
        var cmap = pdf.Text[pdf.Text.IndexOf("beginbfchar", StringComparison.Ordinal)..];
        Assert.Contains("<0628>", cmap);       // beh, not U+FE8F
        Assert.DoesNotContain("<FE8F>", cmap);
    }

    [Fact]
    public void Right_to_left_runs_carry_their_logical_text_as_actual_text()
    {
        var pdf = Render("بب");
        Assert.Contains("/ActualText <FEFF06280628>", pdf.Text);
        Assert.Contains("BDC", pdf.Text);
        Assert.Contains("EMC", pdf.Text);
    }

    [Fact]
    public void Right_to_left_runs_are_written_one_glyph_at_a_time_in_logical_order()
    {
        var pdf = Render("ببب");
        Assert.Equal(3, Regex.Matches(pdf.Text, @"<[0-9A-F]{4}> Tj").Count);
        var font = TestFonts.Library.Find("AReport Test Sans", false, false)!.Font;
        var written = Regex.Matches(pdf.Text, @"<([0-9A-F]{4})> Tj").Select(m => Convert.ToInt32(m.Groups[1].Value, 16)).ToList();
        // logical order: initial, medial, final form of beh
        Assert.Equal(new[] { (int)font.GlyphFor(0xFE91), font.GlyphFor(0xFE92), font.GlyphFor(0xFE90) }, written);
    }

    [Fact]
    public void Left_to_right_text_in_an_embedded_font_is_one_hex_string()
    {
        var pdf = Render("AB");
        Assert.Single(Regex.Matches(pdf.Text, @"<[0-9A-F]{8}> Tj"));
        Assert.DoesNotContain("/ActualText", pdf.Text);
    }

    [Fact]
    public void Latin_text_in_a_standard_family_embeds_nothing()
    {
        var pdf = Render("Hello", "Helvetica");
        Assert.DoesNotContain("/Type0", pdf.Text);
        Assert.DoesNotContain("FontFile2", pdf.Text);
        Assert.True(pdf.HasText("Hello"));
    }

    [Fact]
    public void Each_face_is_embedded_once_however_often_it_is_used()
    {
        var pdf = Render("AB", "AReport Test Sans", more: [new TextElement { Text = "CD", FontFamily = "AReport Test Sans", X = 10, Y = 30, Width = 50, Height = 8 }]);
        Assert.Equal(1, Regex.Matches(pdf.Text, "/Subtype /Type0").Count);

        var two = Render("AB", "AReport Test Sans", bold: true, more: [new TextElement { Text = "中", FontFamily = "AReport Test CJK", X = 10, Y = 30, Width = 50, Height = 8 }]);
        Assert.Equal(2, Regex.Matches(two.Text, "/Subtype /Type0").Count);
        two.VerifyStructure();
    }

    [Fact]
    public void Chinese_text_is_embedded_and_searchable()
    {
        var pdf = Render("中文报告", "AReport Test CJK");
        pdf.VerifyStructure();
        var cmap = pdf.Text[pdf.Text.IndexOf("beginbfchar", StringComparison.Ordinal)..];
        foreach (var code in new[] { "4E2D", "6587", "62A5", "544A" }) Assert.Contains($"<{code}>", cmap);
    }

    [Fact]
    public void Missing_bold_and_italic_are_simulated_with_a_stroke_and_a_skew()
    {
        var pdf = Render("中", "AReport Test CJK", bold: true, italic: true);
        Assert.Contains("2 Tr", pdf.Text);
        Assert.Contains("1 0 0.2126 1 ", pdf.Text);
        var plain = Render("中", "AReport Test CJK");
        Assert.DoesNotContain("2 Tr", plain.Text);
    }

    [Fact]
    public void The_real_bold_face_needs_no_simulation()
    {
        var pdf = Render("AB", "AReport Test Sans", bold: true);
        Assert.DoesNotContain("2 Tr", pdf.Text);
    }

    [Fact]
    public void Compressed_and_plain_output_are_both_structurally_valid()
    {
        Render("سلام 中文 Hello", "AReport Test Sans", compress: true).VerifyStructure();
        Render("سلام 中文 Hello", "AReport Test Sans", compress: false).VerifyStructure();
    }
}

public class PdfShapeAndBarcodeTests
{
    private static PdfInspector Raw(params DrawItem[] items)
    {
        var page = new LaidOutPage(210, 297);
        page.Items.AddRange(items);
        return PdfInspector.Parse(new PdfRenderer(TestKit.Options(), TestKit.Time).Render(new LaidOutDocument("t", [page], [])));
    }

    private static ShapeItem Shape(ShapeKind kind, RgbColor? fill = null, RgbColor? stroke = null, double width = 0.3, double radius = 3) =>
        new(kind, 10, 10, 40, 20, fill, stroke, width, radius);

    private static readonly RgbColor Red = new(255, 0, 0), Black = RgbColor.Black;

    private static int Count(PdfInspector pdf, string pattern) => Regex.Matches(pdf.Text, pattern).Count;

    [Fact]
    public void Ellipses_are_four_bezier_curves()
    {
        var pdf = Raw(Shape(ShapeKind.Ellipse, Red, Black));
        Assert.Equal(4, Count(pdf, @" c\n"));
        Assert.Contains("h\nB\n", pdf.Text);
    }

    [Fact]
    public void Rounded_rectangles_have_four_curved_corners_and_straight_sides()
    {
        var pdf = Raw(Shape(ShapeKind.RoundedRectangle, Red, null));
        Assert.Equal(4, Count(pdf, @" c\n"));
        Assert.Equal(4, Count(pdf, @" l\n"));
        Assert.Contains("h\nf\n", pdf.Text);
    }

    [Fact]
    public void A_corner_radius_larger_than_the_shape_is_limited()
    {
        var pdf = Raw(new ShapeItem(ShapeKind.RoundedRectangle, 10, 10, 10, 4, Red, null, 0, 100));
        pdf.VerifyStructure();
        Assert.Equal(4, Count(pdf, @" c\n"));
    }

    [Theory]
    [InlineData(ShapeKind.Triangle, 3)]
    [InlineData(ShapeKind.Hexagon, 6)]
    [InlineData(ShapeKind.Star, 10)]
    [InlineData(ShapeKind.ArrowRight, 7)]
    public void Polygons_are_one_move_and_straight_lines_to_each_further_point(ShapeKind kind, int points)
    {
        var pdf = Raw(Shape(kind, Red, null));
        Assert.Equal(1, Count(pdf, @" m\n"));
        Assert.Equal(points - 1, Count(pdf, @" l\n"));
        Assert.Contains("h\nf\n", pdf.Text);
    }

    [Fact]
    public void Rectangles_use_re_and_the_paint_operator_follows_fill_and_stroke()
    {
        Assert.Contains(" re\nB\n", Raw(Shape(ShapeKind.Rectangle, Red, Black)).Text);
        Assert.Contains(" re\nf\n", Raw(Shape(ShapeKind.Rectangle, Red, null)).Text);
        Assert.Contains(" re\nS\n", Raw(Shape(ShapeKind.Rectangle, null, Black)).Text);
        Assert.DoesNotContain(" re\n", Raw(Shape(ShapeKind.Rectangle, null, null)).Text);
        Assert.DoesNotContain(" re\n", Raw(Shape(ShapeKind.Rectangle, null, Black, width: 0)).Text);
    }

    [Fact]
    public void Dark_modules_are_drawn_as_filled_rectangles_in_the_barcode_colour()
    {
        var matrix = Code128Encoder.Encode("Hello");
        var pdf = Raw(new BarcodeItem(10, 10, 80, 15, matrix, new RgbColor(0, 0, 255)));
        Assert.Contains("0 0 1 rg", pdf.Text);
        Assert.Equal(matrix.DarkRuns().Count(), Count(pdf, @" re\n"));
        Assert.Contains("f\nQ\n", pdf.Text);
    }

    [Fact]
    public void Identical_runs_in_consecutive_rows_are_merged_into_one_rectangle()
    {
        var m = new BarcodeMatrix(4, 3);
        for (int r = 0; r < 3; r++) { m[0, r] = true; m[1, r] = true; }   // a 2x3 dark block
        m[3, 1] = true;                                                      // and one lone module
        var pdf = Raw(new BarcodeItem(0, 0, 40, 30, m, Black));
        Assert.Equal(2, Count(pdf, @" re\n"));
    }

    [Fact]
    public void A_qr_code_needs_far_fewer_rectangles_than_it_has_dark_modules()
    {
        var qr = QrEncoder.Encode("https://github.com/mirza-developer/A-Report");
        int dark = Enumerable.Range(0, qr.Rows).Sum(r => Enumerable.Range(0, qr.Columns).Count(c => qr[c, r]));
        var pdf = Raw(new BarcodeItem(10, 10, 40, 40, qr, Black));
        Assert.True(Count(pdf, @" re\n") < dark / 2);
        pdf.VerifyStructure();
    }

    [Fact]
    public void Rotated_text_is_drawn_inside_a_rotation_about_its_centre()
    {
        var line = new TextLine("up", 12, 20);
        var rotated = Raw(new TextItem(10, 10, 40, 10, new FontSpec("Helvetica", 10, false, false), Black, [line], 90));
        Assert.Contains("0 1 -1 0 0 0 cm", rotated.Text);                     // cos 90 = 0, sin 90 = 1
        Assert.True(rotated.HasText("up"));

        var plain = Raw(new TextItem(10, 10, 40, 10, new FontSpec("Helvetica", 10, false, false), Black, [line]));
        Assert.DoesNotContain(" cm\n", plain.Text);
    }

    [Fact]
    public void Everything_together_stays_structurally_valid()
    {
        var pdf = Raw(Shape(ShapeKind.Star, Red, Black), Shape(ShapeKind.Ellipse, null, Black),
            new BarcodeItem(60, 10, 20, 20, QrEncoder.Encode("x"), Black),
            new LineItem(10, 80, 100, 80, Black, 0.3),
            new TextItem(10, 90, 50, 10, new FontSpec("Courier", 10, true, false), Black, [new TextLine("done", 11, 97)]));
        pdf.VerifyStructure();
        Assert.Equal(1, pdf.PageCount);
    }
}
