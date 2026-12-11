using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Import;
using AReport.Layout;
using AReport.Model;
using AReport.Services;

namespace AReport.Core.Tests;

public class FastReportDictionaryImportTests
{
    private readonly FastReportImporter _importer = new();

    private static string Frx(string dictionary, string pages = "<ReportPage Name=\"Page1\"/>", string rootAttributes = "", string extra = "") =>
        $"""<?xml version="1.0" encoding="utf-8"?><Report {rootAttributes}><Dictionary>{dictionary}</Dictionary>{extra}{pages}</Report>""";

    private ImportResult Import(string dictionary, string extra = "", string rootAttributes = "") =>
        _importer.Import(Frx(dictionary, extra: extra, rootAttributes: rootAttributes));

    [Fact]
    public void Data_sources_become_dictionary_entries_with_typed_fields()
    {
        const string dictionary = """
            <XmlDataConnection Name="Connection" ConnectionString="rijcmlYm">
              <TableDataSource Name="Products" ReferenceName="Data.Products" DataType="System.Int32" Enabled="true">
                <Column Name="ProductName" DataType="System.String"/>
                <Column Name="UnitPrice" DataType="System.Decimal"/>
                <Column Name="Added" DataType="System.DateTime"/>
                <Column Name="Active" DataType="System.Boolean"/>
                <Column Name="Photo" DataType="System.Byte[]"/>
              </TableDataSource>
            </XmlDataConnection>
            """;

        var result = Import(dictionary);

        var source = Assert.Single(result.Design.Dictionary.DataSources);
        Assert.Equal("Products", source.Name);
        Assert.Equal(
            [("ProductName", VariableType.Text), ("UnitPrice", VariableType.Number), ("Added", VariableType.Date), ("Active", VariableType.Boolean), ("Photo", VariableType.Text)],
            source.Fields.Select(f => (f.Name, f.Type)));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("connections"));
    }

    [Fact]
    public void An_alias_names_the_source_and_nested_columns_become_dotted_fields()
    {
        const string dictionary = """
            <BusinessObjectDataSource Name="Customers1" Alias="Customers" PropName="Customers">
              <Column Name="Name" DataType="System.String"/>
              <Column Name="Address" DataType="System.Object"><Column Name="City" DataType="System.String"/><Column Name="Zip" DataType="System.Int32"/></Column>
            </BusinessObjectDataSource>
            """;

        var source = Assert.Single(Import(dictionary).Design.Dictionary.DataSources);

        Assert.Equal("Customers", source.Name);
        Assert.Equal(["Name", "Address.City", "Address.Zip"], source.Fields.Select(f => f.Name));
    }

    [Fact]
    public void Parameters_become_variables_with_the_value_they_hold()
    {
        const string dictionary = """
            <Parameter Name="Title" DataType="System.String" Expression="&quot;Monthly \&quot;sales\&quot;&quot;"/>
            <Parameter Name="Limit" DataType="System.Int32" Expression="100"/>
            <Parameter Name="Flag" DataType="System.Boolean" Expression="true"/>
            <Parameter Name="Today" DataType="System.DateTime" Expression="DateTime.Now"/>
            <Parameter Name="Empty" DataType="System.String"/>
            """;

        var result = Import(dictionary);
        var variables = result.Design.Dictionary.Variables.ToDictionary(v => v.Name);

        Assert.Equal("Monthly \"sales\"", variables["Title"].DefaultValue);
        Assert.Equal((VariableType.Number, "100"), (variables["Limit"].Type, variables["Limit"].DefaultValue));
        Assert.Equal((VariableType.Boolean, "true"), (variables["Flag"].Type, variables["Flag"].DefaultValue));
        Assert.Equal((VariableType.Date, (string?)null), (variables["Today"].Type, variables["Today"].DefaultValue));
        Assert.Null(variables["Empty"].DefaultValue);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("'Today'") && m.Text.Contains("DateTime.Now"));
    }

    [Fact]
    public void Report_wide_features_that_are_not_imported_are_reported_once()
    {
        const string dictionary = """<Relation Name="Rel" ParentDataSource="A" ChildDataSource="B" ParentColumns="Id" ChildColumns="AId"/>""";
        const string extra = "<ScriptText>public class ReportScript { }</ScriptText><DialogPage Name=\"Form1\" Width=\"300\" Height=\"200\"/>";

        var result = Import(dictionary, extra, "BaseReport=\"Base.frx\"");

        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("relations"));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("script"));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("inherits") && m.Text.Contains("Base.frx"));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("Dialog"));
    }

    [Fact]
    public void An_empty_script_is_not_reported() =>
        Assert.DoesNotContain(Import("", "<ScriptText>   </ScriptText>").Messages, m => m.Text.Contains("script"));
}

public class FastReportDataBandImportTests
{
    private readonly FastReportImporter _importer = new();

    private const string W = "718.2";

    private const string Dictionary = """
        <TableDataSource Name="Products" Alias="Items">
          <Column Name="Category" DataType="System.String"/><Column Name="Name" DataType="System.String"/><Column Name="Price" DataType="System.Decimal"/>
        </TableDataSource>
        """;

    private static string Frx(string bands, string totals = "", string pageAttributes = "") => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Report><Dictionary>{Dictionary}{totals}</Dictionary><ReportPage Name="Page1" {pageAttributes}>{bands}</ReportPage></Report>
        """;

    private static string Cell(string text, string extra = "") => $"""<TextObject Name="Cell" Width="300" Height="18.9" Text="{text}" {extra}/>""";

    private static string Data(string children, string attributes = "", string name = "Data1", string top = "60") =>
        $"""<DataBand Name="{name}" Top="{top}" Width="{W}" Height="18.9" DataSource="Products" {attributes}>{children}</DataBand>""";

    private ImportResult Import(string xml) => _importer.Import(xml);

    private static RepeaterElement Repeater(ImportResult result, int index = 0) => result.Design.Elements.OfType<RepeaterElement>().ElementAt(index);

    // ---------- plain data bands ----------

    [Fact]
    public void A_data_band_with_its_header_and_footer_becomes_a_repeater()
    {
        string bands = Data(
            Cell("[Items.Name]", "Left=\"37.8\"")
            + $"""<DataHeaderBand Name="Head" Top="37.8" Width="{W}" Height="22.68">{Cell("Name")}</DataHeaderBand>"""
            + $"""<DataFooterBand Name="Foot" Top="85" Width="{W}" Height="18.9">{Cell("end")}</DataFooterBand>""");

        var result = Import(Frx(bands));
        var repeater = Repeater(result);

        Assert.Equal(("Data1", "Items"), (repeater.Name, repeater.DataSource));
        Assert.Equal((10.0, 190.0), (repeater.X, repeater.Width));                  // left margin + band left
        Assert.Equal(20.0, repeater.Y, 2);                                          // top margin 10 + the header's top (37.8 units = 10 mm)
        Assert.Equal(6.0, repeater.Header.HeightMm, 2);
        Assert.Equal(5.0, repeater.Row.HeightMm, 2);
        Assert.Equal(5.0, repeater.Footer!.HeightMm, 2);
        Assert.Equal("{Items.Name}", Assert.IsType<TextElement>(Assert.Single(repeater.Row.Elements)).Text);
        Assert.Equal(10.0, repeater.Row.Elements[0].X, 2);
        Assert.Equal("Name", Assert.IsType<TextElement>(Assert.Single(repeater.Header.Elements)).Text);
        Assert.Equal("end", Assert.IsType<TextElement>(Assert.Single(repeater.Footer.Elements)).Text);
        Assert.False(repeater.RepeatHeaderOnEveryPage);
        Assert.Empty(result.Messages);
    }

    [Fact]
    public void A_header_that_repeats_on_every_page_says_so()
    {
        string bands = Data(Cell("[Items.Name]") + $"""<DataHeaderBand Name="Head" Top="37.8" Width="{W}" Height="18.9" RepeatOnEveryPage="true">{Cell("Name")}</DataHeaderBand>""");
        Assert.True(Repeater(Import(Frx(bands))).RepeatHeaderOnEveryPage);
    }

    [Fact]
    public void Column_header_and_footer_bands_on_the_page_attach_to_the_data_band()
    {
        string bands = $"""<ColumnHeaderBand Name="CH" Top="37.8" Width="{W}" Height="18.9">{Cell("Name")}</ColumnHeaderBand>"""
            + Data(Cell("[Items.Name]"))
            + $"""<ColumnFooterBand Name="CF" Top="90" Width="{W}" Height="18.9">{Cell("foot")}</ColumnFooterBand>""";

        var repeater = Repeater(Import(Frx(bands)));

        Assert.Equal("Name", Assert.IsType<TextElement>(Assert.Single(repeater.Header.Elements)).Text);
        Assert.True(repeater.RepeatHeaderOnEveryPage);                           // a column header prints on every page
        Assert.Equal("foot", Assert.IsType<TextElement>(Assert.Single(repeater.Footer!.Elements)).Text);
    }

    [Fact]
    public void A_child_band_under_the_data_band_becomes_part_of_every_row()
    {
        string bands = Data(Cell("[Items.Name]") + $"""<ChildBand Name="C" Top="80" Width="{W}" Height="18.9">{Cell("[Items.Category]")}</ChildBand>""");

        var row = Repeater(Import(Frx(bands))).Row;

        Assert.Equal(10.0, row.HeightMm, 2);
        Assert.Equal(["{Items.Name}", "{Items.Category}"], row.Elements.Cast<TextElement>().Select(t => t.Text));
        Assert.Equal([0.0, 5.0], row.Elements.Select(e => e.Y));
    }

    [Fact]
    public void A_row_fill_and_the_even_row_style_give_a_background_and_a_zebra_colour()
    {
        string xml = $"""
            <Report><Dictionary>{Dictionary}</Dictionary>
              <Styles><Style Name="EvenRows" Fill.Color="WhiteSmoke" ApplyBorder="false"/></Styles>
              <ReportPage Name="Page1">{Data(Cell("[Items.Name]"), "Fill.Color=\"LightYellow\" EvenStyle=\"EvenRows\"")}</ReportPage></Report>
            """;

        var repeater = Repeater(Import(xml));

        Assert.Equal("#F5F5F5", repeater.ZebraColor);
        var background = Assert.IsType<ShapeElement>(repeater.Row.Elements[0]);
        Assert.Equal("#FFFFE0", background.FillColor);
    }

    [Fact]
    public void Options_that_are_not_supported_on_a_data_band_are_reported()
    {
        var messages = Import(Frx(Data(Cell("[Items.Name]"), "Filter=\"[Items.Price] &gt; 5\" Columns.Count=\"2\" StartNewPage=\"true\""))).Messages;

        Assert.Contains(messages, m => m.Text.Contains("filter expression") && m.Text.Contains("'Data1'"));
        Assert.Contains(messages, m => m.Text.Contains("several columns"));
        Assert.Contains(messages, m => m.Text.Contains("StartNewPage"));
    }

    [Fact]
    public void A_data_band_without_a_data_source_prints_once_so_its_objects_are_placed_on_the_page()
    {
        string bands = $"""<DataBand Name="Once" Top="75.6" Width="{W}" Height="37.8" Fill.Color="Gold">{Cell("hello", "Left=\"37.8\" Top=\"3.78\"")}</DataBand>""";

        var result = Import(Frx(bands));

        Assert.Empty(result.Design.Elements.OfType<RepeaterElement>());
        var background = Assert.IsType<ShapeElement>(result.Design.Elements[0]);
        Assert.Equal((10.0, 30.0, 190.0, 10.0, "#FFD700"), (background.X, background.Y, background.Width, background.Height, background.FillColor));
        var text = Assert.IsType<TextElement>(result.Design.Elements[1]);
        Assert.Equal(("hello", 20.0, 31.0), (text.Text, text.X, text.Y));            // margin + band top (20 mm) + object offsets
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("'Once'") && m.Text.Contains("once"));
    }

    [Fact]
    public void A_detail_band_is_imported_on_its_own_with_a_master_detail_warning()
    {
        string bands = Data(Cell("[Items.Category]") + Data(Cell("[Items.Name]"), name: "Detail1", top: "100"));

        var result = Import(Frx(bands));

        Assert.Equal(["Data1", "Detail1"], result.Design.Elements.OfType<RepeaterElement>().Select(r => r.Name));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("'Detail1'") && m.Text.Contains("master-detail"));
    }

    [Fact]
    public void Several_data_bands_keep_their_order()
    {
        string bands = Data(Cell("[Items.Name]"), name: "First", top: "60") + Data(Cell("[Items.Price]"), name: "Second", top: "200");
        Assert.Equal(["First", "Second"], Import(Frx(bands)).Design.Elements.OfType<RepeaterElement>().Select(r => r.Name));
    }

    // ---------- sorting ----------

    [Fact]
    public void Sort_keys_keep_their_order_and_direction()
    {
        string sort = """<Sort><Sort Expression="[Items.Category]"/><Sort Expression="[Products.Price]" Descending="true"/></Sort>""";
        var keys = Repeater(Import(Frx(Data(Cell("[Items.Name]") + sort)))).SortBy!;

        Assert.Equal([("Items.Category", false), ("Items.Price", true)], keys.Select(k => (k.Field, k.Descending)));
    }

    [Fact]
    public void A_sort_by_an_expression_is_reported_and_not_guessed()
    {
        string sort = """<Sort><Sort Expression="[[Items.Name].ToUpper()]"/></Sort>""";
        var result = Import(Frx(Data(Cell("[Items.Name]") + sort)));

        Assert.Null(Repeater(result).SortBy);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("could not be understood"));
    }

    [Fact]
    public void A_data_band_without_a_sort_has_none() => Assert.Null(Repeater(Import(Frx(Data(Cell("[Items.Name]"))))).SortBy);

    // ---------- groups ----------

    private static string Group(string condition, string inner, string name = "GroupHeader1", string attributes = "", string footer = "", string top = "40") =>
        $"""<GroupHeaderBand Name="{name}" Top="{top}" Width="{W}" Height="22.68" Condition="{condition}" {attributes}>{Cell("== [Items.Category]")}{inner}{footer}</GroupHeaderBand>""";

    private static string GroupFooter(string text, string name = "GroupFooter1") =>
        $"""<GroupFooterBand Name="{name}" Top="100" Width="{W}" Height="18.9">{Cell(text)}</GroupFooterBand>""";

    [Fact]
    public void A_group_by_a_plain_field_becomes_a_group_with_header_and_footer()
    {
        string bands = Group("[Items.Category]", Data(Cell("[Items.Name]")), footer: GroupFooter("end"), attributes: "SortOrder=\"Descending\"");

        var result = Import(Frx(bands));
        var repeater = Repeater(result);

        var group = Assert.Single(repeater.Groups!);
        Assert.Equal(("GroupHeader1", "Items.Category", GroupSort.Descending), (group.Name, group.Field, group.Sort));
        Assert.Equal(6.0, group.Header.HeightMm, 2);
        Assert.Equal("== {Items.Category}", Assert.IsType<TextElement>(Assert.Single(group.Header.Elements)).Text);
        Assert.Equal("end", Assert.IsType<TextElement>(Assert.Single(group.Footer!.Elements)).Text);
        Assert.Equal(20.58, repeater.Y, 2);                                          // top margin 10 + the group header's top (40 units)
        Assert.Empty(result.Messages);
    }

    [Theory]
    [InlineData("SortOrder=\"None\"", GroupSort.None)]
    [InlineData("SortOrder=\"Ascending\"", GroupSort.Ascending)]
    [InlineData("", GroupSort.Ascending)]
    public void The_group_sort_order_is_kept(string attributes, GroupSort expected) =>
        Assert.Equal(expected, Assert.Single(Repeater(Import(Frx(Group("[Items.Category]", Data(Cell("x")), attributes: attributes)))).Groups!).Sort);

    [Fact]
    public void Nested_groups_keep_their_order_and_each_has_its_own_footer()
    {
        string inner = Group("[Items.Name]", Data(Cell("[Items.Price]")), "GroupHeader2", footer: GroupFooter("inner", "GroupFooter2"), top: "70");
        var result = Import(Frx(Group("[Items.Category]", inner, footer: GroupFooter("outer"))));

        var groups = Repeater(result).Groups!;
        Assert.Equal(["Items.Category", "Items.Name"], groups.Select(g => g.Field));
        Assert.Equal("outer", Assert.IsType<TextElement>(Assert.Single(groups[0].Footer!.Elements)).Text);
        Assert.Equal("inner", Assert.IsType<TextElement>(Assert.Single(groups[1].Footer!.Elements)).Text);
    }

    [Fact]
    public void A_group_by_an_expression_is_skipped_with_its_footer_but_the_rows_are_still_imported()
    {
        var result = Import(Frx(Group("[[Items.Name].Substring(0, 1)]", Data(Cell("[Items.Name]")), footer: GroupFooter("end"))));

        Assert.Null(Repeater(result).Groups);
        Assert.Equal("{Items.Name}", Assert.IsType<TextElement>(Assert.Single(Repeater(result).Row.Elements)).Text);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("GroupHeader1") && m.Text.Contains("not a plain field"));
    }

    [Fact]
    public void A_skipped_group_keeps_the_other_groups_footers_in_place()
    {
        string inner = Group("[[Items.Name].Length]", Data(Cell("x")), "GroupHeader2", footer: GroupFooter("inner", "GroupFooter2"), top: "70");
        var groups = Repeater(Import(Frx(Group("[Items.Category]", inner, footer: GroupFooter("outer"))))).Groups!;

        var only = Assert.Single(groups);
        Assert.Equal("Items.Category", only.Field);
        Assert.Equal("outer", Assert.IsType<TextElement>(Assert.Single(only.Footer!.Elements)).Text);
    }

    [Fact]
    public void Group_options_that_are_not_supported_are_reported_and_the_group_still_imports()
    {
        var result = Import(Frx(Group("[Items.Category]", Data(Cell("x")), attributes: "KeepTogether=\"true\" StartNewPage=\"true\" RepeatOnEveryPage=\"true\"")));

        Assert.NotNull(Repeater(result).Groups);
        foreach (var option in new[] { "KeepTogether", "StartNewPage", "RepeatOnEveryPage" })
            Assert.Contains(result.Messages, m => m.Text.Contains(option));
    }

    [Fact]
    public void A_group_header_without_a_data_band_is_reported() =>
        Assert.Contains(Import(Frx(Group("[Items.Category]", ""))).Messages, m => m.Text.Contains("GroupHeader1") && m.Text.Contains("no data band"));

    // ---------- totals ----------

    private const string Totals = """
        <Total Name="SumPrice" Expression="[Items.Price]" Evaluator="Data1" PrintOn="GroupFooter1"/>
        <Total Name="Rows" TotalType="Count" Evaluator="Data1"/>
        <Total Name="Average" TotalType="Avg" Expression="[Products.Price]" Evaluator="Data1"/>
        <Total Name="Cheapest" TotalType="Min" Expression="[Items.Price]" Evaluator="Data1"/>
        <Total Name="Dearest" TotalType="Max" Expression="[Items.Price]" Evaluator="Data1"/>
        <Total Name="Weighted" Expression="[[Items.Price] * 2]" Evaluator="Data1"/>
        <Total Name="Distinct" TotalType="CountDistinct" Expression="[Items.Category]" Evaluator="Data1"/>
        """;

    [Theory]
    [InlineData("[SumPrice]", "{Sum(Items.Price)}")]
    [InlineData("[Rows]", "{Count(Items)}")]
    [InlineData("[Average]", "{Avg(Items.Price)}")]
    [InlineData("[Cheapest]", "{Min(Items.Price)}")]
    [InlineData("[Dearest]", "{Max(Items.Price)}")]
    [InlineData("Total: [SumPrice] of [Rows]", "Total: {Sum(Items.Price)} of {Count(Items)}")]
    public void Totals_become_aggregate_placeholders_over_their_data_source(string source, string expected)
    {
        var result = Import(Frx(Data(Cell("[Items.Name]")) + $"""<ReportSummaryBand Name="S" Top="200" Width="{W}" Height="18.9">{Cell(source)}</ReportSummaryBand>""", Totals));
        Assert.Equal(expected, Assert.IsType<TextElement>(Assert.Single(result.Design.ReportFooter!.Elements)).Text);
    }

    [Theory]
    [InlineData("[Weighted]", "not a single field")]
    [InlineData("[Distinct]", "not supported")]
    public void Totals_that_cannot_be_converted_are_shown_as_text_with_one_warning(string source, string reason)
    {
        var result = Import(Frx(Data(Cell("[Items.Name]")) + $"""<ReportSummaryBand Name="S" Top="200" Width="{W}" Height="18.9">{Cell(source)}</ReportSummaryBand>""", Totals));

        Assert.Equal(source, Assert.IsType<TextElement>(Assert.Single(result.Design.ReportFooter!.Elements)).Text);
        var warning = Assert.Single(result.Messages, m => m.Severity == ImportSeverity.Warning);
        Assert.Contains(reason, warning.Text);
    }

    // ---------- whole reports ----------

    private const string SalesReport = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Report>
          <Dictionary>
            <TableDataSource Name="Items"><Column Name="Category" DataType="System.String"/><Column Name="Name" DataType="System.String"/><Column Name="Price" DataType="System.Decimal"/></TableDataSource>
            <Total Name="SubTotal" Expression="[Items.Price]" Evaluator="Data1" PrintOn="GroupFooter1"/>
            <Total Name="CountItems" TotalType="Count" Evaluator="Data1" PrintOn="GroupFooter1"/>
            <Total Name="GrandTotal" Expression="[Items.Price]" Evaluator="Data1" PrintOn="ReportSummary1"/>
          </Dictionary>
          <ReportPage Name="Page1" Watermark.Enabled="false">
            <ReportTitleBand Name="ReportTitle1" Width="{W}" Height="37.8"><TextObject Name="Title" Width="300" Height="18.9" Text="Sales report"/></ReportTitleBand>
            <GroupHeaderBand Name="GroupHeader1" Top="41.8" Width="{W}" Height="22.68" Condition="[Items.Category]" SortOrder="Ascending">
              <TextObject Name="G" Width="300" Height="18.9" Text="== [Items.Category]"/>
              <DataBand Name="Data1" Top="68" Width="{W}" Height="18.9" DataSource="Items">
                <TextObject Name="Row" Width="300" Height="18.9" Text="  [Items.Name] [Items.Price]"/>
                <Sort><Sort Expression="[Items.Price]" Descending="true"/></Sort>
              </DataBand>
              <GroupFooterBand Name="GroupFooter1" Top="90" Width="{W}" Height="18.9"><TextObject Name="F" Width="300" Height="18.9" Text="Sub [SubTotal] of [CountItems]"/></GroupFooterBand>
            </GroupHeaderBand>
            <ReportSummaryBand Name="ReportSummary1" Top="115" Width="{W}" Height="18.9"><TextObject Name="All" Width="300" Height="18.9" Text="All [GrandTotal]"/></ReportSummaryBand>
          </ReportPage>
        </Report>
        """;

    private static object?[] Rows() =>
    [
        new { Category = "Fruit", Name = "pear", Price = 3 }, new { Category = "Dairy", Name = "milk", Price = 4 },
        new { Category = "Fruit", Name = "apple", Price = 10 }, new { Category = "Dairy", Name = "cheese", Price = 6 },
    ];

    [Fact]
    public void An_imported_grouped_sorted_report_lays_out_with_group_and_grand_totals()
    {
        var result = Import(SalesReport);
        Assert.Empty(result.Messages);

        var document = TestKit.Layout().Layout(result.Design, new ReportData().AddDataSource("Items", Rows()));
        // reading order on the page: top to bottom
        var lines = document.Pages.SelectMany(p => p.Items).OfType<TextItem>().OrderBy(t => t.YMm).SelectMany(t => t.Lines.Select(l => l.Text)).ToList();

        Assert.Equal(
        [
            "Sales report",
            "== Dairy", "  cheese 6", "  milk 4", "Sub 10 of 2",
            "== Fruit", "  apple 10", "  pear 3", "Sub 13 of 2",
            "All 23",
        ], lines);
        Assert.Empty(document.Warnings);
    }

    [Fact]
    public async Task An_imported_report_renders_to_a_pdf_and_passes_the_designers_layout_check()
    {
        var design = Import(SalesReport).Design;
        var data = new ReportData().AddDataSource("Items", Rows());

        Assert.True(ReportServiceFactory.CreateChecker().Check(design, data).IsClean);
        var pdf = await TestKit.Service().GenerateAsync(design, data);
        Assert.True(pdf.Content.Length > 800);
        Assert.Empty(pdf.Warnings);
    }

    [Fact]
    public void The_imported_design_survives_saving_and_loading()
    {
        var design = Import(SalesReport).Design;
        var serializer = new AReport.Serialization.ArtSerializer();
        var loaded = serializer.Deserialize(serializer.Serialize(design));

        string Lines(ReportDesign d) => string.Join("|", TestKit.Layout().Layout(d, new ReportData().AddDataSource("Items", Rows()))
            .Pages.SelectMany(p => p.Items).OfType<TextItem>().OrderBy(t => t.YMm).SelectMany(t => t.Lines.Select(l => l.Text)));
        Assert.Equal(Lines(design), Lines(loaded));
    }
}

public class FastReportMultiPageImportTests
{
    private readonly FastReportImporter _importer = new();

    private const string ThreePages = """
        <?xml version="1.0" encoding="utf-8"?>
        <Report>
          <Dictionary>
            <Parameter Name="Title" DataType="System.String" Expression="&quot;Hello&quot;"/>
            <Relation Name="R1" ParentDataSource="A" ChildDataSource="B"/>
          </Dictionary>
          <ReportPage Name="Summary" PaperWidth="210" PaperHeight="297">
            <ReportTitleBand Name="T1" Width="718.2" Height="37.8"><TextObject Name="a" Width="100" Height="18.9" Text="first page"/></ReportTitleBand>
          </ReportPage>
          <ReportPage Name="Details" PaperWidth="210" PaperHeight="148" LeftMargin="5" TopMargin="5" RightMargin="5" BottomMargin="5">
            <ReportTitleBand Name="T2" Width="718.2" Height="37.8"><TextObject Name="b" Width="100" Height="18.9" Text="second page"/></ReportTitleBand>
          </ReportPage>
          <ReportPage Name="Empty"/>
          <DialogPage Name="Form1" Width="300" Height="200"/>
        </Report>
        """;

    [Fact]
    public void Every_report_page_becomes_its_own_design_with_its_own_size_and_name()
    {
        var results = _importer.ImportAllPages(ThreePages, "Monthly");

        Assert.Equal(3, results.Count);
        Assert.Equal([1, 2, 3], results.Select(r => r.PageNumber));
        Assert.All(results, r => Assert.Equal(3, r.PageCount));
        Assert.Equal(["Monthly", "Monthly - Details", "Monthly - Empty"], results.Select(r => r.Design.Name));
        Assert.Equal([297.0, 148.0, 297.0], results.Select(r => r.Design.Page.HeightMm));
        Assert.Equal(["first page", "second page"], results.Take(2).Select(r => Assert.IsType<TextElement>(Assert.Single(r.Design.ReportHeader!.Elements)).Text));
        Assert.Null(results[2].Design.ReportHeader);
    }

    [Fact]
    public void Each_design_gets_the_dictionary_and_the_report_wide_messages_are_listed_once()
    {
        var results = _importer.ImportAllPages(ThreePages, "Monthly");

        Assert.All(results, r => Assert.Equal("Title", Assert.Single(r.Design.Dictionary.Variables).Name));
        results[0].Design.Dictionary.Variables[0].DefaultValue = "changed";
        Assert.Equal("Hello", results[1].Design.Dictionary.Variables[0].DefaultValue);

        Assert.Contains(results[0].Messages, m => m.Text.Contains("relations"));
        Assert.Contains(results[0].Messages, m => m.Text.Contains("Dialog"));
        Assert.DoesNotContain(results[1].Messages, m => m.Text.Contains("relations"));
        Assert.DoesNotContain(results[1].Messages, m => m.Text.Contains("Dialog"));
    }

    [Fact]
    public void Importing_one_design_returns_the_first_page_and_says_the_rest_was_left_out()
    {
        var result = _importer.Import(ThreePages, "Monthly");

        Assert.Equal("Monthly", result.Design.Name);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("3 pages") && m.Text.Contains("only page 1 was converted") && m.Text.Contains("separate .art files"));
    }

    [Fact]
    public void A_single_page_report_gives_one_result_without_a_page_warning()
    {
        var results = _importer.ImportAllPages("""<Report><ReportPage Name="Page1"/></Report>""", "One");

        var only = Assert.Single(results);
        Assert.Equal((1, 1), (only.PageNumber, only.PageCount));
        Assert.Equal("One", only.Design.Name);
        Assert.DoesNotContain(only.Messages, m => m.Text.Contains("pages"));
    }

    [Fact]
    public void Files_are_read_page_by_page_too()
    {
        var path = Path.Combine(Path.GetTempPath(), "areport-pages-" + Guid.NewGuid().ToString("N") + ".frx");
        try
        {
            File.WriteAllText(path, ThreePages);
            Assert.Equal(3, _importer.ImportAllPagesFile(path).Count);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class ColorNamesTests
{
    [Theory]
    [InlineData("Firebrick", "#B22222")]
    [InlineData("firebrick", "#B22222")]
    [InlineData(" WhiteSmoke ", "#F5F5F5")]
    [InlineData("Black", "#000000")]
    [InlineData("White", "#FFFFFF")]
    [InlineData("Red", "#FF0000")]
    [InlineData("Green", "#008000")]
    [InlineData("Gray", "#808080")]
    [InlineData("DarkSeaGreen", "#8FBC8F")]
    [InlineData("LightGoldenrodYellow", "#FAFAD2")]
    public void Known_names_have_their_net_values(string name, string hex)
    {
        Assert.True(ColorNames.TryGet(name, out var actual));
        Assert.Equal(hex, actual);
    }

    [Fact]
    public void Unknown_names_are_not_colours() => Assert.False(ColorNames.TryGet("Nonsense", out _));

    [Fact]
    public void The_table_covers_the_net_named_colours() => Assert.True(ColorNames.Count >= 140);

    [Fact]
    public void The_stimulsoft_importer_now_knows_every_net_colour_name()
    {
        Assert.Equal("#B22222", StimulsoftImporter.ColorHex("Firebrick"));
        Assert.Equal("#F5F5F5", StimulsoftImporter.ColorHex("WhiteSmoke"));
    }
}

public class FastReportRuntimeDataImportTests
{
    private readonly FastReportImporter _importer = new();

    private const string W = "1047.06";

    // The script FastReport writes into every report: usings, a class and empty event handlers.
    private const string BoilerplateScript = "using System;\r\nusing System.Collections;\r\nusing System.Windows.Forms;\r\nusing FastReport;\r\nusing FastReport.Data;\r\n\r\nnamespace FastReport\r\n{\r\n  public class ReportScript\r\n  {\r\n\r\n    private void Data1_AfterData(object sender, EventArgs e)\r\n    {\r\n     \r\n     }\r\n\r\n    private void Data1_AfterPrint(object sender, EventArgs e)\r\n    {\r\n\r\n    }\r\n\r\n    private void ReportSummary1_BeforePrint(object sender, EventArgs e)\r\n    {\r\n     }\r\n  }\r\n}\r\n";

    // ---------- the script ----------

    [Fact]
    public void The_empty_script_skeleton_that_fastreport_writes_is_not_reported()
    {
        Assert.Null(FastReportImporter.ScriptLogic(BoilerplateScript));
        Assert.Null(FastReportImporter.ScriptLogic(null));
        Assert.Null(FastReportImporter.ScriptLogic("   \r\n "));
        Assert.Null(FastReportImporter.ScriptLogic("namespace FastReport { public class ReportScript { private void A(object s, EventArgs e) { /* nothing here */ // really\n } } }"));
    }

    [Fact]
    public void A_script_with_code_is_reported_with_the_names_of_the_methods_that_have_a_body()
    {
        const string script = """
            using System;
            namespace FastReport
            {
              public class ReportScript
              {
                private void Empty_AfterPrint(object sender, EventArgs e) { }

                private void Data1_BeforePrint(object sender, EventArgs e)
                {
                  if (Report.GetColumnValue("Table.Size") == null) { Text5.Text = "n/a"; }
                }

                public string Describe(int n) { return n > 0 ? "yes" : "no"; }
              }
            }
            """;

        Assert.Equal(["Data1_BeforePrint", "Describe"], FastReportImporter.ScriptLogic(script));
    }

    [Fact]
    public void Script_code_that_is_not_a_method_still_counts_as_code()
    {
        var other = FastReportImporter.ScriptLogic("namespace FastReport { public class ReportScript { int counter = 5; } }");
        Assert.NotNull(other);
        Assert.Empty(other);
    }

    [Fact]
    public void The_import_report_warns_about_real_script_code_only()
    {
        string Frx(string script) => $"""<Report><ScriptText>{System.Security.SecurityElement.Escape(script)}</ScriptText><ReportPage Name="Page1"/></Report>""";

        Assert.DoesNotContain(_importer.Import(Frx(BoilerplateScript)).Messages, m => m.Text.Contains("script"));

        var warned = _importer.Import(Frx("namespace FastReport { public class ReportScript { void Data1_BeforePrint(object s, EventArgs e) { Total = 1; } } }"));
        var message = Assert.Single(warned.Messages, m => m.Text.Contains("script"));
        Assert.Equal(ImportSeverity.Warning, message.Severity);
        Assert.Contains("Data1_BeforePrint", message.Text);
    }

    // ---------- a data band whose source is set in code ----------

    private static string Cell(string text, string left = "0") => $"""<TextObject Name="C{left}" Left="{left}" Width="100" Height="28.35" Text="{text}"/>""";

    private static string Report(string dataBand, string dictionary = "", string extraBands = "") => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Report ScriptLanguage="CSharp">
          <ScriptText>{System.Security.SecurityElement.Escape(BoilerplateScript)}</ScriptText>
          <Dictionary>{dictionary}</Dictionary>
          <ReportPage Name="Page1" Landscape="true" PaperWidth="297" PaperHeight="210">
            <ReportTitleBand Name="ReportTitle1" Width="{W}" Height="47.25"><TextObject Name="Title" Width="400" Height="18.9" Text="[RepDate] - [RepTime]"/></ReportTitleBand>
            <PageHeaderBand Name="PageHeader1" Top="50.95" Width="{W}" Height="30"><TextObject Name="H1" Width="100" Height="18.9" Text="Line" Border.Lines="All"/><TextObject Name="H2" Left="100" Width="100" Height="18.9" Text="Size" Border.Lines="All"/></PageHeaderBand>
            {dataBand}
            {extraBands}
          </ReportPage>
        </Report>
        """;

    private const string Parameters = """<Parameter Name="RepDate" DataType="System.String"/><Parameter Name="RepTime" DataType="System.String"/>""";

    private static string DataBandWithoutSource(string cells = null!) =>
        $"""<DataBand Name="Data1" Top="121.81" Width="{W}" Height="29.35" AfterPrintEvent="Data1_AfterPrint" AfterDataEvent="Data1_AfterData">{cells ?? Cell("[Row#]") + Cell("[Table.Line]", "100") + Cell("[Table.Size]", "200")}</DataBand>""";

    [Fact]
    public void A_data_band_without_a_source_repeats_over_the_source_its_fields_refer_to()
    {
        var result = _importer.Import(Report(DataBandWithoutSource(), Parameters));

        var repeater = Assert.IsType<RepeaterElement>(Assert.Single(result.Design.Elements));
        Assert.Equal(("Data1", "Table"), (repeater.Name, repeater.DataSource));
        Assert.Equal(["{Line}", "{Table.Line}", "{Table.Size}"], repeater.Row.Elements.Cast<TextElement>().Select(t => t.Text));

        var source = Assert.Single(result.Design.Dictionary.DataSources);
        Assert.Equal("Table", source.Name);
        Assert.Equal(["Line", "Size"], source.Fields.Select(f => f.Name));
        Assert.Equal(["RepDate", "RepTime"], result.Design.Dictionary.Variables.Select(v => v.Name));

        // nothing is lost, so there is no message; the dictionary says where the source came from
        Assert.Empty(result.Messages);
        Assert.Contains("'Data1'", source.Description);
        Assert.Contains("Supply a data source with this name", source.Description);
    }

    [Fact]
    public void A_data_band_without_a_source_infers_nested_fields_inside_container_objects()
    {
        const string nestedCell = """
            <ContainerObject Name="Outer" Width="200" Height="30">
              <ContainerObject Name="Inner" Width="200" Height="30">
                <TextObject Name="City" Width="100" Height="18.9" Text="[Table.Address.City]"/>
              </ContainerObject>
            </ContainerObject>
            """;

        var result = _importer.Import(Report(DataBandWithoutSource(nestedCell)));

        var repeater = Assert.IsType<RepeaterElement>(Assert.Single(result.Design.Elements));
        Assert.Equal("Table", repeater.DataSource);
        Assert.Equal("{Table.Address.City}", Assert.IsType<TextElement>(Assert.Single(repeater.Row.Elements)).Text);
        var source = Assert.Single(result.Design.Dictionary.DataSources);
        Assert.Equal(["Address.City"], source.Fields.Select(f => f.Name));
        Assert.Empty(result.Messages);

        var data = new ReportData().AddDataSource("Table", new object?[]
        {
            new { Address = new { City = "Tehran" } },
            new { Address = new { City = "Shiraz" } },
        });
        var cities = TestKit.Layout().Layout(result.Design, data).Pages
            .SelectMany(page => page.Items)
            .OfType<TextItem>()
            .SelectMany(item => item.Lines)
            .Select(line => line.Text)
            .Where(text => text is "Tehran" or "Shiraz");
        Assert.Equal(["Tehran", "Shiraz"], cities);
    }

    [Fact]
    public void An_imported_report_like_this_prints_a_row_for_every_item_of_the_source_it_is_given()
    {
        var design = _importer.Import(Report(DataBandWithoutSource(), Parameters)).Design;
        var data = new ReportData().AddVariable("RepDate", "1405/01/01").AddVariable("RepTime", "10:30").AddDataSource("Table", new object?[]
        {
            new { Line = "L1", Size = "30x30" }, new { Line = "L2", Size = "60x60" }, new { Line = "L3", Size = "20x20" },
        });

        var document = TestKit.Layout().Layout(design, data);
        var lines = document.Pages.SelectMany(p => p.Items).OfType<TextItem>().OrderBy(t => t.YMm).ThenBy(t => t.XMm).SelectMany(t => t.Lines.Select(l => l.Text)).ToList();

        // the page header comes first, then the report title (FastReport's default order), then one row per item
        Assert.Equal(["Line", "Size", "1405/01/01 - 10:30", "1", "L1", "30x30", "2", "L2", "60x60", "3", "L3", "20x20"], lines);
        Assert.Empty(document.Warnings);
    }

    [Fact]
    public void The_source_is_taken_from_the_dictionary_when_the_report_defines_it()
    {
        const string dictionary = """<TableDataSource Name="Table1" Alias="Table"><Column Name="Line" DataType="System.String"/><Column Name="Size" DataType="System.String"/></TableDataSource>""";
        var result = _importer.Import(Report(DataBandWithoutSource(), dictionary + Parameters));

        Assert.Equal("Table", Assert.IsType<RepeaterElement>(Assert.Single(result.Design.Elements)).DataSource);
        Assert.Single(result.Design.Dictionary.DataSources);                     // not added twice
    }

    [Fact]
    public void A_source_that_already_exists_in_the_dictionary_keeps_its_own_description()
    {
        const string dictionary = """<TableDataSource Name="Table1" Alias="Table" Description="the register"><Column Name="Line" DataType="System.String"/></TableDataSource>""";
        var result = _importer.Import(Report(DataBandWithoutSource(), dictionary));
        Assert.Null(Assert.Single(result.Design.Dictionary.DataSources).Description);   // untouched: only inferred sources are described
    }

    [Fact]
    public void Fields_of_several_sources_are_reported_and_the_most_used_wins()
    {
        string cells = Cell("[Table.A]") + Cell("[Table.B]", "100") + Cell("[Other.C]", "200");
        var result = _importer.Import(Report(DataBandWithoutSource(cells)));

        Assert.Equal("Table", Assert.IsType<RepeaterElement>(Assert.Single(result.Design.Elements)).DataSource);
        var warning = Assert.Single(result.Messages);
        Assert.Equal(ImportSeverity.Warning, warning.Severity);
        Assert.Contains("Other, Table", warning.Text);
        Assert.Contains("'Table'", warning.Text);
    }

    [Fact]
    public void The_most_used_source_wins_and_parameters_and_totals_are_not_sources()
    {
        const string dictionary = """<Total Name="Sum1" Expression="[Table.Amount]"/><Parameter Name="Filter.Name" DataType="System.String"/>""";
        string cells = Cell("[Table.A]") + Cell("[Table.B]", "100") + Cell("[Other.C]", "200") + Cell("[Sum1] [Filter.Name]", "300");

        var result = _importer.Import(Report(DataBandWithoutSource(cells), dictionary));

        var repeater = Assert.IsType<RepeaterElement>(Assert.Single(result.Design.Elements));
        Assert.Equal("Table", repeater.DataSource);
        Assert.Equal(["A", "B"], Assert.Single(result.Design.Dictionary.DataSources).Fields.Select(f => f.Name));
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("several data sources"));
    }

    [Fact]
    public void A_data_band_that_shows_no_fields_still_prints_once()
    {
        var result = _importer.Import(Report(DataBandWithoutSource(Cell("[Row#]") + Cell("[RepDate]", "100") + Cell("fixed", "200")), Parameters));

        Assert.Empty(result.Design.Elements.OfType<RepeaterElement>());
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("'Data1'") && m.Text.Contains("once"));
        Assert.Empty(result.Design.Dictionary.DataSources);
    }

    [Fact]
    public void Fields_in_the_header_and_footer_of_the_band_count_towards_its_source()
    {
        string bands = $"""
            <DataBand Name="Data1" Top="121.81" Width="{W}" Height="29.35">{Cell("[Row#]")}
              <DataHeaderBand Name="Head" Top="100" Width="{W}" Height="18.9">{Cell("[Table.Title]")}</DataHeaderBand>
            </DataBand>
            """;
        var repeater = Assert.IsType<RepeaterElement>(Assert.Single(_importer.Import(Report(bands)).Design.Elements));
        Assert.Equal("Table", repeater.DataSource);
    }

    [Fact]
    public void A_report_like_this_one_imports_without_a_single_warning_and_renders_to_a_pdf()
    {
        // RTL headings, parameters only in the dictionary, boilerplate script, event handlers named on the band, landscape page
        string rtl = """<TextObject Name="Right" Left="700" Width="300" Height="18.9" Text="[Table.Line]" HorzAlign="Center" RightToLeft="true" Font="Tahoma, 10pt"/>""";
        var result = _importer.Import(Report(DataBandWithoutSource(Cell("[Row#]") + rtl + Cell("[Table.Size]", "100")), Parameters));

        Assert.DoesNotContain(result.Messages, m => m.Severity == ImportSeverity.Warning);
        Assert.Equal((297.0, 210.0), (result.Design.Page.WidthMm, result.Design.Page.HeightMm));

        var data = new ReportData().AddVariable("RepDate", "d").AddVariable("RepTime", "t").AddDataSource("Table", new object?[] { new { Line = "a", Size = "b" } });
        var pdf = TestKit.Service().GenerateAsync(result.Design, data).GetAwaiter().GetResult();
        Assert.True(pdf.Content.Length > 800);
    }
}
