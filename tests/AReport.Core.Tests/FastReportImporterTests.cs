using System.IO.Compression;
using System.Text;
using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Import;
using AReport.Layout;
using AReport.Model;
using AReport.Services;

namespace AReport.Core.Tests;

public class FastReportImporterTests
{
    private readonly FastReportImporter _importer = new();

    // 1 millimetre = 3.78 FastReport units, so a 190 mm wide band is 718.2 units wide.
    private const string W = "718.2";

    private static string Frx(string bands, string pageAttributes = "", string dictionary = "", string root = "") => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Report ScriptLanguage="CSharp" ReportInfo.Created="01/01/2026 10:00:00" {root}>
          <Dictionary>{dictionary}</Dictionary>
          <ReportPage Name="Page1" {pageAttributes}>{bands}</ReportPage>
        </Report>
        """;

    private static string Text(string attributes) => $"""<TextObject {(attributes.Contains("Name=") ? "" : "Name=\"Text1\" ")}Width="94.5" Height="18.9" {attributes}/>""";

    private static string Title(string children, string attributes = "") => $"""<ReportTitleBand Name="ReportTitle1" Width="{W}" Height="37.8" {attributes}>{children}</ReportTitleBand>""";

    private ImportResult Import(string xml) => _importer.Import(xml);

    private static TextElement ImportedText(ImportResult result, int index = 0) =>
        Assert.IsType<TextElement>(result.Design.ReportHeader!.Elements[index]);

    private ImportResult ImportText(string attributes, string dictionary = "") => Import(Frx(Title(Text(attributes)), dictionary: dictionary));

    // ---------- files ----------

    [Theory]
    [InlineData("not xml at all")]
    [InlineData("<html/>")]
    [InlineData("<StiSerializer/>")]
    public void Files_that_are_not_fast_reports_are_rejected(string content) =>
        Assert.Throws<ReportException>(() => _importer.Import(content));

    [Fact]
    public void A_report_without_a_page_is_rejected() =>
        Assert.Throws<ReportException>(() => _importer.Import("<Report><Dictionary/></Report>"));

    [Fact]
    public void An_inherited_report_is_rejected_with_a_clear_reason()
    {
        var ex = Assert.Throws<ReportException>(() => _importer.Import("""<inherited BaseReport="Base.frx"><ReportPage Name="Page1"/></inherited>"""));
        Assert.Contains("inherited", ex.Message);
        Assert.Contains("Base.frx", ex.Message);
    }

    [Fact]
    public void A_byte_order_mark_is_ignored() =>
        Assert.Equal("Demo", _importer.Import("\uFEFF" + Frx(""), "Demo").Design.Name);

    [Fact]
    public void Files_are_read_from_disk_including_compressed_ones()
    {
        var folder = Path.Combine(Path.GetTempPath(), "areport-frx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var plain = Path.Combine(folder, "Invoice.frx");
            File.WriteAllText(plain, Frx(Title(Text("Text=\"Hello\""))));
            Assert.Equal("Invoice", _importer.ImportFile(plain).Design.Name);

            var packed = Path.Combine(folder, "Packed.frx");
            using (var file = File.Create(packed))
            using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
                gzip.Write(Encoding.UTF8.GetBytes(Frx(Title(Text("Text=\"Hello\"")))));
            var result = _importer.ImportFile(packed);
            Assert.Equal("Packed", result.Design.Name);
            Assert.Equal("Hello", ImportedText(result).Text);

            var damaged = Path.Combine(folder, "Damaged.frx");
            File.WriteAllBytes(damaged, [0x1F, 0x8B, 0x08, 0x00, 1, 2, 3, 4, 5]);
            Assert.Throws<ReportException>(() => _importer.ImportFile(damaged));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---------- page ----------

    [Fact]
    public void The_page_defaults_are_a4_portrait_with_10_mm_margins()
    {
        var page = Import(Frx("")).Design.Page;
        Assert.Equal((210.0, 297.0), (page.WidthMm, page.HeightMm));
        Assert.Equal((10.0, 10.0, 10.0, 10.0), (page.MarginLeftMm, page.MarginTopMm, page.MarginRightMm, page.MarginBottomMm));
    }

    [Fact]
    public void Paper_size_and_margins_are_millimetres_as_saved()
    {
        var page = Import(Frx("", """Landscape="true" PaperWidth="297" PaperHeight="210" LeftMargin="5" TopMargin="6" RightMargin="7" BottomMargin="8" """)).Design.Page;
        Assert.Equal((297.0, 210.0), (page.WidthMm, page.HeightMm));
        Assert.Equal((5.0, 6.0, 7.0, 8.0), (page.MarginLeftMm, page.MarginTopMm, page.MarginRightMm, page.MarginBottomMm));
    }

    [Fact]
    public void Page_features_that_are_not_supported_are_reported()
    {
        var messages = Import(Frx("", """Watermark.Enabled="true" Columns.Count="2" MirrorMargins="true" UnlimitedHeight="true" StartOnOddPage="true" """)).Messages;
        Assert.Contains(messages, m => m.Text.Contains("watermark"));
        Assert.Contains(messages, m => m.Text.Contains("several columns"));
        Assert.Contains(messages, m => m.Text.Contains("mirrors its margins"));
        Assert.Contains(messages, m => m.Text.Contains("unlimited height"));
        Assert.Contains(messages, m => m.Text.Contains("odd page"));
        Assert.All(messages, m => Assert.Equal(ImportSeverity.Warning, m.Severity));
    }

    [Fact]
    public void A_plain_report_imports_without_messages() =>
        Assert.Empty(Import(Frx(Title(Text("Text=\"Hello\"")))).Messages);

    // ---------- bands ----------

    [Fact]
    public void Singleton_bands_map_to_their_slots_with_millimetre_heights()
    {
        string bands = Title(Text("Text=\"title\""))
            + $"""<PageHeaderBand Name="PageHeader1" Top="41.8" Width="{W}" Height="18.9">{Text("Text=\"ph\"")}</PageHeaderBand>"""
            + $"""<ReportSummaryBand Name="ReportSummary1" Top="200" Width="{W}" Height="37.8">{Text("Text=\"sum\"")}</ReportSummaryBand>"""
            + $"""<PageFooterBand Name="PageFooter1" Top="250" Width="{W}" Height="18.9">{Text("Text=\"pf\"")}</PageFooterBand>""";

        var design = Import(Frx(bands)).Design;

        Assert.Equal(10.0, design.ReportHeader!.HeightMm, 2);
        Assert.Equal(5.0, design.PageHeader!.HeightMm, 2);
        Assert.Equal(10.0, design.ReportFooter!.HeightMm, 2);
        Assert.Equal(5.0, design.PageFooter!.HeightMm, 2);
        Assert.Equal("title", Assert.IsType<TextElement>(Assert.Single(design.ReportHeader.Elements)).Text);
        Assert.Equal("sum", Assert.IsType<TextElement>(Assert.Single(design.ReportFooter.Elements)).Text);
    }

    [Fact]
    public void A_second_band_for_the_same_slot_is_skipped_with_a_warning()
    {
        var result = Import(Frx(Title(Text("Text=\"one\"")) + Title(Text("Text=\"two\""))));
        Assert.Equal("one", ImportedText(result).Text);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("report header"));
    }

    [Fact]
    public void A_child_band_prints_under_its_parent_and_makes_the_band_taller()
    {
        string child = $"""<ChildBand Name="Child1" Top="37.8" Width="{W}" Height="18.9">{Text("Text=\"under\" Top=\"3.78\"")}</ChildBand>""";
        var design = Import(Frx(Title(Text("Text=\"over\"") + child))).Design;

        Assert.Equal(15.0, design.ReportHeader!.HeightMm, 2);              // 37.8 + 18.9 units
        var under = design.ReportHeader.Elements.OfType<TextElement>().Single(t => t.Text == "under");
        Assert.Equal(11.0, under.Y, 2);                                    // below the 10 mm parent, plus its own 1 mm offset
    }

    [Fact]
    public void A_band_fill_becomes_a_rectangle_behind_the_objects_and_a_hidden_band_is_skipped()
    {
        var result = Import(Frx(Title(Text("Text=\"x\""), "Fill.Color=\"WhiteSmoke\"")
            + $"""<PageFooterBand Name="Hidden" Width="{W}" Height="18.9" Visible="false">{Text("Text=\"hidden\"")}</PageFooterBand>"""));

        var shape = Assert.IsType<ShapeElement>(result.Design.ReportHeader!.Elements[0]);
        Assert.Equal(("#F5F5F5", null), (shape.FillColor, shape.StrokeColor));
        Assert.Equal(190.0, shape.Width, 2);
        Assert.True(shape.GrowToHeight);
        Assert.IsType<TextElement>(result.Design.ReportHeader.Elements[1]);
        Assert.Null(result.Design.PageFooter);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("hidden"));
    }

    [Fact]
    public void Unsupported_bands_and_band_options_are_reported()
    {
        string bands = $"""<OverlayBand Name="Overlay1" Width="{W}" Height="20"/>"""
            + Title(Text("Text=\"x\""), "StartNewPage=\"true\" PrintOnBottom=\"true\"");
        var messages = Import(Frx(bands)).Messages;

        Assert.Contains(messages, m => m.Text.Contains("Overlay1") && m.Text.Contains("not supported"));
        Assert.Contains(messages, m => m.Text.Contains("StartNewPage"));
        Assert.Contains(messages, m => m.Text.Contains("PrintOnBottom"));
    }

    [Fact]
    public void Objects_placed_directly_on_a_page_are_reported_not_lost_silently() =>
        Assert.Contains(Import(Frx(Text("Name=\"Loose\" Text=\"x\""))).Messages, m => m.Text.Contains("directly on the page"));

    // ---------- text ----------

    [Fact]
    public void Text_position_size_and_defaults_are_converted()
    {
        var result = Import(Frx(Title(Text("Left=\"37.8\" Top=\"3.78\" Text=\"Hello\""))));
        var text = ImportedText(result);

        Assert.Equal("Text1", text.Name);
        Assert.Equal((10.0, 1.0, 25.0, 5.0), (text.X, text.Y, text.Width, text.Height));
        Assert.Equal("Hello", text.Text);
        Assert.Equal(("Arial", 10.0), (text.FontFamily, text.FontSize));      // FastReport's default font
        Assert.Equal("#000000", text.Color);
        Assert.Null(text.FillColor);
        Assert.Equal((HAlign.Left, VAlign.Top), (text.HorizontalAlignment, text.VerticalAlignment));
        Assert.True(text.WordWrap);
        Assert.False(text.CanGrow);
        Assert.Equal(BorderSides.None, text.Borders);
    }

    [Theory]
    [InlineData("Segoe UI, 9pt", "Segoe UI", 9.0, false, false)]
    [InlineData("Tahoma, 14pt, style=Bold", "Tahoma", 14.0, true, false)]
    [InlineData("Arial Narrow, 8.5pt, style=Bold, Italic", "Arial Narrow", 8.5, true, true)]
    [InlineData("Times New Roman, 16px", "Times New Roman", 12.0, false, false)]
    [InlineData("Courier New", "Courier New", 10.0, false, false)]
    public void Fonts_are_parsed(string font, string family, double size, bool bold, bool italic)
    {
        var text = ImportedText(ImportText($"Text=\"x\" Font=\"{font}\""));
        Assert.Equal((family, size, bold, italic), (text.FontFamily, text.FontSize, text.Bold, text.Italic));
    }

    [Fact]
    public void Underline_and_strikeout_are_reported_as_omitted()
    {
        var result = ImportText("Name=\"T\" Text=\"x\" Font=\"Arial, 10pt, style=Underline\"");
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("'T'") && m.Text.Contains("Underline"));
    }

    [Theory]
    [InlineData("Firebrick", "#B22222")]
    [InlineData("WhiteSmoke", "#F5F5F5")]
    [InlineData("110, 145, 190", "#6E91BE")]
    [InlineData("255, 110, 145, 190", "#6E91BE")]
    [InlineData("0, 110, 145, 190", null)]               // alpha 0: fully transparent
    [InlineData("Transparent", null)]
    [InlineData("#FFAA00", "#FFAA00")]
    [InlineData("not a colour", null)]
    public void Colours_come_from_names_or_numbers(string value, string? expected)
    {
        var text = ImportedText(ImportText($"Text=\"x\" Fill.Color=\"{value}\""));
        Assert.Equal(expected, text.FillColor);
    }

    [Fact]
    public void Text_colour_alignment_wrapping_direction_and_padding_are_converted()
    {
        var text = ImportedText(ImportText("Text=\"x\" TextFill.Color=\"Red\" HorzAlign=\"Right\" VertAlign=\"Center\" WordWrap=\"false\" CanGrow=\"true\" RightToLeft=\"true\" Padding=\"7.56, 0, 7.56, 0\""));

        Assert.Equal("#FF0000", text.Color);
        Assert.Equal((HAlign.Right, VAlign.Middle), (text.HorizontalAlignment, text.VerticalAlignment));
        Assert.False(text.WordWrap);
        Assert.True(text.CanGrow);
        Assert.Equal(TextDirection.RightToLeft, text.Direction);
        Assert.Equal(1.0, text.PaddingMm, 2);       // the average of the four paddings, in mm
    }

    [Fact]
    public void Justified_text_is_aligned_left_with_a_note_and_rotation_is_kept_with_a_note()
    {
        var result = ImportText("Name=\"R\" Text=\"x\" HorzAlign=\"Justify\" Angle=\"90\"");
        var text = ImportedText(result);

        Assert.Equal(HAlign.Left, text.HorizontalAlignment);
        Assert.Equal(90, text.Rotation);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("Justified"));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("'R'") && m.Text.Contains("rotated"));
    }

    [Fact]
    public void Borders_have_sides_colour_and_width()
    {
        var text = ImportedText(ImportText("Text=\"x\" Border.Lines=\"Left, Bottom\" Border.Color=\"DimGray\" Border.Width=\"3.78\""));
        Assert.Equal(BorderSides.Left | BorderSides.Bottom, text.Borders);
        Assert.Equal("#696969", text.BorderColor);
        Assert.Equal(1.0, text.BorderWidthMm, 2);

        Assert.Equal(BorderSides.All, ImportedText(ImportText("Text=\"x\" Border.Lines=\"All\"")).Borders);
    }

    [Fact]
    public void Conditional_formatting_html_text_and_hyperlinks_are_reported_not_applied()
    {
        string highlight = """<TextObject Name="Price" Width="94.5" Height="18.9" Text="x"><Highlight><Condition Expression="Value &gt; 10" Fill.Color="Red" ApplyFill="true"/></Highlight></TextObject>""";
        var conditional = Import(Frx(Title(highlight)));
        Assert.Contains(conditional.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("'Price'") && m.Text.Contains("Highlight"));

        Assert.Contains(ImportText("Name=\"H\" Text=\"x\" TextRenderType=\"HtmlTags\"").Messages, m => m.Text.Contains("'H'") && m.Text.Contains("HtmlTags"));
        Assert.Contains(ImportText("Text=\"x\" Hyperlink.Value=\"https://example.com\"").Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("Hyperlinks"));
    }

    [Fact]
    public void Hidden_and_non_printable_objects_are_skipped_with_a_note()
    {
        var result = Import(Frx(Title(Text("Name=\"A\" Text=\"a\" Visible=\"false\"") + Text("Name=\"B\" Text=\"b\" Printable=\"false\"") + Text("Name=\"C\" Text=\"c\""))));
        Assert.Equal("c", Assert.IsType<TextElement>(Assert.Single(result.Design.ReportHeader!.Elements)).Text);
        Assert.Equal(2, result.Messages.Count(m => m.Severity == ImportSeverity.Info));
    }

    [Fact]
    public void Objects_in_a_container_are_placed_relative_to_it()
    {
        string container = $"""<ContainerObject Name="Box1" Left="37.8" Top="37.8" Width="200" Height="100">{Text("Left=\"3.78\" Top=\"3.78\" Text=\"inside\"")}</ContainerObject>""";
        var text = ImportedText(Import(Frx(Title(container))));
        Assert.Equal((11.0, 11.0), (text.X, text.Y));
    }

    // ---------- expressions ----------

    [Theory]
    [InlineData("[Orders.Customer]", "{Orders.Customer}")]
    [InlineData("Name: [Orders.Customer] ([Orders.Id])", "Name: {Orders.Customer} ({Orders.Id})")]
    [InlineData("[Page#] / [TotalPages#]", "{PageNumber} / {PageCount}")]
    [InlineData("[Page]", "{PageNumber}")]
    [InlineData("[PageN]", "Page {PageNumber}")]
    [InlineData("[PageNofM]", "Page {PageNumber} of {PageCount}")]
    [InlineData("[Date]", "{Now:d}")]
    [InlineData("[Time]", "{Now:t}")]
    [InlineData("[Row#]. [Orders.Customer]", "{Line}. {Orders.Customer}")]
    [InlineData("[Title]", "{Title}")]
    [InlineData("100% {sure} [Title]", "100% {{sure}} {Title}")]
    [InlineData("a [unbalanced", "a [unbalanced")]
    public void Bracket_expressions_become_placeholders(string source, string expected) =>
        Assert.Equal(expected, ImportedText(ImportText($"Text=\"{source}\"")).Text);

    [Fact]
    public void Names_with_spaces_stay_as_they_are()
    {
        const string dictionary = """<TableDataSource Name="Order Details"><Column Name="Unit Price" DataType="System.Decimal"/></TableDataSource>""";
        Assert.Equal("{Order Details.Unit Price}", ImportedText(ImportText("Text=\"[Order Details.Unit Price]\"", dictionary)).Text);
    }

    [Fact]
    public void An_alias_is_the_name_used_in_the_design()
    {
        const string dictionary = """<BusinessObjectDataSource Name="Products1" Alias="Products"><Column Name="Name" DataType="System.String"/></BusinessObjectDataSource>""";
        var result = ImportText("Text=\"[Products1.Name] / [Products.Name]\"", dictionary);

        Assert.Equal("{Products.Name} / {Products.Name}", ImportedText(result).Text);
        Assert.Equal("Products", Assert.Single(result.Design.Dictionary.DataSources).Name);
    }

    [Theory]
    [InlineData("[[Orders.Customer].Substring(0, 1)]")]
    [InlineData("[[Orders.Price] * 2]")]
    [InlineData("[Orders.Price + 1]")]
    [InlineData("[Engine.GetBookmarkPage([Cat.Name])]")]
    public void Expressions_that_are_not_a_single_field_are_kept_as_text_and_reported(string source)
    {
        var result = ImportText($"Text=\"{source}\"");
        Assert.Equal(source.Replace("{", "{{").Replace("}", "}}"), ImportedText(result).Text);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("cannot be converted"));
    }

    [Fact]
    public void A_field_that_goes_through_a_relation_is_reported()
    {
        const string dictionary = """<TableDataSource Name="Orders"><Column Name="OrderID" DataType="System.Int32"/></TableDataSource>""";
        var result = ImportText("Text=\"[Orders.Customers.CompanyName]\"", dictionary);
        Assert.Equal("{Orders.Customers.CompanyName}", ImportedText(result).Text);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("data relation") && m.Text.Contains("Customers"));
    }

    [Fact]
    public void Text_that_does_not_allow_expressions_keeps_its_brackets_and_braces()
    {
        var text = ImportedText(ImportText("Text=\"[Not.A.Field] {x}\" AllowExpressions=\"false\""));
        Assert.Equal("[Not.A.Field] {{x}}", text.Text);
    }

    [Theory]
    [InlineData("Currency", "", "{Orders.Price:C2}")]
    [InlineData("Currency", "Format.DecimalDigits=\"0\"", "{Orders.Price:C0}")]
    [InlineData("Number", "Format.DecimalDigits=\"1\"", "{Orders.Price:N1}")]
    [InlineData("Percent", "", "{Orders.Price:P2}")]
    [InlineData("Date", "", "{Orders.Price:d}")]
    [InlineData("Date", "Format.Format=\"dd/MM/yyyy\"", "{Orders.Price:dd/MM/yyyy}")]
    [InlineData("Time", "", "{Orders.Price:t}")]
    [InlineData("Custom", "Format.Format=\"0.000\"", "{Orders.Price:0.000}")]
    [InlineData("General", "", "{Orders.Price}")]
    public void Number_and_date_formats_are_applied_to_a_single_field(string format, string extra, string expected) =>
        Assert.Equal(expected, ImportedText(ImportText($"Text=\"[Orders.Price]\" Format=\"{format}\" {extra}")).Text);

    [Fact]
    public void A_format_is_not_applied_to_text_with_several_parts() =>
        Assert.Equal("Total: {Orders.Price}", ImportedText(ImportText("Text=\"Total: [Orders.Price]\" Format=\"Currency\"")).Text);

    [Fact]
    public void An_unknown_format_is_noted_and_ignored()
    {
        var result = ImportText("Text=\"[Orders.Price]\" Format=\"Fancy\"");
        Assert.Equal("{Orders.Price}", ImportedText(result).Text);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("Fancy"));
    }

    // ---------- styles ----------

    [Fact]
    public void A_named_style_supplies_what_the_object_does_not_set_unless_it_does_not_apply_it()
    {
        const string styles = """
            <Styles>
              <Style Name="Header" Fill.Color="DarkSeaGreen" TextFill.Color="White" Font="Tahoma, 12pt, style=Bold" ApplyBorder="false" Border.Lines="All" />
              <Style Name="Plain" ApplyFill="false" Fill.Color="Red" />
            </Styles>
            """;
        string xml = $"""
            <Report><Dictionary/>{styles}<ReportPage Name="Page1">
              <ReportTitleBand Name="T" Width="{W}" Height="37.8">
                <TextObject Name="A" Width="94.5" Height="18.9" Text="a" Style="Header"/>
                <TextObject Name="B" Width="94.5" Height="18.9" Text="b" Style="Header" Fill.Color="Yellow"/>
                <TextObject Name="C" Width="94.5" Height="18.9" Text="c" Style="Plain"/>
              </ReportTitleBand></ReportPage></Report>
            """;

        var elements = Import(xml).Design.ReportHeader!.Elements.Cast<TextElement>().ToList();

        Assert.Equal(("#8FBC8F", "#FFFFFF", "Tahoma", 12.0, true), (elements[0].FillColor, elements[0].Color, elements[0].FontFamily, elements[0].FontSize, elements[0].Bold));
        Assert.Equal(BorderSides.None, elements[0].Borders);             // the style says not to apply its border
        Assert.Equal("#FFFF00", elements[1].FillColor);                  // the object's own value wins
        Assert.Null(elements[2].FillColor);                              // ApplyFill="false"
    }

    // ---------- pictures ----------

    private static string Png() => Convert.ToBase64String(TestImages.Png(4, 4, 2, (x, y) => [(byte)(x * 60), (byte)(y * 60), 90]));

    [Fact]
    public void An_embedded_picture_is_kept_and_its_size_mode_chooses_the_fit()
    {
        string pictures = $"""
            <PictureObject Name="Logo" Left="37.8" Top="3.78" Width="94.5" Height="75.6" Image="{Png()}" SizeMode="StretchImage"/>
            <PictureObject Name="Zoomed" Width="94.5" Height="75.6" Image="{Png()}" SizeMode="Zoom"/>
            """;
        var design = Import(Frx(Title(pictures))).Design;

        var logo = Assert.IsType<ImageElement>(design.ReportHeader!.Elements[0]);
        Assert.Equal(("Logo", 10.0, 1.0, 25.0, 20.0), (logo.Name, logo.X, logo.Y, logo.Width, logo.Height));
        Assert.Equal(ImageFit.Stretch, logo.Fit);
        Assert.Equal(Png(), logo.EmbeddedImageBase64);
        Assert.Equal(ImageFit.Contain, Assert.IsType<ImageElement>(design.ReportHeader.Elements[1]).Fit);
    }

    [Fact]
    public void Pictures_that_cannot_be_embedded_are_skipped_and_say_why()
    {
        string pictures = $"""
            <PictureObject Name="Bound" Width="10" Height="10" DataColumn="Categories.Picture"/>
            <PictureObject Name="Linked" Width="10" Height="10" ImageLocation="https://example.com/logo.png"/>
            <PictureObject Name="Empty" Width="10" Height="10"/>
            <PictureObject Name="Broken" Width="10" Height="10" Image="***not base64***"/>
            <PictureObject Name="Odd" Width="10" Height="10" Image="{Convert.ToBase64String("RIFF....WEBPVP8 "u8.ToArray())}"/>
            """;
        var result = Import(Frx(Title(pictures)));

        Assert.Empty(result.Design.ReportHeader!.Elements);
        Assert.Contains(result.Messages, m => m.Text.Contains("'Bound'") && m.Text.Contains("Categories.Picture") && m.Text.Contains("ImageKey"));
        Assert.Contains(result.Messages, m => m.Text.Contains("'Linked'") && m.Text.Contains("example.com"));
        Assert.Contains(result.Messages, m => m.Text.Contains("'Empty'") && m.Text.Contains("no picture data"));
        Assert.Contains(result.Messages, m => m.Text.Contains("'Broken'") && m.Text.Contains("invalid"));
        Assert.Contains(result.Messages, m => m.Text.Contains("'Odd'") && m.Text.Contains("Unsupported image format"));
    }

    [Fact]
    public void A_gif_picture_imports_because_gif_is_supported()
    {
        string gif = Convert.ToBase64String(TestImages.Gif(3, 2, [255, 0, 0, 0, 0, 255], (x, _) => x % 2));
        var result = Import(Frx(Title($"""<PictureObject Name="G" Width="10" Height="10" Image="{gif}"/>""")));
        Assert.IsType<ImageElement>(Assert.Single(result.Design.ReportHeader!.Elements));
        Assert.Empty(result.Messages);
    }

    // ---------- lines and shapes ----------

    private static LineElement ImportedLine(string attributes) => Assert.IsType<LineElement>(Assert.Single(
        new FastReportImporter().Import(Frx(Title($"""<LineObject Name="L" Left="37.8" Top="37.8" {attributes}/>"""))).Design.ReportHeader!.Elements));

    [Fact]
    public void A_line_without_a_diagonal_is_horizontal_or_vertical()
    {
        var horizontal = ImportedLine("Width=\"189\"");
        Assert.Equal((10.0, 10.0, 50.0, 0.0), (horizontal.X, horizontal.Y, horizontal.Width, horizontal.Height));

        var vertical = ImportedLine("Height=\"189\"");
        Assert.Equal((10.0, 10.0, 0.0, 50.0), (vertical.X, vertical.Y, vertical.Width, vertical.Height));

        var backwards = ImportedLine("Width=\"-189\"");                       // drawn right to left
        Assert.Equal((-40.0, 10.0, 50.0, 0.0), (backwards.X, backwards.Y, backwards.Width, backwards.Height));
    }

    [Fact]
    public void A_diagonal_line_that_runs_down_and_to_the_right_is_kept_whichever_way_it_was_drawn()
    {
        var down = ImportedLine("Width=\"94.5\" Height=\"94.5\" Diagonal=\"true\"");
        Assert.Equal((10.0, 10.0, 25.0, 25.0), (down.X, down.Y, down.Width, down.Height));

        var reversed = ImportedLine("Width=\"-94.5\" Height=\"-94.5\" Diagonal=\"true\"");   // same segment, other end first
        Assert.Equal((-15.0, -15.0, 25.0, 25.0), (reversed.X, reversed.Y, reversed.Width, reversed.Height));
    }

    [Fact]
    public void A_diagonal_that_runs_up_and_to_the_right_is_skipped_and_reported()
    {
        var result = Import(Frx(Title("""<LineObject Name="Up" Left="0" Top="100" Width="94.5" Height="-94.5" Diagonal="true"/>""")));
        Assert.Empty(result.Design.ReportHeader!.Elements);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("'Up'") && m.Text.Contains("bottom left"));
    }

    [Fact]
    public void Line_colour_width_and_end_caps()
    {
        var line = ImportedLine("Width=\"189\" Border.Color=\"Red\" Border.Width=\"7.56\"");
        Assert.Equal(("#FF0000", 2.0), (line.StrokeColor, line.StrokeWidthMm));

        var arrow = Import(Frx(Title("""<LineObject Name="A" Width="94.5" EndCap.Style="Arrow"/>""")));
        Assert.Contains(arrow.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("'A'") && m.Text.Contains("end cap"));
    }

    [Theory]
    [InlineData("", ShapeKind.Rectangle)]
    [InlineData("Shape=\"Rectangle\"", ShapeKind.Rectangle)]
    [InlineData("Shape=\"RoundRectangle\"", ShapeKind.RoundedRectangle)]
    [InlineData("Shape=\"Ellipse\"", ShapeKind.Ellipse)]
    [InlineData("Shape=\"Triangle\"", ShapeKind.Triangle)]
    [InlineData("Shape=\"Diamond\"", ShapeKind.Diamond)]
    public void Shapes_are_converted(string attributes, ShapeKind expected)
    {
        var shape = Assert.IsType<ShapeElement>(Assert.Single(Import(Frx(Title($"""<ShapeObject Name="S" Width="189" Height="94.5" {attributes} Fill.Color="Gold" Border.Color="Navy"/>"""))).Design.ReportHeader!.Elements));
        Assert.Equal((expected, "#FFD700", "#000080", 50.0, 25.0), (shape.Shape, shape.FillColor, shape.StrokeColor, shape.Width, shape.Height));
    }

    [Fact]
    public void A_rounded_rectangle_keeps_its_curve_within_the_shape()
    {
        var curved = Assert.IsType<ShapeElement>(Assert.Single(Import(Frx(Title("""<ShapeObject Name="R" Width="189" Height="94.5" Shape="RoundRectangle" Curve="18.9"/>"""))).Design.ReportHeader!.Elements));
        Assert.Equal(5.0, curved.CornerRadiusMm, 2);

        var huge = Assert.IsType<ShapeElement>(Assert.Single(Import(Frx(Title("""<ShapeObject Name="R" Width="37.8" Height="37.8" Shape="RoundRectangle" Curve="3780"/>"""))).Design.ReportHeader!.Elements));
        Assert.Equal(5.0, huge.CornerRadiusMm, 2);
    }

    [Fact]
    public void A_shape_with_a_transparent_border_has_no_outline()
    {
        var shape = Assert.IsType<ShapeElement>(Assert.Single(Import(Frx(Title("""<ShapeObject Name="S" Width="37.8" Height="37.8" Border.Color="Transparent"/>"""))).Design.ReportHeader!.Elements));
        Assert.Null(shape.StrokeColor);
    }

    // ---------- barcodes ----------

    [Theory]
    [InlineData("QR Code", BarcodeSymbology.QrCode, false)]
    [InlineData("Data Matrix", BarcodeSymbology.DataMatrix, false)]
    [InlineData("Code128", BarcodeSymbology.Code128, false)]
    [InlineData("Code128 A", BarcodeSymbology.Code128, false)]
    [InlineData("Code39", BarcodeSymbology.Code39, false)]
    [InlineData("Code39 Extended", BarcodeSymbology.Code39, true)]
    [InlineData("EAN13", BarcodeSymbology.Ean13, false)]
    [InlineData("EAN8", BarcodeSymbology.Ean8, false)]
    [InlineData("UPC-A", BarcodeSymbology.UpcA, false)]
    [InlineData("2/5 Interleaved", BarcodeSymbology.Itf, false)]
    [InlineData("ITF-14", BarcodeSymbology.Itf, false)]
    [InlineData("PDF417", BarcodeSymbology.Code128, true)]
    [InlineData("Codabar", BarcodeSymbology.Code128, true)]
    [InlineData("UPC-E0", BarcodeSymbology.Code128, true)]
    [InlineData("Aztec", BarcodeSymbology.Code128, true)]
    public void Barcode_types_map_to_a_symbology_and_the_approximated_ones_warn(string kind, BarcodeSymbology expected, bool warns)
    {
        var result = Import(Frx(Title($"""<BarcodeObject Name="B" Width="189" Height="56.7" Text="12345" Barcode="{kind}"/>""")));
        var barcode = Assert.IsType<BarcodeElement>(Assert.Single(result.Design.ReportHeader!.Elements));

        Assert.Equal(expected, barcode.Symbology);
        Assert.Equal(warns, result.Messages.Any(m => m.Severity == ImportSeverity.Warning && m.Text.Contains("'B'")));
        Assert.Equal(BarcodeEncoder_DefaultQuiet(expected), barcode.QuietZoneModules);
    }

    private static double BarcodeEncoder_DefaultQuiet(BarcodeSymbology symbology) => AReport.Barcodes.BarcodeEncoder.DefaultQuietZoneModules(symbology);

    [Fact]
    public void A_barcode_without_a_type_is_code_39_as_in_fastreport()
    {
        var barcode = Assert.IsType<BarcodeElement>(Assert.Single(Import(Frx(Title("""<BarcodeObject Name="B" Width="189" Height="56.7" Text="ABC"/>"""))).Design.ReportHeader!.Elements));
        Assert.Equal(BarcodeSymbology.Code39, barcode.Symbology);
    }

    [Fact]
    public void Barcode_content_is_converted_like_text_and_options_are_kept()
    {
        var result = Import(Frx(Title("""<BarcodeObject Name="B" Width="189" Height="56.7" Text="[Orders.Code]-[Page#]" Barcode="Code128" ShowText="false" Fill.Color="White" Barcode.QuietZone="false"/>""")));
        var barcode = Assert.IsType<BarcodeElement>(Assert.Single(result.Design.ReportHeader!.Elements));

        Assert.Equal("{Orders.Code}-{PageNumber}", barcode.Content);
        Assert.False(barcode.ShowText);
        Assert.Equal("#FFFFFF", barcode.BackColor);
        Assert.Equal(0, barcode.QuietZoneModules);
    }

    [Fact]
    public void A_barcode_bound_to_a_column_uses_the_column()
    {
        var barcode = Assert.IsType<BarcodeElement>(Assert.Single(Import(Frx(Title("""<BarcodeObject Name="B" Width="189" Height="56.7" DataColumn="Orders.Code" Barcode="Code128"/>"""))).Design.ReportHeader!.Elements));
        Assert.Equal("{Orders.Code}", barcode.Content);
    }

    [Fact]
    public void A_barcode_designed_without_content_gets_sample_content_so_the_design_stays_valid()
    {
        var result = Import(Frx(Title("""<BarcodeObject Name="B" Width="189" Height="56.7" Barcode="EAN13"/>""")));
        var barcode = Assert.IsType<BarcodeElement>(Assert.Single(result.Design.ReportHeader!.Elements));

        Assert.Equal("590123412345", barcode.Content);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("'B'") && m.Text.Contains("no content"));
        Assert.True(ReportServiceFactory.CreateChecker().Check(result.Design, new ReportData()).IsClean);
    }

    [Fact]
    public void A_rotated_barcode_is_imported_unrotated_with_a_warning() =>
        Assert.Contains(Import(Frx(Title("""<BarcodeObject Name="B" Width="189" Height="56.7" Text="1" Barcode="Code128" Angle="90"/>"""))).Messages, m => m.Text.Contains("'B'") && m.Text.Contains("rotated"));

    // ---------- unsupported objects ----------

    [Theory]
    [InlineData("CheckBoxObject")]
    [InlineData("PolygonObject")]
    [InlineData("TableObject")]
    [InlineData("MatrixObject")]
    [InlineData("RichObject")]
    [InlineData("ChartObject")]
    [InlineData("SubreportObject")]
    public void Object_types_without_an_equivalent_are_reported_by_name(string type)
    {
        var result = Import(Frx(Title($"""<{type} Name="Thing" Width="50" Height="50"/>""")));
        Assert.Empty(result.Design.ReportHeader!.Elements);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("'Thing'") && m.Text.Contains(type));
    }
}
