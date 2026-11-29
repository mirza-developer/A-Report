using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Model;
using AReport.Serialization;
using AReport.Services;

namespace AReport.Core.Tests;

public class SerializerV2Tests
{
    private readonly ArtSerializer _serializer = new();

    private static ReportDesign Rich()
    {
        var d = new ReportDesign { Name = "Rich" };
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "Tax", Type = VariableType.Number, DefaultValue = "9", Description = "percent" });
        d.Dictionary.DataSources.Add(new DataSourceDefinition { Name = "Items", Fields = [new DataFieldDefinition { Name = "Qty", Type = VariableType.Number }] });
        d.Dictionary.Images.Add(new ImageResource { Name = "logo", Base64 = "AAAA" });
        d.PageHeader = new Band { HeightMm = 12, Elements = [new TextElement { Text = "PH" }] };
        d.ReportFooter = new Band { HeightMm = 9 };
        d.Elements.Add(new ShapeElement { Shape = ShapeKind.Hexagon, FillColor = "#FF0000", StrokeColor = null, CornerRadiusMm = 4 });
        d.Elements.Add(new BarcodeElement { Symbology = BarcodeSymbology.DataMatrix, Content = "{Code}", ErrorCorrection = "High", ShowText = false, ForeColor = "#112233", BackColor = "#EEEEEE", QuietZoneModules = 2 });
        d.Elements.Add(new TextElement
        {
            Text = "سلام", Direction = TextDirection.RightToLeft, Digits = DigitStyle.Persian, FillColor = "#FFFF00",
            Borders = BorderSides.Left | BorderSides.Bottom, BorderColor = "#00FF00", BorderWidthMm = 0.5, PaddingMm = 2, Rotation = 90, CanGrow = true, GrowToHeight = true,
        });
        d.Elements.Add(new RepeaterElement
        {
            DataSource = "Items", RepeatHeaderOnEveryPage = false, ZebraColor = "#F3F4F6",
            Header = new Band { HeightMm = 8, Elements = [new TextElement { Text = "H" }] },
            Row = new Band { HeightMm = 6, Elements = [new TextElement { Text = "{Qty}" }] },
            Footer = new Band { HeightMm = 5, Elements = [new TextElement { Text = "{Sum(Items.Qty)}" }] },
        });
        d.Elements.Add(new TableElement { DataSource = "Items", Columns = [new TableColumn { Header = "Q", Binding = "Qty", Footer = "{Sum(Items.Qty)}" }] });
        return d;
    }

    [Fact]
    public void Round_trip_preserves_bands_dictionary_and_every_new_element()
    {
        var back = _serializer.Deserialize(_serializer.Serialize(Rich()));

        var tax = Assert.Single(back.Dictionary.Variables);
        Assert.Equal((VariableType.Number, "9", "percent"), (tax.Type, tax.DefaultValue, tax.Description));
        Assert.Equal("Qty", Assert.Single(Assert.Single(back.Dictionary.DataSources).Fields).Name);
        Assert.Equal("logo", Assert.Single(back.Dictionary.Images).Name);
        Assert.Equal(12, back.PageHeader!.HeightMm);
        Assert.Equal("PH", Assert.IsType<TextElement>(Assert.Single(back.PageHeader.Elements)).Text);
        Assert.Equal(9, back.ReportFooter!.HeightMm);
        Assert.Null(back.ReportHeader);
        Assert.Null(back.PageFooter);

        var shape = Assert.IsType<ShapeElement>(back.Elements[0]);
        Assert.Equal((ShapeKind.Hexagon, "#FF0000", null, 4.0), (shape.Shape, shape.FillColor, shape.StrokeColor, shape.CornerRadiusMm));

        var barcode = Assert.IsType<BarcodeElement>(back.Elements[1]);
        Assert.Equal((BarcodeSymbology.DataMatrix, "{Code}", "High", false, "#112233", "#EEEEEE", 2.0),
            (barcode.Symbology, barcode.Content, barcode.ErrorCorrection, barcode.ShowText, barcode.ForeColor, barcode.BackColor, barcode.QuietZoneModules));

        var text = Assert.IsType<TextElement>(back.Elements[2]);
        Assert.Equal("سلام", text.Text);
        Assert.Equal((TextDirection.RightToLeft, DigitStyle.Persian, "#FFFF00", BorderSides.Left | BorderSides.Bottom), (text.Direction, text.Digits, text.FillColor, text.Borders));
        Assert.Equal((0.5, 2.0, 90.0, true, true), (text.BorderWidthMm, text.PaddingMm, text.Rotation, text.CanGrow, text.GrowToHeight));

        var repeater = Assert.IsType<RepeaterElement>(back.Elements[3]);
        Assert.False(repeater.RepeatHeaderOnEveryPage);
        Assert.Equal("#F3F4F6", repeater.ZebraColor);
        Assert.Equal((8.0, 6.0, 5.0), (repeater.Header.HeightMm, repeater.Row.HeightMm, repeater.Footer!.HeightMm));
        Assert.Equal("{Qty}", Assert.IsType<TextElement>(Assert.Single(repeater.Row.Elements)).Text);

        var table = Assert.IsType<TableElement>(back.Elements[4]);
        Assert.Equal("{Sum(Items.Qty)}", Assert.Single(table.Columns).Footer);
    }

    [Fact]
    public void Json_names_the_new_parts_and_leaves_out_what_is_not_there()
    {
        var json = _serializer.Serialize(Rich());
        Assert.Contains("\"type\": \"repeater\"", json);
        Assert.Contains("\"type\": \"barcode\"", json);
        Assert.Contains("\"type\": \"shape\"", json);
        Assert.Contains("\"pageHeader\"", json);
        Assert.Contains("\"dictionary\"", json);
        Assert.Contains("\"borders\": \"Left, Bottom\"", json);
        Assert.DoesNotContain("\"reportHeader\"", json);
        Assert.DoesNotContain("\"pageFooter\"", json);
        Assert.DoesNotContain("\"kind\"", json);
    }

    [Fact]
    public void A_hand_written_version_1_document_loads_with_defaults_for_everything_new()
    {
        const string json = """
        { "format": "art", "schemaVersion": 1, "name": "Old",
          "elements": [ { "type": "text", "text": "Hi {Name}", "x": 10, "y": 10, "width": 50, "height": 8, "repeatOnEveryPage": true },
                        { "type": "table", "dataSource": "Items", "columns": [ { "header": "N", "binding": "Name" } ] } ] }
        """;
        var design = _serializer.Deserialize(json);
        var text = Assert.IsType<TextElement>(design.Elements[0]);
        Assert.True(text.RepeatOnEveryPage);
        Assert.Equal((TextDirection.Auto, DigitStyle.Latin, BorderSides.None, 1.0, 0.0), (text.Direction, text.Digits, text.Borders, text.PaddingMm, text.Rotation));
        Assert.Empty(design.Dictionary.Variables);
        Assert.Null(design.PageHeader);
        Assert.IsType<TableElement>(design.Elements[1]);

        // and it still renders: repeating text on every page, table flowing
        var result = TestKit.Service().GenerateAsync(design, new ReportData().AddVariable("Name", "Ada").AddDataSource("Items", TestKit.Rows(2))).GetAwaiter().GetResult();
        Assert.True(PdfInspector.Parse(result.Content).HasText("Hi Ada"));
    }

    [Fact]
    public void Explicit_nulls_for_colours_survive_a_round_trip()
    {
        var d = new ReportDesign { Elements = [new ShapeElement { FillColor = null, StrokeColor = null }, new TextElement { FillColor = null }] };
        var back = _serializer.Deserialize(_serializer.Serialize(d));
        Assert.Null(Assert.IsType<ShapeElement>(back.Elements[0]).StrokeColor);
        Assert.Null(Assert.IsType<TextElement>(back.Elements[1]).FillColor);
    }
}

public class ValidatorV2Tests
{
    private readonly DesignValidator _validator = new();

    private static ReportDesign With(params ReportElement[] elements) => TestKit.Design(elements);

    [Fact]
    public void A_complete_v2_design_is_valid() => Assert.Empty(_validator.Validate(new ArtSerializer().Deserialize(new ArtSerializer().Serialize(SerializerV2Tests_Rich()))));

    private static ReportDesign SerializerV2Tests_Rich()
    {
        var d = With(new TextElement { Text = "x" }, new BarcodeElement(), new ShapeElement(),
            new RepeaterElement { DataSource = "S", Row = new Band { HeightMm = 5, Elements = [new TextElement()] } });
        d.PageHeader = new Band { HeightMm = 10 };
        d.PageFooter = new Band { HeightMm = 10 };
        return d;
    }

    [Fact]
    public void Flags_bad_bands()
    {
        var d = With();
        d.PageHeader = new Band { HeightMm = -1 };
        d.ReportFooter = new Band { HeightMm = -2 };
        var issues = _validator.Validate(d);
        Assert.Contains(issues, i => i.Contains("page header has a negative height"));
        Assert.Contains(issues, i => i.Contains("report footer has a negative height"));
    }

    [Fact]
    public void Flags_page_bands_that_leave_no_room_for_the_body()
    {
        var d = With();
        d.PageHeader = new Band { HeightMm = 150 };
        d.PageFooter = new Band { HeightMm = 130 };
        Assert.Contains(_validator.Validate(d), i => i.Contains("leave no room for the body"));
    }

    [Fact]
    public void Flags_tables_and_data_bands_outside_the_body()
    {
        var d = With();
        d.PageFooter = new Band { HeightMm = 10, Elements = [new RepeaterElement()] };
        Assert.Contains(_validator.Validate(d), i => i.Contains("can only be placed in the body"));
    }

    [Fact]
    public void Flags_incomplete_data_bands_and_checks_their_contents()
    {
        var rep = new RepeaterElement { DataSource = "", Row = new Band { HeightMm = 0, Elements = [new TextElement { FontSize = 0 }] } };
        var issues = _validator.Validate(With(rep));
        Assert.Contains(issues, i => i.Contains("needs a data source"));
        Assert.Contains(issues, i => i.Contains("row height"));
        Assert.Contains(issues, i => i.Contains("font size"));
    }

    [Fact]
    public void Flags_barcodes_without_content_or_with_an_unknown_level()
    {
        var issues = _validator.Validate(With(new BarcodeElement { Content = " ", ErrorCorrection = "Ultra" }));
        Assert.Contains(issues, i => i.Contains("needs barcode content"));
        Assert.Contains(issues, i => i.Contains("unknown error correction level"));
        Assert.Empty(_validator.Validate(With(new BarcodeElement { Symbology = BarcodeSymbology.Code128, ErrorCorrection = "Ultra" })));
    }

    [Fact]
    public void Flags_negative_stroke_padding_and_border()
    {
        var issues = _validator.Validate(With(new ShapeElement { StrokeWidthMm = -1 }, new TextElement { PaddingMm = -1 }));
        Assert.Contains(issues, i => i.Contains("negative stroke width"));
        Assert.Contains(issues, i => i.Contains("negative padding or border width"));
    }

    [Fact]
    public void Flags_duplicate_and_unnamed_dictionary_entries()
    {
        var d = With();
        d.Dictionary.Variables.AddRange([new VariableDefinition { Name = "A" }, new VariableDefinition { Name = "a" }, new VariableDefinition { Name = "" }]);
        d.Dictionary.DataSources.AddRange([new DataSourceDefinition { Name = "S" }, new DataSourceDefinition { Name = "S" }]);
        var issues = _validator.Validate(d);
        Assert.Contains(issues, i => i.Contains("variable 'A' is defined more than once"));
        Assert.Contains(issues, i => i.Contains("data source 'S' is defined more than once"));
        Assert.Contains(issues, i => i.Contains("needs a name"));
    }

    [Fact]
    public void Duplicate_ids_are_found_across_bands_and_the_body()
    {
        var a = new TextElement { Id = "same" };
        var d = With(new TextElement { Id = "same" });
        d.PageHeader = new Band { HeightMm = 10, Elements = [a] };
        Assert.Contains(_validator.Validate(d), i => i.Contains("'same' is used more than once"));
    }
}

public class SampleDataV2Tests
{
    [Fact]
    public void Covers_bands_repeater_rows_aggregates_and_barcodes()
    {
        var d = TestKit.Design();
        d.PageHeader = new Band { HeightMm = 10, Elements = [new TextElement { Text = "{Company} p{PageNumber}" }] };
        d.ReportFooter = new Band { HeightMm = 10, Elements = [new TextElement { Text = "{Sum(Lines.Amount)} {Count(Lines)}" }, new BarcodeElement { Content = "{Code}", Symbology = BarcodeSymbology.Code128 }] };
        d.Elements.Add(new RepeaterElement
        {
            DataSource = "Lines",
            Row = new Band { HeightMm = 6, Elements = [new TextElement { Text = "{Lines.Name} {.Qty} {Price} {Line}" }] },
        });

        var data = SampleData.CreateFor(d);
        var doc = TestKit.Layout().Layout(d, data);

        Assert.Empty(doc.Warnings);
        Assert.True(data.TryGetVariable("Company", out _));
        Assert.True(data.TryGetDataSource("Lines", out var rows));
        Assert.Equal(12, rows.Count);
        var resolver = new ValueResolver();
        Assert.True(resolver.TryResolve(rows[0], "Amount", out var amount));
        Assert.IsType<decimal>(amount);                                        // aggregated fields are numeric
    }

    [Fact]
    public void Uses_dictionary_types_defaults_and_images()
    {
        var d = TestKit.Design(new TextElement { Text = "{When:yyyy} {Total} {Flag}" }, new ImageElement { ImageKey = "logo" });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "When", Type = VariableType.Date });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "Total", Type = VariableType.Number, DefaultValue = "42" });
        d.Dictionary.Variables.Add(new VariableDefinition { Name = "Flag", Type = VariableType.Boolean });
        d.Dictionary.DataSources.Add(new DataSourceDefinition
        {
            Name = "People",
            Fields = [new DataFieldDefinition { Name = "Born", Type = VariableType.Date }, new DataFieldDefinition { Name = "Age", Type = VariableType.Number }],
        });

        var data = SampleData.CreateFor(d);
        data.TryGetVariable("When", out var when);
        data.TryGetVariable("Total", out var total);
        Assert.IsType<DateTime>(when);
        Assert.Equal(42m, total);
        Assert.True(data.TryGetImage("logo", out _));
        Assert.True(data.TryGetDataSource("People", out var people));
        var resolver = new ValueResolver();
        resolver.TryResolve(people[2], "Born", out var born);
        Assert.IsType<DateTime>(born);
    }

    [Fact]
    public void Fields_of_another_source_used_inside_a_row_are_not_turned_into_row_fields()
    {
        var d = TestKit.Design(new RepeaterElement
        {
            DataSource = "Lines",
            Row = new Band { HeightMm = 6, Elements = [new TextElement { Text = "{Header.Title}" }] },
        });
        d.Dictionary.DataSources.Add(new DataSourceDefinition { Name = "Header", Fields = [new DataFieldDefinition { Name = "Title" }] });
        var data = SampleData.CreateFor(d);

        Assert.Empty(TestKit.Layout().Layout(d, data).Warnings);
        data.TryGetDataSource("Header", out var header);
        Assert.True(new ValueResolver().TryResolve(header[0], "Title", out _));
    }

    [Fact]
    public void Table_footers_are_covered_too()
    {
        var table = TestKit.Table("Items", 10, ("Q", "Qty"));
        table.Columns[0].Footer = "{Sum(Items.Qty)}";
        var d = TestKit.Design(table);
        Assert.Empty(TestKit.Layout().Layout(d, SampleData.CreateFor(d)).Warnings);
    }
}
