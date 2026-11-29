using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Layout;
using AReport.Model;
using AReport.Templates;

namespace AReport.Core.Tests;

public class TemplateAggregateTests
{
    private readonly TemplateEngine _engine = TestKit.Templates();

    private static ReportData Data() => new ReportData().AddDataSource("Items", TestKit.Rows(10)).AddVariable("Tax", 9);

    private string Render(string template, BindingContext? context = null, List<string>? warnings = null) =>
        _engine.Render(template, context ?? TestKit.Context(Data()), warnings);

    [Theory]
    [InlineData("{Sum(Items.Qty)}", "55")]
    [InlineData("{Count(Items)}", "10")]
    [InlineData("{Avg(Items.Qty)}", "5.5")]
    [InlineData("{Min(Items.Qty)}", "1")]
    [InlineData("{Max(Items.Qty)}", "10")]
    [InlineData("{Sum(Items.Qty):N2}", "55.00")]
    [InlineData("{sum( Items.Qty )}", "55")]
    [InlineData("{Sum(Band1, Items.Qty)}", "55")]
    public void Aggregates_work_over_a_whole_data_source(string template, string expected) => Assert.Equal(expected, Render(template));

    [Fact]
    public void Non_numeric_values_are_ignored_and_an_empty_source_sums_to_zero()
    {
        var data = new ReportData().AddDataSource("S", new object[] { new { V = 1 }, new { V = "x" }, new { V = (int?)null }, new { V = 4 } })
            .AddDataSource("Empty", Array.Empty<object>());
        Assert.Equal("5", _engine.Render("{Sum(S.V)}", TestKit.Context(data)));
        Assert.Equal("0", _engine.Render("{Sum(Empty.V)}", TestKit.Context(data)));
        Assert.Equal("0", _engine.Render("{Count(Empty)}", TestKit.Context(data)));
    }

    [Fact]
    public void Count_without_arguments_uses_the_current_repeater_source()
    {
        var ctx = TestKit.Context(Data()) with { RowSource = "Items" };
        Assert.Equal("10", Render("{Count()}", ctx));
        var unresolved = new List<string>();
        Assert.Equal("", Render("{Count()}", null, unresolved));
        Assert.Single(unresolved);
    }

    [Fact]
    public void Unknown_sources_do_not_resolve()
    {
        var warnings = new List<string>();
        Assert.Equal("", Render("{Sum(Nope.Qty)}", null, warnings));
        Assert.Single(warnings);
    }

    [Fact]
    public void Row_fields_are_read_with_dot_source_or_plain_names()
    {
        var row = new Dictionary<string, object?> { ["Name"] = "Pen", ["Tax"] = "row-tax" };
        var ctx = TestKit.Context(Data()) with { Row = row, RowSource = "Items", Line = 3 };
        Assert.Equal("Pen", Render("{.Name}", ctx));
        Assert.Equal("Pen", Render("{Items.Name}", ctx));
        Assert.Equal("Pen", Render("{Name}", ctx));
        Assert.Equal("row-tax", Render("{Tax}", ctx));       // the row wins over a variable of the same name
        Assert.Equal("3", Render("{Line}", ctx));
        Assert.Equal("9", Render("{Tax}", TestKit.Context(Data())));
    }

    [Fact]
    public void Line_and_total_page_count_are_built_in()
    {
        Assert.Equal("1/4", _engine.Render("{PageNumber}/{TotalPageCount}", TestKit.Context(null, 1, 4)));
        var unresolved = new List<string>();
        Assert.Equal("", _engine.Render("{Line}", TestKit.Context(), unresolved));   // outside a row there is no line number
    }
}

public class BandLayoutTests
{
    // A4, 10 mm margins. Page header 12, page footer 8, report header 20, report footer 10.
    // Body top = 10 + 12 = 22, body bottom = 297 - 10 - 8 = 279.
    private readonly LayoutEngine _engine = TestKit.Layout();

    private static TextElement Text(string text, double x = 0, double y = 0, double w = 50, double h = 6) => new() { Text = text, X = x, Y = y, Width = w, Height = h };

    private static RepeaterElement Repeater(double y = 50, bool header = true, string source = "Items")
    {
        var rep = new RepeaterElement { X = 10, Y = y, Width = 190, DataSource = source };
        rep.Header = new Band { HeightMm = 8, Elements = header ? [Text("HEAD", 0, 0, 190, 8)] : [] };
        rep.Row = new Band { HeightMm = 7, Elements = [Text("{Name}", 0, 0, 100, 7), Text("{Line}", 100, 0, 20, 7), Text("{Qty}", 120, 0, 20, 7)] };
        return rep;
    }

    private static ReportDesign Design(RepeaterElement? rep = null, bool bands = true)
    {
        var d = new ReportDesign { Name = "t" };
        if (bands)
        {
            d.PageHeader = new Band { HeightMm = 12, Elements = [Text("PH")] };
            d.PageFooter = new Band { HeightMm = 8, Elements = [Text("PF {PageNumber}/{PageCount}", 0, 1)] };
            d.ReportHeader = new Band { HeightMm = 20, Elements = [Text("RH")] };
            d.ReportFooter = new Band { HeightMm = 10, Elements = [Text("RF")] };
        }
        if (rep is not null) d.Elements.Add(rep);
        return d;
    }

    private static ReportData Rows(int n) => new ReportData().AddDataSource("Items", TestKit.Rows(n));

    private static List<TextItem> Texts(LaidOutPage page) => page.Items.OfType<TextItem>().ToList();

    private static TextItem Find(LaidOutPage page, string text) => Texts(page).First(t => t.Lines.Count > 0 && t.Lines[0].Text == text);

    private static bool Has(LaidOutPage page, string text) => Texts(page).Any(t => t.Lines.Count > 0 && t.Lines[0].Text == text);

    [Fact]
    public void Page_header_and_footer_appear_on_every_page_at_their_positions()
    {
        var doc = _engine.Layout(Design(Repeater()), Rows(100));

        Assert.Equal(3, doc.Pages.Count);
        foreach (var page in doc.Pages)
        {
            var header = Find(page, "PH");
            Assert.Equal((10.0, 10.0), (header.XMm, header.YMm));            // left/top margin
            var footer = Find(page, "PF " + (doc.Pages.ToList().IndexOf(page) + 1) + "/3");
            Assert.Equal(279 + 1, footer.YMm, 6);                           // bottom margin 10 + footer 8 above the page edge, element Y 1
        }
    }

    [Fact]
    public void The_body_area_shrinks_by_the_page_header_and_footer()
    {
        // first page: floor((279 - 50 - 8) / 7) = 31 rows; next pages start below the page header: floor((279 - 22 - 8) / 7) = 35 rows
        var doc = _engine.Layout(Design(Repeater()), Rows(100));
        int RowsOn(LaidOutPage p) => Texts(p).Count(t => t.Lines.Count > 0 && t.Lines[0].Text.StartsWith("Item "));
        Assert.Equal((31, 35, 34), (RowsOn(doc.Pages[0]), RowsOn(doc.Pages[1]), RowsOn(doc.Pages[2])));
        Assert.Equal(22, Find(doc.Pages[1], "HEAD").YMm, 6);                 // the repeated header starts at the body top
    }

    [Fact]
    public void Report_header_prints_once_on_the_first_page_below_the_page_header()
    {
        var doc = _engine.Layout(Design(Repeater()), Rows(100));
        Assert.Equal(22, Find(doc.Pages[0], "RH").YMm, 6);
        Assert.False(Has(doc.Pages[1], "RH"));
        Assert.False(Has(doc.Pages[2], "RH"));
    }

    [Fact]
    public void Report_footer_prints_once_on_the_last_page_right_after_the_content()
    {
        var doc = _engine.Layout(Design(Repeater()), Rows(100));
        // last page: body top 22 + header 8 + 34 rows * 7 = 268
        Assert.Equal(268, Find(doc.Pages[2], "RF").YMm, 6);
        Assert.False(Has(doc.Pages[0], "RF"));
        Assert.False(Has(doc.Pages[1], "RF"));
    }

    [Fact]
    public void Report_footer_that_does_not_fit_moves_to_a_new_page()
    {
        var doc = _engine.Layout(Design(Repeater()), Rows(101));     // 31 + 35 + 35 rows: the last page is full to 275 mm
        Assert.Equal(4, doc.Pages.Count);
        Assert.Equal(22, Find(doc.Pages[3], "RF").YMm, 6);
        Assert.False(Has(doc.Pages[2], "RF"));
        Assert.True(Has(doc.Pages[3], "PH"));                            // it still gets the page header and footer
        Assert.True(Has(doc.Pages[3], "PF 4/4"));
    }

    [Fact]
    public void A_design_without_bands_behaves_like_before()
    {
        var doc = _engine.Layout(Design(Repeater(y: 10), bands: false), Rows(100));
        int RowsOn(LaidOutPage p) => Texts(p).Count(t => t.Lines.Count > 0 && t.Lines[0].Text.StartsWith("Item "));
        Assert.Equal((38, 38, 24), (RowsOn(doc.Pages[0]), RowsOn(doc.Pages[1]), RowsOn(doc.Pages[2])));
    }

    [Fact]
    public void Row_cells_read_the_row_and_the_line_number()
    {
        var doc = _engine.Layout(Design(Repeater(), bands: false), Rows(3));
        var texts = Texts(doc.Pages[0]).Where(t => t.Lines.Count > 0).Select(t => t.Lines[0].Text).ToList();
        Assert.Equal(new[] { "HEAD", "Item 1", "1", "1", "Item 2", "2", "2", "Item 3", "3", "3" }, texts);
    }

    [Fact]
    public void The_header_can_print_only_once()
    {
        var rep = Repeater();
        rep.RepeatHeaderOnEveryPage = false;
        var doc = _engine.Layout(Design(rep), Rows(100));
        Assert.Equal(1, doc.Pages.Count(p => Has(p, "HEAD")));
        Assert.True(Has(doc.Pages[0], "HEAD"));
    }

    [Fact]
    public void Footer_section_shows_totals_after_the_last_row()
    {
        var rep = Repeater();
        rep.Footer = new Band { HeightMm = 8, Elements = [Text("Total {Sum(Items.Qty)} of {Count()} items avg {Avg(Items.Qty):N1}", 0, 0, 190, 8)] };
        var doc = _engine.Layout(Design(rep, bands: false), Rows(10));
        Assert.True(Has(doc.Pages[0], "Total 55 of 10 items avg 5.5"));
        Assert.Equal(50 + 8 + 10 * 7, Find(doc.Pages[0], "Total 55 of 10 items avg 5.5").YMm, 6);
    }

    [Fact]
    public void Rows_grow_when_text_needs_more_lines_and_children_can_stretch_with_them()
    {
        var rep = new RepeaterElement { X = 10, Y = 20, Width = 100, DataSource = "T", Header = new Band { HeightMm = 0 } };
        var cell = new TextElement { Text = "{Note}", X = 0, Y = 0, Width = 20, Height = 7, CanGrow = true, WordWrap = true, FontFamily = "Helvetica", FontSize = 10 };
        var box = new RectangleElement { X = 20, Y = 0, Width = 10, Height = 7, GrowToHeight = true };
        rep.Row = new Band { HeightMm = 7, Elements = [cell, box] };
        var data = new ReportData().AddDataSource("T", new object[] { new { Note = "aaaa bbbb cccc dddd eeee ffff" }, new { Note = "x" } });

        var doc = _engine.Layout(new ReportDesign { Elements = [rep] }, data);
        var rects = doc.Pages[0].Items.OfType<RectItem>().ToList();
        var texts = Texts(doc.Pages[0]);

        // 3 lines of 10 pt at 120 % = 3 * 4.2333 mm + 2 mm padding
        double grown = 3 * Units.PtToMm(12) + 2;
        Assert.Equal(grown, texts[0].HeightMm, 6);
        Assert.Equal(grown, rects[0].HeightMm, 6);                       // the stretching rectangle follows the row
        Assert.Equal(20 + grown, texts[1].YMm, 6);                       // the next row starts below the grown one
        Assert.Equal(7, texts[1].HeightMm, 6);
    }

    [Fact]
    public void Zebra_fills_cells_without_a_fill_on_every_second_row()
    {
        var rep = Repeater();
        rep.ZebraColor = "#EEEEEE";
        var doc = _engine.Layout(Design(rep, bands: false), Rows(4));
        var fills = doc.Pages[0].Items.OfType<RectItem>().Where(r => r.Fill is not null).ToList();
        Assert.Equal(6, fills.Count);                                    // rows 2 and 4, three cells each
        Assert.All(fills, f => Assert.Equal(new RgbColor(0xEE, 0xEE, 0xEE), f.Fill));
    }

    [Fact]
    public void Content_designed_below_a_repeater_moves_down_with_the_data()
    {
        var rep = Repeater(y: 50);
        rep.Height = 30;                                                 // designed bottom = 80
        var below = new TextElement { Text = "BELOW", X = 10, Y = 90, Width = 50, Height = 6 };
        var above = new TextElement { Text = "ABOVE", X = 10, Y = 5, Width = 50, Height = 6 };
        var doc = _engine.Layout(new ReportDesign { Elements = [above, rep, below] }, Rows(3));

        // header 8 + 3 rows * 7 = 29 → the data ends at 79; BELOW keeps its 10 mm distance from the designed bottom
        Assert.Equal(5, Find(doc.Pages[0], "ABOVE").YMm, 6);
        Assert.Equal(79 + 10, Find(doc.Pages[0], "BELOW").YMm, 6);
    }

    [Fact]
    public void A_second_repeater_follows_the_first_across_pages()
    {
        var first = Repeater(y: 20);
        first.Height = 20;
        var second = Repeater(y: 60, source: "Other");
        second.Row.Elements = [Text("{Name}", 0, 0, 100, 7)];
        second.Header.Elements = [Text("HEAD2", 0, 0, 190, 8)];
        var data = Rows(40).AddDataSource("Other", TestKit.Rows(5));
        var doc = _engine.Layout(new ReportDesign { Elements = [first, second] }, data);

        var page = doc.Pages.Last();
        Assert.True(Has(page, "HEAD2"));
        double head2 = Find(page, "HEAD2").YMm, lastFirstRow = Texts(page).Where(t => t.Lines.Count > 0 && t.Lines[0].Text == "Item 40").Max(t => t.YMm);
        Assert.True(head2 > lastFirstRow, "the second data band starts after the end of the first");
    }

    [Fact]
    public void An_empty_source_prints_header_and_footer_and_a_missing_one_warns()
    {
        var rep = Repeater();
        rep.Footer = new Band { HeightMm = 8, Elements = [Text("TOTAL {Count()}", 0, 0, 100, 8)] };
        var empty = _engine.Layout(Design(rep, bands: false), new ReportData().AddDataSource("Items", Array.Empty<object>()));
        Assert.True(Has(empty.Pages[0], "HEAD"));
        Assert.True(Has(empty.Pages[0], "TOTAL 0"));
        Assert.Empty(empty.Warnings);

        var missing = _engine.Layout(Design(rep, bands: false), new ReportData());
        Assert.Contains("Data source 'Items' was not provided.", missing.Warnings);
    }

    [Fact]
    public void Table_columns_can_have_a_totals_row()
    {
        var table = TestKit.Table("Items", 20, ("Name", "Name"), ("Qty", "Qty"));
        table.Columns[0].Footer = "Total";
        table.Columns[1].Footer = "{Sum(Items.Qty)}";
        var doc = _engine.Layout(TestKit.Design(table), Rows(4));
        var last = Texts(doc.Pages[0]).Where(t => t.Lines.Count > 0).TakeLast(2).Select(t => t.Lines[0].Text).ToList();
        Assert.Equal(new[] { "Total", "10" }, last);
    }

    [Fact]
    public void Page_count_in_the_header_is_the_real_total()
    {
        var d = Design(Repeater(), bands: false);
        d.PageHeader = new Band { HeightMm = 8, Elements = [Text("Page {PageNumber} of {PageCount}")] };
        var doc = _engine.Layout(d, Rows(100));
        for (int p = 0; p < doc.Pages.Count; p++) Assert.True(Has(doc.Pages[p], $"Page {p + 1} of {doc.Pages.Count}"));
    }

    [Fact]
    public void Tables_inside_a_band_are_not_allowed_and_are_reported()
    {
        var d = Design(null);
        d.PageHeader!.Elements.Add(TestKit.Table("Items", 0, ("A", "Name")));
        var doc = _engine.Layout(d, Rows(1));
        Assert.Contains(doc.Warnings, w => w.Contains("only be placed in the body"));
    }
}

public class ElementLayoutV2Tests
{
    private readonly LayoutEngine _engine = TestKit.Layout();

    private static List<DrawItem> Items(ReportDesign d, ReportData? data = null) => TestKit.Layout().Layout(d, data ?? new ReportData()).Pages[0].Items;

    [Fact]
    public void Border_sides_become_lines_and_all_sides_one_stroked_rectangle()
    {
        var some = new TextElement { Text = "x", X = 10, Y = 10, Width = 30, Height = 10, Borders = BorderSides.Left | BorderSides.Bottom, BorderColor = "#FF0000" };
        var items = Items(TestKit.Design(some));
        Assert.Equal(2, items.OfType<LineItem>().Count());
        Assert.Empty(items.OfType<RectItem>());

        var all = new TextElement { Text = "x", X = 10, Y = 10, Width = 30, Height = 10, Borders = BorderSides.All, FillColor = "#EEEEEE" };
        var rect = Assert.Single(Items(TestKit.Design(all)).OfType<RectItem>());
        Assert.NotNull(rect.Stroke);
        Assert.NotNull(rect.Fill);

        var fillOnly = new TextElement { Text = "x", X = 10, Y = 10, Width = 30, Height = 10, FillColor = "#EEEEEE" };
        var fillRect = Assert.Single(Items(TestKit.Design(fillOnly)).OfType<RectItem>());
        Assert.Null(fillRect.Stroke);
    }

    [Fact]
    public void Rotated_text_swaps_its_box_around_the_centre()
    {
        var t = new TextElement { Text = "up", X = 20, Y = 30, Width = 10, Height = 40, Rotation = 90 };
        var item = Assert.IsType<TextItem>(Items(TestKit.Design(t)).Last());
        Assert.Equal(90, item.RotationDeg);
        Assert.Equal((40.0, 10.0), (item.WidthMm, item.HeightMm));                       // wrapped along the long side
        Assert.Equal((25.0, 50.0), (item.XMm + item.WidthMm / 2, item.YMm + item.HeightMm / 2));   // same centre as the element
    }

    [Fact]
    public void Direction_and_digits_reach_the_text()
    {
        var t = new TextElement { Text = "{N}", X = 10, Y = 10, Width = 40, Height = 8, Digits = DigitStyle.Persian, Direction = TextDirection.RightToLeft, HorizontalAlignment = HAlign.Right };
        var item = Assert.IsType<TextItem>(Items(TestKit.Design(t), new ReportData().AddVariable("N", 120)).Last());
        Assert.Equal("۱۲۰", item.Lines[0].Text);
        Assert.True(item.Lines[0].Runs![0].IsRightToLeft || item.Lines[0].Runs![0].Level == 2);
    }

    [Fact]
    public void Persian_and_chinese_text_use_embedded_fonts()
    {
        var items = Items(TestKit.Design(
            new TextElement { Text = "سلام", X = 10, Y = 10, Width = 40, Height = 8, FontFamily = "AReport Test Sans" },
            new TextElement { Text = "中文", X = 10, Y = 30, Width = 40, Height = 8, FontFamily = "Helvetica" }));
        var texts = items.OfType<TextItem>().ToList();
        Assert.All(texts, t => Assert.All(t.Lines[0].Runs!, r => Assert.False(r.Face.IsStandard)));
    }

    [Fact]
    public void Shapes_become_shape_items()
    {
        var s = new ShapeElement { Shape = ShapeKind.Star, X = 10, Y = 10, Width = 20, Height = 20, FillColor = "#FFFF00", StrokeColor = null, CornerRadiusMm = 2 };
        var item = Assert.IsType<ShapeItem>(Assert.Single(Items(TestKit.Design(s))));
        Assert.Equal(ShapeKind.Star, item.Kind);
        Assert.Equal(new RgbColor(255, 255, 0), item.Fill);
        Assert.Null(item.Stroke);
    }

    [Fact]
    public void A_qr_code_is_drawn_square_and_centred_inside_its_box_with_a_quiet_zone()
    {
        var b = new BarcodeElement { Symbology = BarcodeSymbology.QrCode, Content = "{Code}", X = 10, Y = 20, Width = 40, Height = 30, QuietZoneModules = 2 };
        var item = Assert.IsType<BarcodeItem>(Assert.Single(Items(TestKit.Design(b), new ReportData().AddVariable("Code", "HELLO"))));
        Assert.Equal(item.WidthMm, item.HeightMm, 9);
        double module = item.WidthMm / item.Matrix.Columns;
        Assert.Equal(30.0 / (item.Matrix.Columns + 4), module, 9);                    // limited by the height, quiet zone included
        Assert.Equal(10 + (40 - item.WidthMm) / 2, item.XMm, 9);
    }

    [Fact]
    public void Code_128_stretches_to_the_width_and_can_print_its_text()
    {
        var b = new BarcodeElement { Symbology = BarcodeSymbology.Code128, Content = "INV-1", X = 10, Y = 20, Width = 60, Height = 20, QuietZoneModules = 0, ShowText = true };
        var items = Items(TestKit.Design(b));
        var bars = Assert.IsType<BarcodeItem>(items[0]);
        Assert.Equal(60, bars.WidthMm, 9);
        Assert.Equal(20 - 3.6, bars.HeightMm, 9);
        var text = Assert.IsType<TextItem>(items[1]);
        Assert.Equal("INV-1", text.Lines[0].Text);

        b.ShowText = false;
        Assert.Single(Items(TestKit.Design(b)));
    }

    [Fact]
    public void Barcode_problems_are_warnings_and_draw_nothing()
    {
        var empty = new BarcodeElement { Content = "{Missing}", Name = "bc" };
        var doc = _engine.Layout(TestKit.Design(empty), new ReportData());
        Assert.Empty(doc.Pages[0].Items);
        Assert.Contains(doc.Warnings, w => w.Contains("has no content"));

        var bad = new BarcodeElement { Symbology = BarcodeSymbology.Code128, Content = "é", Name = "bc2" };
        doc = _engine.Layout(TestKit.Design(bad), new ReportData());
        Assert.Contains(doc.Warnings, w => w.Contains("printable ASCII"));

        var unknownLevel = new BarcodeElement { Content = "x", ErrorCorrection = "Ultra" };
        Assert.Single(_engine.Layout(TestKit.Design(unknownLevel), new ReportData()).Pages[0].Items);   // falls back to Medium
    }

    [Fact]
    public void Dictionary_defaults_fill_in_missing_variables_and_the_caller_wins()
    {
        var d = TestKit.Design(new TextElement { Text = "{Company}|{Tax:N1}|{Since:yyyy}|{Flag}", X = 10, Y = 10, Width = 120, Height = 8 });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "Company", DefaultValue = "Acme" });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "Tax", Type = VariableType.Number, DefaultValue = "9" });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "Since", Type = VariableType.Date, DefaultValue = "2020-05-01" });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "Flag", Type = VariableType.Boolean, DefaultValue = "true" });

        string Rendered(ReportData data) => Assert.IsType<TextItem>(_engine.Layout(d, data).Pages[0].Items.Last()).Lines[0].Text;
        Assert.Equal("Acme|9.0|2020|True", Rendered(new ReportData()));
        Assert.Equal("Other|9.0|2020|True", Rendered(new ReportData().AddVariable("Company", "Other")));
    }

    [Fact]
    public void Images_stored_in_the_dictionary_can_be_used_by_name()
    {
        var png = TestImages.Png(4, 2, 2, (_, _) => [1, 2, 3]);
        var d = TestKit.Design(new ImageElement { ImageKey = "logo", X = 10, Y = 10, Width = 20, Height = 20 });
        d.Dictionary.Images.Add(new ImageResource { Name = "logo", Base64 = Convert.ToBase64String(png) });

        var doc = _engine.Layout(d, new ReportData());
        Assert.Single(doc.Pages[0].Items.OfType<ImageItem>());
        Assert.Empty(doc.Warnings);

        var supplied = _engine.Layout(d, new ReportData().AddImage("logo", TestImages.Jpeg(30, 30)));
        Assert.Equal(30, supplied.Pages[0].Items.OfType<ImageItem>().Single().Image.WidthPx);   // the caller's image wins
    }

    [Fact]
    public void Layout_does_not_change_the_callers_data()
    {
        var data = new ReportData();
        var d = TestKit.Design(new TextElement { Text = "{A}" });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "A", DefaultValue = "x" });
        _engine.Layout(d, data);
        Assert.False(data.TryGetVariable("A", out _));
    }
}
