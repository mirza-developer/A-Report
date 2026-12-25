using System.Text;
using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Import;
using AReport.Layout;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Core.Tests;

public class StimulsoftImporterTests
{
    private readonly StimulsoftImporter _importer = new();

    /// <summary>A minimal Stimulsoft report: one page (A4, 0.39 inch margins) with the given components and dictionary.</summary>
    private static string Mrt(string components, string dictionary = "", string pageExtra = "", string name = "Demo") => $"""
        <?xml version="1.0" encoding="utf-8" standalone="yes"?>
        <StiSerializer version="1.02" type="Net" application="StiReport">
          <Dictionary Ref="1" type="Dictionary" isKey="true">{dictionary}</Dictionary>
          <ReportName>{name}</ReportName>
          <ReportUnit>Inches</ReportUnit>
          <Pages isList="true" count="1">
            <Page1 Ref="2" type="Page" isKey="true">
              <Components isList="true" count="1">{components}</Components>
              <Margins>0.39,0.39,0.39,0.39</Margins>
              <Name>Page1</Name>
              <PageHeight>11.69</PageHeight>
              <PageWidth>8.27</PageWidth>{pageExtra}
            </Page1>
          </Pages>
        </StiSerializer>
        """;

    private static string TextComponent(string name, string rect, string text, string extra = "") => $"""
        <{name} Ref="9" type="Text" isKey="true"><ClientRectangle>{rect}</ClientRectangle><Name>{name}</Name><Text>{text}</Text>{extra}</{name}>
        """;

    private static string Band(string kind, string name, string rect, string children, string extra = "") => $"""
        <{name} Ref="7" type="{kind}" isKey="true"><ClientRectangle>{rect}</ClientRectangle><Components isList="true" count="1">{children}</Components><Name>{name}</Name>{extra}</{name}>
        """;

    private TextElement ImportText(string extra = "", string text = "Hello")
    {
        var result = _importer.Import(Mrt(Band("PageHeaderBand", "PageHeaderBand1", "0,0,7.49,1", TextComponent("Text1", "0.1,0.2,2,0.4", text, extra))));
        return Assert.IsType<TextElement>(Assert.Single(result.Design.PageHeader!.Elements));
    }

    // ---------- page ----------

    [Fact]
    public void Converts_page_size_margins_and_name_from_inches()
    {
        var design = _importer.Import(Mrt("")).Design;
        Assert.Equal("Demo", design.Name);
        Assert.Equal(210.06, design.Page.WidthMm, 2);
        Assert.Equal(296.93, design.Page.HeightMm, 2);
        Assert.Equal(9.91, design.Page.MarginLeftMm, 2);
        Assert.Equal(9.91, design.Page.MarginBottomMm, 2);
    }

    [Fact]
    public void Other_report_units_are_supported()
    {
        var xml = Mrt("").Replace("<ReportUnit>Inches</ReportUnit>", "<ReportUnit>Millimeters</ReportUnit>").Replace("8.27", "210").Replace("11.69", "297").Replace("0.39,0.39,0.39,0.39", "10,10,10,10");
        var design = _importer.Import(xml).Design;
        Assert.Equal((210.0, 297.0, 10.0), (design.Page.WidthMm, design.Page.HeightMm, design.Page.MarginLeftMm));
    }

    [Fact]
    public void Falls_back_to_the_file_name_when_the_report_has_no_name()
    {
        var xml = Mrt("").Replace("<ReportName>Demo</ReportName>", "");
        Assert.Equal("fallback", _importer.Import(xml, "fallback").Design.Name);
    }

    [Fact]
    public void Rejects_files_that_are_not_stimulsoft_reports()
    {
        Assert.Throws<ReportException>(() => _importer.Import("<html/>"));
        Assert.Throws<ReportException>(() => _importer.Import("not xml at all"));
        Assert.Throws<ReportException>(() => _importer.Import("""<StiSerializer><Pages/></StiSerializer>"""));
    }

    [Fact]
    public void A_report_with_several_pages_imports_the_first_and_says_so()
    {
        var xml = Mrt("").Replace("</Pages>", """<Page2 Ref="3" type="Page" isKey="true"><Components isList="true" count="0"/></Page2></Pages>""");
        Assert.Contains(_importer.Import(xml).Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("2 pages"));
    }

    [Fact]
    public void Duplicate_singleton_bands_are_reported_instead_of_silently_overwritten()
    {
        var first = Band("PageHeaderBand", "Header1", "0,0,7.49,0.5", TextComponent("Text1", "0,0,2,0.3", "first"));
        var second = Band("PageHeaderBand", "Header2", "0,0.5,7.49,0.5", TextComponent("Text2", "0,0,2,0.3", "second"));
        var result = _importer.Import(Mrt(first + second));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("Multiple page header bands"));
        Assert.Equal("first", Assert.IsType<TextElement>(Assert.Single(result.Design.PageHeader!.Elements)).Text);
    }

    // ---------- text ----------

    [Fact]
    public void Converts_font_colours_alignment_and_flags()
    {
        var t = ImportText("""
            <Font>Tahoma,9.5,Bold, Italic</Font><TextBrush>[74:74:74]</TextBrush><Brush>[242:242:242]</Brush>
            <HorAlignment>Center</HorAlignment><VertAlignment>Bottom</VertAlignment><CanGrow>True</CanGrow><GrowToHeight>True</GrowToHeight>
            """);
        Assert.Equal(("Tahoma", 9.5, true, true), (t.FontFamily, t.FontSize, t.Bold, t.Italic));
        Assert.Equal(("#4A4A4A", "#F2F2F2"), (t.Color, t.FillColor));
        Assert.Equal((HAlign.Center, VAlign.Bottom, true, true), (t.HorizontalAlignment, t.VerticalAlignment, t.CanGrow, t.GrowToHeight));
        Assert.True(t.WordWrap);   // a growing text must wrap
    }

    [Fact]
    public void Unsupported_font_decorations_are_reported()
    {
        var result = _importer.Import(Mrt(Band("PageHeaderBand", "Header", "0,0,7.49,0.5",
            TextComponent("Decorated", "0,0,2,0.3", "text", "<Font>Tahoma,10,Underline,Strikeout</Font>"))));
        Assert.Equal(2, result.Messages.Count(m => m.Severity == ImportSeverity.Warning && m.Text.Contains("font decoration")));
    }

    [Fact]
    public void The_fa_num_font_variant_means_persian_digits()
    {
        var t = ImportText("<Font>IRANSans(FaNum),10,Bold</Font>");
        Assert.Equal(("IRANSans", DigitStyle.Persian, true), (t.FontFamily, t.Digits, t.Bold));
        Assert.Equal(DigitStyle.Latin, ImportText("<Font>IRANSans,10</Font>").Digits);
    }

    [Fact]
    public void Converts_borders_and_padding()
    {
        var t = ImportText("<Border>Left, Right, Bottom;[0:0:0];1;Solid;False;4;Black</Border><Margins>3,3,3,3</Margins>");
        Assert.Equal(BorderSides.Left | BorderSides.Right | BorderSides.Bottom, t.Borders);
        Assert.Equal("#000000", t.BorderColor);
        Assert.Equal(0.26, t.BorderWidthMm, 2);
        Assert.Equal(0.76, t.PaddingMm, 2);

        Assert.Equal(BorderSides.All, ImportText("<Border>All;[255:0:0];2;Solid;False;4;Black</Border>").Borders);
        Assert.Equal("#FF0000", ImportText("<Border>All;[255:0:0];2;Solid;False;4;Black</Border>").BorderColor);
        Assert.Equal(BorderSides.None, ImportText("<Border>None;Black;1;Solid;False;4;Black</Border>").Borders);
        Assert.Equal(0, ImportText().PaddingMm);
    }

    [Fact]
    public void Converts_text_options()
    {
        var t = ImportText("<TextOptions>,,,Trimming=Character,,Angle=90</TextOptions>");
        Assert.Equal(90, t.Rotation);
        Assert.Equal(TextDirection.RightToLeft, ImportText("<TextOptions>RightToLeft=True</TextOptions>").Direction);
        Assert.True(ImportText("<TextOptions>WordWrap=True</TextOptions>").WordWrap);
        Assert.False(ImportText().WordWrap);
    }

    [Theory]
    [InlineData("Black", "#000000")]
    [InlineData("White", "#FFFFFF")]
    [InlineData("Red", "#FF0000")]
    [InlineData("[10:20:30]", "#0A141E")]
    [InlineData("[255:10:20:30]", "#0A141E")]
    [InlineData("10,20,30", "#0A141E")]
    [InlineData("solid:Blue", "#0000FF")]
    [InlineData("#80FFAA00", "#FFAA00")]
    [InlineData("Transparent", null)]
    [InlineData("EmptyBrush", null)]
    [InlineData("[0:10:20:30]", null)]
    [InlineData("", null)]
    [InlineData("garbage", null)]
    public void Converts_colours_and_brushes(string value, string? expected) => Assert.Equal(expected, StimulsoftImporter.ColorHex(value));

    [Fact]
    public void A_number_format_is_applied_to_a_single_expression()
    {
        var t = ImportText("""<TextFormat Ref="20" type="NumberFormat" isKey="true"><DecimalDigits>0</DecimalDigits></TextFormat>""", "{Items.Price}");
        Assert.Equal("{Items.Price:N0}", t.Text);
    }

    // ---------- expressions ----------

    [Theory]
    [InlineData("{PageNumber}", "{PageNumber}")]
    [InlineData("Page {PageNumber} of {TotalPageCount}", "Page {PageNumber} of {PageCount}")]
    [InlineData("{Line}", "{Line}")]
    [InlineData("{DateString}", "{DateString}")]
    [InlineData("{Date}", "{Now:d}")]
    [InlineData("{Today}", "{Now:d}")]
    [InlineData("{TimeString}", "{Now:t}")]
    [InlineData("{Time}", "{Now:t}")]
    [InlineData("{Now}", "{Now:g}")]
    [InlineData("{DateTime.Now}", "{Now:g}")]
    [InlineData("{Items.Price}", "{Items.Price}")]
    [InlineData("Customer: {Customer}", "Customer: {Customer}")]
    [InlineData("{Count()}", "{Count()}")]
    [InlineData("{Sum(DataBand1,Items.Price)}", "{Sum(DataBand1, Items.Price)}")]
    [InlineData("{Sum(Items.Price)}", "{Sum(Items.Price)}")]
    [InlineData("{Avg(DataBand1, Items.Price)} {Min(Items.Price)} {Max(Items.Price)}", "{Avg(DataBand1, Items.Price)} {Min(Items.Price)} {Max(Items.Price)}")]
    [InlineData("{Count(DataBand1)}", "{Count(Items)}")]
    [InlineData("{Ünïcode_名称}", "{Ünïcode_名称}")]
    [InlineData("plain text", "plain text")]
    public void Converts_expressions(string stimulsoft, string expected)
    {
        // the data band only exists so that "DataBand1" is a known band name (Count(DataBand1) means Count(Items))
        string comps = Band("PageHeaderBand", "PageHeaderBand1", "0,0,7.49,1", TextComponent("Text1", "0,0,2,0.4", stimulsoft))
            + Band("DataBand", "DataBand1", "0,2,7.49,0.4", "", "<DataSourceName>Items</DataSourceName>");
        var result = _importer.Import(Mrt(comps));
        Assert.Equal(expected, Assert.IsType<TextElement>(Assert.Single(result.Design.PageHeader!.Elements)).Text);
    }

    [Theory]
    [InlineData("DateString", "DateString")]
    [InlineData("DateString", "datestring")]
    [InlineData("datestring", "DateString")]
    public void Declared_date_string_is_preserved_in_text_and_barcodes(string name, string expression)
    {
        string dictionary = $"<Variables><value>,{name},{name},,System.String,custom</value></Variables>";
        string barcode = """
            <Barcode1 Ref="5" type="BarCode" isKey="true"><ClientRectangle>0,1,2,1</ClientRectangle>
              <Code>PLACEHOLDER</Code><BarCodeType Ref="6" type="StiQRCodeBarCodeType" isKey="true"/><Name>Barcode1</Name></Barcode1>
            """;
        string components = TextComponent("Text1", "0,0,3,0.5", $"Value: {{{expression}}}") + barcode.Replace("PLACEHOLDER", $"{{{expression}}}");

        var result = _importer.Import(Mrt(components, dictionary));

        Assert.Equal($"Value: {{{expression}}}", Assert.IsType<TextElement>(result.Design.Elements[0]).Text);
        Assert.Equal($"{{{expression}}}", Assert.IsType<BarcodeElement>(result.Design.Elements[1]).Content);
        Assert.Equal(name, Assert.Single(result.Design.Dictionary.Variables).Name);
        Assert.Empty(result.Messages);
    }

    [Theory]
    [InlineData("DateString")]
    [InlineData("datestring")]
    public async Task Undeclared_date_string_remains_a_variable_after_round_trip(string name)
    {
        var imported = _importer.Import(Mrt(TextComponent("Text1", "0,0,5,0.5", $"Date: {{{name}}}")));
        var serializer = new ArtSerializer();
        var design = serializer.Deserialize(serializer.Serialize(imported.Design));

        Assert.Equal($"Date: {{{name}}}", Assert.IsType<TextElement>(Assert.Single(design.Elements)).Text);
        Assert.Empty(imported.Messages);
        var result = await TestKit.Service().GenerateAsync(design, new ReportData().AddVariable(name, "Custom date"));
        Assert.Empty(result.Warnings);
        Assert.True(PdfInspector.Parse(result.Content).HasText("Date: Custom date"));
    }

    [Theory]
    [InlineData("Date", "Now:d")]
    [InlineData("Today", "Now:d")]
    [InlineData("TimeString", "Now:t")]
    [InlineData("Time", "Now:t")]
    public void Reserved_date_names_are_converted_even_when_declared(string name, string expected)
    {
        string dictionary = $"<Variables><value>,{name},{name},,System.String,custom</value></Variables>";
        var result = _importer.Import(Mrt(TextComponent("Text1", "0,0,5,0.5", $"{{{name}}}"), dictionary));

        Assert.Equal($"{{{expected}}}", Assert.IsType<TextElement>(Assert.Single(result.Design.Elements)).Text);
    }

    [Fact]
    public void Undeclared_date_string_remains_a_barcode_variable()
    {
        const string barcode = """
            <Barcode1 Ref="5" type="BarCode" isKey="true"><ClientRectangle>0,1,2,1</ClientRectangle>
              <Code>{DateString}</Code><BarCodeType Ref="6" type="StiQRCodeBarCodeType" isKey="true"/><Name>Barcode1</Name></Barcode1>
            """;
        var result = _importer.Import(Mrt(barcode));

        Assert.Equal("{DateString}", Assert.IsType<BarcodeElement>(Assert.Single(result.Design.Elements)).Content);
        Assert.Empty(result.Messages);
    }

    [Fact]
    public async Task Declared_date_string_survives_art_round_trip_and_renders_the_supplied_value()
    {
        const string dictionary = "<Variables><value>,DateString,DateString,,System.String,DefaultDay</value></Variables>";
        var imported = _importer.Import(Mrt(TextComponent("Text1", "0,0,5,0.5", "Date: {DateString}"), dictionary)).Design;
        var serializer = new ArtSerializer();
        var reloaded = serializer.Deserialize(serializer.Serialize(imported));

        Assert.Equal("Date: {DateString}", Assert.IsType<TextElement>(Assert.Single(reloaded.Elements)).Text);
        Assert.Equal("DefaultDay", Assert.Single(reloaded.Dictionary.Variables).DefaultValue);
        Assert.Equal("Date: شنبه", TestKit.Templates().Render("Date: {DateString}", TestKit.Context(new ReportData().AddVariable("DateString", "شنبه"))));

        var defaultPdf = await TestKit.Service().GenerateAsync(reloaded, new ReportData());
        Assert.Empty(defaultPdf.Warnings);
        Assert.True(PdfInspector.Parse(defaultPdf.Content).HasText("Date: DefaultDay"));

        var customPdf = await TestKit.Service().GenerateAsync(reloaded, new ReportData().AddVariable("datestring", "Saturday 1403-01-01"));
        Assert.Empty(customPdf.Warnings);
        Assert.True(PdfInspector.Parse(customPdf.Content).HasText("Date: Saturday 1403-01-01"));
    }

    [Fact]
    public async Task Declared_date_string_without_a_value_warns_instead_of_using_the_current_date()
    {
        const string dictionary = "<Variables><value>,DateString,DateString,,System.String,</value></Variables>";
        var design = _importer.Import(Mrt(TextComponent("Text1", "0,0,5,0.5", "Date: {DateString}"), dictionary)).Design;

        var result = await TestKit.Service().GenerateAsync(design, new ReportData());

        Assert.Contains(result.Warnings, warning => warning.Contains("{DateString}") && warning.Contains("could not be resolved"));
        Assert.True(PdfInspector.Parse(result.Content).HasText("Date:"));
    }

    [Fact]
    public void Expressions_that_cannot_be_converted_stay_visible_as_text_and_are_reported()
    {
        var result = _importer.Import(Mrt(Band("PageHeaderBand", "PageHeaderBand1", "0,0,7.49,1", TextComponent("Text1", "0,0,2,0.4", "Total {Price * Qty} now"))));
        var text = Assert.IsType<TextElement>(Assert.Single(result.Design.PageHeader!.Elements));
        Assert.Equal("Total {{Price * Qty}} now", text.Text);                    // shown literally, not evaluated
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("Price * Qty"));
        Assert.True(result.HasWarnings);
    }

    [Fact]
    public void Conditional_formatting_on_a_band_is_reported()
    {
        var band = Band("PageHeaderBand", "Header", "0,0,7.49,0.5", "", "<Conditions>some-condition</Conditions>");
        var result = _importer.Import(Mrt(band));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("Band 'Header'") && m.Text.Contains("conditional formatting"));
    }

    [Fact]
    public void Dictionary_names_are_decoded_and_typed()
    {
        const string dictionary = """
            <DataSources isList="true" count="1">
              <Items Ref="3" type="Stimulsoft.Report.Dictionary.StiBusinessObjectSource" isKey="true">
                <Alias>Items</Alias>
                <Columns isList="true" count="3">
                  <value>ORIGINAL,Unit_x0020_Price,Unit_x0020_Price,,System.Decimal,k1</value>
                  <value>ORIGINAL,Name,Name,,System.String,k2</value>
                  <value>ORIGINAL,Created,Created,,System.DateTime,k3</value>
                </Columns>
                <Name>Items</Name>
              </Items>
            </DataSources>
            <Variables isList="true" count="2">
              <value>,Company,Company,,System.String,Acme,False,False,False,False,,k4</value>
              <value>,Tax_x0020_Rate,Tax rate,,System.Double,,False,False,False,False,,k5</value>
            </Variables>
            """;
        var design = _importer.Import(Mrt("", dictionary)).Design;
        var source = Assert.Single(design.Dictionary.DataSources);
        Assert.Equal("Items", source.Name);
        Assert.Equal(new[] { ("Unit Price", VariableType.Number), ("Name", VariableType.Text), ("Created", VariableType.Date) }, source.Fields.Select(f => (f.Name, f.Type)));
        Assert.Equal(("Company", "Acme", VariableType.Text), (design.Dictionary.Variables[0].Name, design.Dictionary.Variables[0].DefaultValue, design.Dictionary.Variables[0].Type));
        Assert.Equal(("Tax Rate", null, VariableType.Number), (design.Dictionary.Variables[1].Name, design.Dictionary.Variables[1].DefaultValue, design.Dictionary.Variables[1].Type));
    }

    // ---------- bands ----------

    [Fact]
    public void Maps_page_and_report_bands()
    {
        string comps = Band("PageHeaderBand", "PH", "0,0,7.49,0.5", TextComponent("T1", "0,0,1,0.3", "ph"))
            + Band("PageFooterBand", "PF", "0,10.8,7.49,0.4", TextComponent("T2", "0,0,1,0.3", "pf"))
            + Band("ReportTitleBand", "RT", "0,0.6,7.49,1", TextComponent("T3", "0,0,1,0.3", "rt"))
            + Band("ReportSummaryBand", "RS", "0,9,7.49,0.7", TextComponent("T4", "0,0,1,0.3", "rs"));
        var d = _importer.Import(Mrt(comps)).Design;

        Assert.Equal(12.7, d.PageHeader!.HeightMm, 2);
        Assert.Equal("ph", Assert.IsType<TextElement>(Assert.Single(d.PageHeader.Elements)).Text);
        Assert.Equal(10.16, d.PageFooter!.HeightMm, 2);
        Assert.Equal("pf", Assert.IsType<TextElement>(Assert.Single(d.PageFooter.Elements)).Text);
        Assert.Equal(25.4, d.ReportHeader!.HeightMm, 2);
        Assert.Equal("rt", Assert.IsType<TextElement>(Assert.Single(d.ReportHeader.Elements)).Text);
        Assert.Equal(17.78, d.ReportFooter!.HeightMm, 2);
        Assert.Equal("rs", Assert.IsType<TextElement>(Assert.Single(d.ReportFooter.Elements)).Text);
    }

    [Fact]
    public void Header_data_and_footer_bands_become_one_data_band()
    {
        string comps =
            Band("HeaderBand", "HeaderBand1", "0,2,7.49,0.4", TextComponent("H1", "0,0,1,0.4", "Item"), "<PrintOnAllPages>True</PrintOnAllPages>")
          + Band("DataBand", "DataBand1", "0,2.4,7.49,0.3", TextComponent("D1", "0,0,1,0.3", "{Items.Name}"), "<DataSourceName>Items</DataSourceName>")
          + Band("FooterBand", "FooterBand1", "0,2.7,7.49,0.5", TextComponent("F1", "0,0,1,0.5", "{Sum(DataBand1,Items.Price)}"));
        var d = _importer.Import(Mrt(comps)).Design;

        var rep = Assert.IsType<RepeaterElement>(Assert.Single(d.Elements));
        Assert.Equal("Items", rep.DataSource);
        Assert.Equal(9.91, rep.X, 2);                                   // left margin + band x
        Assert.Equal(9.91 + 50.8, rep.Y, 2);                            // top margin + the first header's y
        Assert.Equal(190.25, rep.Width, 2);
        Assert.Equal(10.16, rep.Header.HeightMm, 2);
        Assert.Equal(7.62, rep.Row.HeightMm, 2);
        Assert.Equal(12.7, rep.Footer!.HeightMm, 2);
        Assert.True(rep.RepeatHeaderOnEveryPage);
        Assert.Equal("{Items.Name}", Assert.IsType<TextElement>(Assert.Single(rep.Row.Elements)).Text);
        Assert.Equal("{Sum(DataBand1, Items.Price)}", Assert.IsType<TextElement>(Assert.Single(rep.Footer.Elements)).Text);
    }


    [Fact]
    public void Data_band_footers_keep_their_horizontal_offsets_after_save_and_reopen()
    {
        string comps =
            Band("DataBand", "DataBand1", "1,2,6,0.3", TextComponent("D1", "0.2,0,1,0.3", "row"), "<DataSourceName>Items</DataSourceName>")
          + Band("FooterBand", "Footer1", "0.5,2.3,7,0.4", TextComponent("F1", "0.7,0.1,1,0.2", "first"))
          + Band("ColumnFooterBand", "Footer2", "1.5,2.7,6,0.4", TextComponent("F2", "0.2,0.1,1,0.2", "second"));
        var serializer = new ArtSerializer();
        var design = serializer.Deserialize(serializer.Serialize(_importer.Import(Mrt(comps)).Design));
        var rep = Assert.IsType<RepeaterElement>(Assert.Single(design.Elements));
        var cells = rep.Footer!.Elements.Cast<TextElement>().ToArray();

        Assert.Equal(2, cells.Length);
        Assert.Equal((0.5 + 0.7) * 25.4 + design.Page.MarginLeftMm, rep.X + cells[0].X, 2);
        Assert.Equal((1.5 + 0.2) * 25.4 + design.Page.MarginLeftMm, rep.X + cells[1].X, 2);
        Assert.Equal(0.1 * 25.4, cells[0].Y, 2);
        Assert.Equal((0.4 + 0.1) * 25.4, cells[1].Y, 2);

        var document = TestKit.Layout().Layout(design, new ReportData().AddDataSource("Items", new[] { new { Name = "item" } }));
        var textItems = document.Pages.SelectMany(p => p.Items).OfType<TextItem>().ToList();
        var first = Assert.Single(textItems, t => t.Lines.Any(line => line.Text == "first"));
        var second = Assert.Single(textItems, t => t.Lines.Any(line => line.Text == "second"));
        Assert.Equal(rep.X + cells[0].X, first.XMm, 2);
        Assert.Equal(rep.X + cells[1].X, second.XMm, 2);
    }

    [Fact]
    public void Stacked_header_bands_keep_their_gap_and_the_header_prints_once_by_default()
    {
        string comps =
            Band("HeaderBand", "HeaderBand2", "0,2,7.49,1", TextComponent("H2", "0,0,1,0.4", "Title"))
          + Band("HeaderBand", "HeaderBand1", "0,3.4,7.49,0.4", TextComponent("H1", "0.5,0,1,0.4", "Cols"))
          + Band("DataBand", "DataBand1", "0,3.8,7.49,0.3", TextComponent("D1", "0,0,1,0.3", "{Items.Name}"), "<DataSourceName>Items</DataSourceName>");
        var rep = Assert.IsType<RepeaterElement>(Assert.Single(_importer.Import(Mrt(comps)).Design.Elements));

        Assert.Equal((3.4 + 0.4 - 2) * 25.4, rep.Header.HeightMm, 2);                       // from the top of the first to the bottom of the last
        var cols = rep.Header.Elements.Cast<TextElement>().Single(t => t.Text == "Cols");
        Assert.Equal((3.4 - 2) * 25.4, cols.Y, 2);                                           // the gap between the two bands is kept
        Assert.False(rep.RepeatHeaderOnEveryPage);
    }

    [Fact]
    public void A_data_band_without_a_data_source_and_unsupported_bands_are_reported()
    {
        var noSource = _importer.Import(Mrt(Band("DataBand", "DataBand1", "0,2,7.49,0.3", "")));
        Assert.Contains(noSource.Messages, m => m.Text.Contains("has no data source"));

        var group = _importer.Import(Mrt(Band("GroupHeaderBand", "GroupHeaderBand1", "0,2,7.49,0.3", "")));
        Assert.Contains(group.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("GroupHeaderBand"));

        var orphanFooter = _importer.Import(Mrt(Band("FooterBand", "FooterBand1", "0,9,7.49,0.3", TextComponent("F", "0,0,1,0.3", "x"))));
        Assert.NotNull(orphanFooter.Design.ReportFooter);
        Assert.True(orphanFooter.HasWarnings);

        var existingFooter = Band("ReportSummaryBand", "Summary", "0,9,7.49,0.3", TextComponent("SummaryText", "0,0,1,0.3", "summary"));
        var skippedFooter = Band("FooterBand", "Orphan", "0,9.3,7.49,0.3", TextComponent("OrphanText", "0,0,1,0.3", "orphan"));
        var withBoth = _importer.Import(Mrt(existingFooter + skippedFooter));
        Assert.Contains(withBoth.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("was skipped because a report footer already exists"));
        Assert.Equal("summary", Assert.IsType<TextElement>(Assert.Single(withBoth.Design.ReportFooter!.Elements)).Text);
    }

    // ---------- other components ----------

    [Fact]
    public void Components_on_the_page_itself_repeat_on_every_page_and_include_the_margins()
    {
        string comps = """
            <HorizontalLinePrimitive1 Ref="5" type="HorizontalLinePrimitive" isKey="true"><ClientRectangle>0,1,7.49,0</ClientRectangle><Color>[255:0:0]</Color><Name>L</Name></HorizontalLinePrimitive1>
            <RectanglePrimitive1 Ref="6" type="RectanglePrimitive" isKey="true"><ClientRectangle>0.5,0.5,2,1</ClientRectangle><Color>Black</Color><Name>R</Name></RectanglePrimitive1>
            <RoundedRectanglePrimitive1 Ref="7" type="RoundedRectanglePrimitive" isKey="true"><ClientRectangle>0,0,7.49,1</ClientRectangle><Round>0.2</Round><Name>RR</Name></RoundedRectanglePrimitive1>
            <StartPointPrimitive1 Ref="8" type="StartPointPrimitive" isKey="true"><ClientRectangle>0,0,0,0</ClientRectangle><Name>S</Name></StartPointPrimitive1>
            """;
        var result = _importer.Import(Mrt(comps));
        var d = result.Design;

        Assert.Equal(3, d.Elements.Count);                                    // the anchor primitive draws nothing
        Assert.All(d.Elements, e => Assert.True(e.RepeatOnEveryPage));
        var line = Assert.IsType<LineElement>(d.Elements[0]);
        Assert.Equal(9.91, line.X, 2);
        Assert.Equal(9.91 + 25.4, line.Y, 2);
        Assert.Equal("#FF0000", line.StrokeColor);
        var rect = Assert.IsType<ShapeElement>(d.Elements[1]);
        Assert.Equal((ShapeKind.Rectangle, null), (rect.Shape, rect.FillColor));
        var round = Assert.IsType<ShapeElement>(d.Elements[2]);
        Assert.Equal(ShapeKind.RoundedRectangle, round.Shape);
        Assert.Equal(0.2 * 25.4, round.CornerRadiusMm, 2);
        Assert.Empty(result.Messages);
    }


    [Fact]
    public void Negative_sizes_are_normalised()
    {
        var comps = """<RectanglePrimitive1 Ref="6" type="RectanglePrimitive" isKey="true"><ClientRectangle>3,2,-1,-0.5</ClientRectangle><Name>R</Name></RectanglePrimitive1>""";
        var rect = Assert.IsType<ShapeElement>(Assert.Single(_importer.Import(Mrt(comps)).Design.Elements));
        Assert.Equal(2 * 25.4 + 9.91, rect.X, 2);
        Assert.Equal(1.5 * 25.4 + 9.91, rect.Y, 2);
        Assert.Equal(25.4, rect.Width, 2);
        Assert.Equal(12.7, rect.Height, 2);
    }


    [Fact]
    public void Imports_png_images_and_reports_the_ones_it_cannot_use()
    {
        string png = Convert.ToBase64String(TestImages.Png(4, 2, 2, (_, _) => [1, 2, 3]));
        string Image(string name, string body, string extra = "") =>
            $"""<{name} Ref="5" type="Image" isKey="true"><ClientRectangle>0,0,1,1</ClientRectangle>{body}<Name>{name}</Name>{extra}</{name}>""";

        var ok = _importer.Import(Mrt(Image("Logo", $"<ImageBytes>{png}</ImageBytes>", "<AspectRatio>True</AspectRatio>")));
        var element = Assert.IsType<ImageElement>(Assert.Single(ok.Design.Elements));
        Assert.Equal(ImageFit.Contain, element.Fit);
        Assert.Equal(png, element.EmbeddedImageBase64);
        Assert.Empty(ok.Messages);

        Assert.Equal(ImageFit.Stretch, Assert.IsType<ImageElement>(Assert.Single(_importer.Import(Mrt(Image("Logo", $"<ImageBytes>{png}</ImageBytes>"))).Design.Elements)).Fit);

        string webp = Convert.ToBase64String("RIFF....WEBPVP8 "u8.ToArray());
        var unsupported = _importer.Import(Mrt(Image("Pic", $"<ImageBytes>{webp}</ImageBytes>")));
        Assert.Empty(unsupported.Design.Elements);
        Assert.Contains(unsupported.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("Unsupported image format"));

        // GIF and BMP pictures are decoded now, and keep their original bytes in the design.
        string gif = Convert.ToBase64String(TestImages.Gif(3, 2, [255, 0, 0, 0, 0, 255], (x, _) => x % 2));
        var gifResult = _importer.Import(Mrt(Image("Pic", $"<ImageBytes>{gif}</ImageBytes>")));
        Assert.Equal(gif, Assert.IsType<ImageElement>(Assert.Single(gifResult.Design.Elements)).EmbeddedImageBase64);
        Assert.Empty(gifResult.Messages);

        string bmp = Convert.ToBase64String(TestImages.Bmp(3, 2, 24, (_, _) => [1, 2, 3]));
        var bmpResult = _importer.Import(Mrt(Image("Pic", $"<ImageBytes>{bmp}</ImageBytes>")));
        Assert.Equal(bmp, Assert.IsType<ImageElement>(Assert.Single(bmpResult.Design.Elements)).EmbeddedImageBase64);
        Assert.Empty(bmpResult.Messages);

        var bound = _importer.Import(Mrt(Image("Photo", "<DataColumn>Items.Photo</DataColumn>")));
        Assert.Contains(bound.Messages, m => m.Text.Contains("Items.Photo"));
    }

    [Theory]
    [InlineData("StiCode128AutoBarCodeType", BarcodeSymbology.Code128, false)]
    [InlineData("StiQRCodeBarCodeType", BarcodeSymbology.QrCode, false)]
    [InlineData("StiDataMatrixBarCodeType", BarcodeSymbology.DataMatrix, false)]
    [InlineData("StiEAN13BarCodeType", BarcodeSymbology.Ean13, false)]
    [InlineData("StiEAN8BarCodeType", BarcodeSymbology.Ean8, false)]
    [InlineData("StiUpcABarCodeType", BarcodeSymbology.UpcA, false)]
    [InlineData("StiCode39BarCodeType", BarcodeSymbology.Code39, false)]
    [InlineData("StiInterleaved2of5BarCodeType", BarcodeSymbology.Itf, false)]
    [InlineData("StiITF14BarCodeType", BarcodeSymbology.Itf, false)]
    [InlineData("StiCode39ExtBarCodeType", BarcodeSymbology.Code39, true)]      // extended characters are not available
    [InlineData("StiPdf417BarCodeType", BarcodeSymbology.Code128, true)]        // still approximated, and warned about
    [InlineData("StiUpcEBarCodeType", BarcodeSymbology.Code128, true)]
    public void Imports_barcodes(string type, BarcodeSymbology expected, bool warns)
    {
        string comps = """
            <BarCode1 Ref="5" type="Stimulsoft.Report.BarCodes.StiBarCode" isKey="true"><ClientRectangle>0,0,2,1</ClientRectangle>
              <Code>{Code}</Code><BarCodeType Ref="6" type="BARTYPE" isKey="true"/><ShowLabelText>False</ShowLabelText><ForeColor>[0:0:128]</ForeColor><Name>BarCode1</Name></BarCode1>
            """.Replace("BARTYPE", type);
        var result = _importer.Import(Mrt(comps));
        var barcode = Assert.IsType<BarcodeElement>(Assert.Single(result.Design.Elements));
        Assert.Equal((expected, "{Code}", false, "#000080"), (barcode.Symbology, barcode.Content, barcode.ShowText, barcode.ForeColor));
        Assert.Equal(warns, result.HasWarnings);
    }

    [Fact]
    public void Panels_are_flattened_and_unknown_components_are_reported_not_dropped_silently()
    {
        string comps = $"""
            <Panel1 Ref="4" type="Panel" isKey="true"><ClientRectangle>1,1,3,3</ClientRectangle><Components isList="true" count="1">{TextComponent("Inner", "0.5,0.5,1,0.3", "in")}</Components><Name>Panel1</Name></Panel1>
            <Chart1 Ref="5" type="Chart" isKey="true"><ClientRectangle>0,0,3,3</ClientRectangle><Name>Chart1</Name></Chart1>
            """;
        var result = _importer.Import(Mrt(comps));

        var inner = Assert.IsType<TextElement>(Assert.Single(result.Design.Elements));
        Assert.Equal("in", inner.Text);
        Assert.Equal(9.91 + 1.5 * 25.4, inner.X, 2);                           // the panel's offset is added
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("Chart1") && m.Text.Contains("Chart"));
    }

    // ---------- files and end to end ----------

    [Fact]
    public void Imports_a_file_with_a_byte_order_mark_and_names_the_design_after_the_file_when_needed()
    {
        var dir = TestKit.TempDirectory();
        try
        {
            var path = Path.Combine(dir, "Delivery note.mrt");
            File.WriteAllText(path, Mrt("").Replace("<ReportName>Demo</ReportName>", ""), new UTF8Encoding(true));
            Assert.Equal("Delivery note", _importer.ImportFile(path).Design.Name);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task An_imported_report_survives_saving_and_renders_with_its_totals()
    {
        string comps =
            Band("PageHeaderBand", "PH", "0,0,7.49,0.5", TextComponent("T1", "0,0,3,0.4", "Report {PageNumber}/{TotalPageCount}", "<Font>Arial,12,Bold</Font>"))
          + Band("HeaderBand", "HeaderBand1", "0,1,7.49,0.4", TextComponent("H1", "0,0,3,0.4", "Name", "<Border>All;Black;1;Solid;False;4;Black</Border>"))
          + Band("DataBand", "DataBand1", "0,1.4,7.49,0.3", TextComponent("D1", "0,0,3,0.3", "{Items.Name}", "<Border>All;Black;1;Solid;False;4;Black</Border>"), "<DataSourceName>Items</DataSourceName>")
          + Band("FooterBand", "FooterBand1", "0,1.7,7.49,0.4", TextComponent("F1", "0,0,3,0.4", "Sum {Sum(DataBand1,Items.Qty)}"));
        var imported = _importer.Import(Mrt(comps)).Design;

        var serializer = new ArtSerializer();
        var reloaded = serializer.Deserialize(serializer.Serialize(imported));
        var data = new ReportData().AddDataSource("Items", TestKit.Rows(5));
        var result = await TestKit.Service().GenerateAsync(reloaded, data);

        var pdf = PdfInspector.Parse(result.Content);
        pdf.VerifyStructure();
        Assert.Empty(result.Warnings);
        Assert.True(pdf.HasText("Report 1/1"));
        Assert.True(pdf.HasText("Item 5"));
        Assert.True(pdf.HasText("Sum 15"));
    }
}
