using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Import;
using AReport.Layout;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Core.Tests;

public class StimulsoftGroupAndSortImportTests
{
    private readonly StimulsoftImporter _importer = new();

    private static string Mrt(string components, string dictionary = "") => $"""
        <?xml version="1.0" encoding="utf-8" standalone="yes"?>
        <StiSerializer version="1.02" type="Net" application="StiReport">
          <Dictionary Ref="1" type="Dictionary" isKey="true">{dictionary}</Dictionary>
          <ReportName>Demo</ReportName>
          <ReportUnit>Inches</ReportUnit>
          <Pages isList="true" count="1">
            <Page1 Ref="2" type="Page" isKey="true">
              <Components isList="true" count="1">{components}</Components>
              <Margins>0.39,0.39,0.39,0.39</Margins>
              <PageHeight>11.69</PageHeight>
              <PageWidth>8.27</PageWidth>
            </Page1>
          </Pages>
        </StiSerializer>
        """;

    private static string Text(string name, string rect, string text) =>
        $"""<{name} Ref="9" type="Text" isKey="true"><ClientRectangle>{rect}</ClientRectangle><Name>{name}</Name><Text>{text}</Text></{name}>""";

    private static string Band(string kind, string name, string rect, string children, string extra = "") =>
        $"""<{name} Ref="7" type="{kind}" isKey="true"><ClientRectangle>{rect}</ClientRectangle><Components isList="true" count="1">{children}</Components><Name>{name}</Name>{extra}</{name}>""";

    private static string DataBand(string extra = "", string name = "DataBand1", string y = "1") =>
        Band("DataBand", name, $"0,{y},7.49,0.3", Text("D1", "0,0,1,0.3", "{Items.Name}"), "<DataSourceName>Items</DataSourceName>" + extra);

    private static string GroupHeader(string condition, string name = "GroupHeaderBand1", string y = "0.5", string extra = "") =>
        Band("GroupHeaderBand", name, $"0,{y},7.49,0.4", Text("G" + name, "0.2,0,3,0.4", "{" + condition + "}"), $"<Condition>{{{condition}}}</Condition>" + extra);

    private static string GroupFooter(string name = "GroupFooterBand1", string y = "1.3", string text = "Total {Sum(Items.Price)} of {Count(GroupHeaderBand1)}") =>
        Band("GroupFooterBand", name, $"0,{y},7.49,0.4", Text("F" + name, "0.2,0,3,0.4", text));

    private static RepeaterElement Repeater(ImportResult result) => Assert.IsType<RepeaterElement>(Assert.Single(result.Design.Elements));

    // ---------- sorting ----------

    [Fact]
    public void A_data_band_sort_becomes_sort_fields_in_order()
    {
        string sort = "<Sort isList=\"true\" count=\"4\"><value>ASC</value><value>Name</value><value>DESC</value><value>Unit_x0020_Price</value></Sort>";
        var result = _importer.Import(Mrt(DataBand(sort)));

        var keys = Repeater(result).SortBy!;
        Assert.Equal([("Name", false), ("Unit Price", true)], keys.Select(k => (k.Field, k.Descending)));
        Assert.DoesNotContain(result.Messages, m => m.Text.Contains("Sorting"));
    }

    [Theory]
    [InlineData("<Sort>something odd</Sort>")]
    [InlineData("<Sort isList=\"true\" count=\"1\"><value>ASC</value></Sort>")]                          // a direction without a column
    [InlineData("<Sort isList=\"true\" count=\"2\"><value>UP</value><value>Name</value></Sort>")]       // not ASC or DESC
    public void A_sort_that_cannot_be_understood_is_reported_not_guessed(string sort)
    {
        var result = _importer.Import(Mrt(DataBand(sort)));
        Assert.Null(Repeater(result).SortBy);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("could not be understood"));
    }

    [Fact]
    public void A_data_band_without_a_sort_has_none()
    {
        var result = _importer.Import(Mrt(DataBand()));
        Assert.Null(Repeater(result).SortBy);
        Assert.Empty(result.Messages);
    }

    // ---------- groups ----------

    [Fact]
    public void A_group_header_and_footer_around_a_data_band_become_a_group()
    {
        var result = _importer.Import(Mrt(GroupHeader("Items.Category") + DataBand() + GroupFooter()));

        var repeater = Repeater(result);
        Assert.Equal("Items", repeater.DataSource);
        var group = Assert.Single(repeater.Groups!);
        Assert.Equal(("GroupHeaderBand1", "Items.Category", GroupSort.Ascending), (group.Name, group.Field, group.Sort));
        Assert.Equal(0.4 * 25.4, group.Header.HeightMm, 2);
        Assert.Equal("{Items.Category}", Assert.IsType<TextElement>(Assert.Single(group.Header.Elements)).Text);
        Assert.Equal(0.2 * 25.4, group.Header.Elements[0].X, 2);
        Assert.Equal(0.4 * 25.4, group.Footer!.HeightMm, 2);
        Assert.Equal("Total {Sum(Items.Price)} of {Count(Items)}", Assert.IsType<TextElement>(Assert.Single(group.Footer.Elements)).Text);   // a band name counts the data source
        Assert.False(result.HasWarnings);
        Assert.Equal(0, repeater.Header.HeightMm);   // the group header is not mistaken for a column header
    }

    [Theory]
    [InlineData("Descending", GroupSort.Descending)]
    [InlineData("None", GroupSort.None)]
    [InlineData("Ascending", GroupSort.Ascending)]
    public void The_group_sort_direction_is_kept(string direction, GroupSort expected)
    {
        var result = _importer.Import(Mrt(GroupHeader("Items.Category", extra: $"<SortDirection>{direction}</SortDirection>") + DataBand()));
        Assert.Equal(expected, Assert.Single(Repeater(result).Groups!).Sort);
    }

    [Fact]
    public void Nested_groups_keep_their_order_and_footers_close_innermost_first()
    {
        string comps = GroupHeader("Items.Region", "GroupHeaderBand1", "0.2") + GroupHeader("Items.Category", "GroupHeaderBand2", "0.7")
            + DataBand(y: "1.2")
            + GroupFooter("GroupFooterBand2", "1.5", "inner") + GroupFooter("GroupFooterBand1", "1.9", "outer");

        var groups = Repeater(_importer.Import(Mrt(comps))).Groups!;

        Assert.Equal(["Items.Region", "Items.Category"], groups.Select(g => g.Field));
        Assert.Equal("outer", Assert.IsType<TextElement>(Assert.Single(groups[0].Footer!.Elements)).Text);
        Assert.Equal("inner", Assert.IsType<TextElement>(Assert.Single(groups[1].Footer!.Elements)).Text);
    }

    [Fact]
    public void A_group_by_an_expression_is_skipped_with_its_footer_and_reported()
    {
        string comps = GroupHeader("Items.Price * 2") + DataBand() + GroupFooter();
        var result = _importer.Import(Mrt(comps));

        Assert.Null(Repeater(result).Groups);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("not a plain field") && m.Text.Contains("GroupHeaderBand1"));
    }

    [Fact]
    public void A_skipped_group_keeps_the_footers_of_the_other_groups_in_place()
    {
        // the inner group (by an expression) is skipped; its footer is the first one after the data band
        string comps = GroupHeader("Items.Region", "GroupHeaderBand1", "0.2") + GroupHeader("Items.Price + 1", "GroupHeaderBand2", "0.7")
            + DataBand(y: "1.2") + GroupFooter("GroupFooterBand2", "1.5", "inner") + GroupFooter("GroupFooterBand1", "1.9", "outer");

        var group = Assert.Single(Repeater(_importer.Import(Mrt(comps))).Groups!);

        Assert.Equal("Items.Region", group.Field);
        Assert.Equal("outer", Assert.IsType<TextElement>(Assert.Single(group.Footer!.Elements)).Text);
    }

    [Fact]
    public void Group_bands_without_a_data_band_or_a_header_are_reported()
    {
        var headerOnly = _importer.Import(Mrt(GroupHeader("Items.Category")));
        Assert.Contains(headerOnly.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("GroupHeaderBand1") && m.Text.Contains("no data band"));

        var footerOnly = _importer.Import(Mrt(GroupFooter()));
        Assert.Contains(footerOnly.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("GroupFooterBand1") && m.Text.Contains("no data band"));

        var extraFooter = _importer.Import(Mrt(DataBand() + GroupFooter()));
        Assert.Contains(extraFooter.Messages, m => m.Text.Contains("no group header"));
    }

    [Fact]
    public void Group_options_that_are_not_supported_are_reported()
    {
        var result = _importer.Import(Mrt(GroupHeader("Items.Category", extra: "<KeepGroupTogether>True</KeepGroupTogether><NewPageBefore>True</NewPageBefore>") + DataBand()));
        Assert.Contains(result.Messages, m => m.Text.Contains("KeepGroupTogether"));
        Assert.Contains(result.Messages, m => m.Text.Contains("NewPageBefore"));
        Assert.NotNull(Repeater(result).Groups);   // the group itself still imports
    }

    [Fact]
    public async Task An_imported_grouped_and_sorted_report_renders_with_group_totals()
    {
        string comps = GroupHeader("Items.Category") + DataBand("<Sort isList=\"true\" count=\"2\"><value>DESC</value><value>Price</value></Sort>") + GroupFooter(text: "Sub {Sum(Items.Price)}");
        var design = _importer.Import(Mrt(comps)).Design;
        // the data band shows the name; add a visible group header text with the category
        var serializer = new ArtSerializer();
        design = serializer.Deserialize(serializer.Serialize(design));

        object?[] rows =
        [
            new { Category = "B", Name = "b1", Price = 1 }, new { Category = "A", Name = "a1", Price = 2 },
            new { Category = "A", Name = "a2", Price = 5 }, new { Category = "B", Name = "b2", Price = 7 },
        ];
        var document = TestKit.Layout().Layout(design, new ReportData().AddDataSource("Items", rows));
        var texts = document.Pages.SelectMany(p => p.Items).OfType<TextItem>().SelectMany(t => t.Lines.Select(l => l.Text)).ToList();

        Assert.Equal(["A", "a2", "a1", "Sub 7", "B", "b2", "b1", "Sub 8"], texts);
        Assert.Empty(document.Warnings);

        var pdf = await TestKit.Service().GenerateAsync(design, new ReportData().AddDataSource("Items", rows));
        Assert.True(pdf.Content.Length > 500);
    }
}

public class StimulsoftMultiPageImportTests
{
    private readonly StimulsoftImporter _importer = new();

    private const string TwoPages = """
        <?xml version="1.0" encoding="utf-8" standalone="yes"?>
        <StiSerializer version="1.02" type="Net" application="StiReport">
          <Dictionary Ref="1" type="Dictionary" isKey="true">
            <Variables isList="true" count="1"><value>,Title,Title,Title,System.String,Hello</value></Variables>
            <Relations isList="true" count="1"><Rel1 Ref="50" type="DataRelation" isKey="true"/></Relations>
          </Dictionary>
          <ReportName>Monthly</ReportName>
          <ReportUnit>Millimeters</ReportUnit>
          <Pages isList="true" count="3">
            <Page1 Ref="2" type="Page" isKey="true">
              <Components isList="true" count="1">
                <T1 Ref="9" type="Text" isKey="true"><ClientRectangle>10,10,50,8</ClientRectangle><n>T1</n><Text>first page</Text></T1>
              </Components>
              <Margins>10,10,10,10</Margins><Name>Summary</Name><PageHeight>297</PageHeight><PageWidth>210</PageWidth>
            </Page1>
            <Page2 Ref="3" type="Page" isKey="true">
              <Components isList="true" count="1">
                <T2 Ref="10" type="Text" isKey="true"><ClientRectangle>5,5,50,8</ClientRectangle><n>T2</n><Text>second page</Text></T2>
              </Components>
              <Margins>5,5,5,5</Margins><Name>Details</Name><PageHeight>148</PageHeight><PageWidth>210</PageWidth>
            </Page2>
            <Page3 Ref="4" type="Page" isKey="true">
              <Components isList="true" count="0"/>
              <Margins>10,10,10,10</Margins><PageHeight>297</PageHeight><PageWidth>210</PageWidth>
            </Page3>
          </Pages>
        </StiSerializer>
        """;

    [Fact]
    public void Every_page_becomes_its_own_design_with_its_own_size_and_name()
    {
        var results = _importer.ImportAllPages(TwoPages);

        Assert.Equal(3, results.Count);
        Assert.Equal([1, 2, 3], results.Select(r => r.PageNumber));
        Assert.All(results, r => Assert.Equal(3, r.PageCount));
        Assert.Equal(["Monthly", "Monthly - Details", "Monthly - Page 3"], results.Select(r => r.Design.Name));
        Assert.Equal([297.0, 148.0, 297.0], results.Select(r => r.Design.Page.HeightMm));
        Assert.Equal(["first page", "second page"], results.Take(2).Select(r => Assert.IsType<TextElement>(Assert.Single(r.Design.Elements)).Text));
        Assert.Empty(results[2].Design.Elements);
    }

    [Fact]
    public void Each_design_gets_the_dictionary_and_they_do_not_share_it()
    {
        var results = _importer.ImportAllPages(TwoPages);

        Assert.All(results, r => Assert.Equal("Title", Assert.Single(r.Design.Dictionary.Variables).Name));
        results[0].Design.Dictionary.Variables[0].DefaultValue = "changed";
        Assert.Equal("Hello", results[1].Design.Dictionary.Variables[0].DefaultValue);
    }

    [Fact]
    public void Dictionary_warnings_are_listed_once_with_the_first_page()
    {
        var results = _importer.ImportAllPages(TwoPages);

        Assert.Contains(results[0].Messages, m => m.Text.Contains("Data relations"));
        Assert.DoesNotContain(results[1].Messages, m => m.Text.Contains("Data relations"));
        Assert.DoesNotContain(results[0].Messages, m => m.Text.Contains("only page 1"));
    }

    [Fact]
    public void Importing_one_design_still_returns_the_first_page_and_says_the_rest_was_left_out()
    {
        var result = _importer.Import(TwoPages);

        Assert.Equal("Monthly", result.Design.Name);
        Assert.Contains(result.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("3 pages") && m.Text.Contains("only page 1 was converted") && m.Text.Contains("separate .art files"));
    }

    [Fact]
    public void A_single_page_report_gives_one_result_without_a_page_warning()
    {
        var single = TwoPages[..TwoPages.IndexOf("<Page2", StringComparison.Ordinal)] + "</Pages></StiSerializer>";
        var results = _importer.ImportAllPages(single);

        var only = Assert.Single(results);
        Assert.Equal((1, 1), (only.PageNumber, only.PageCount));
        Assert.DoesNotContain(only.Messages, m => m.Text.Contains("pages"));
        Assert.Equal("Monthly", only.Design.Name);
    }

    [Fact]
    public void Files_are_read_page_by_page_too()
    {
        var path = Path.Combine(Path.GetTempPath(), "areport-pages-" + Guid.NewGuid().ToString("N") + ".mrt");
        try
        {
            File.WriteAllText(path, TwoPages);
            Assert.Equal(3, _importer.ImportAllPagesFile(path).Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Bad_files_are_rejected_the_same_way()
    {
        Assert.Throws<ReportException>(() => _importer.ImportAllPages("<html/>"));
        Assert.Throws<ReportException>(() => _importer.ImportAllPages("nope"));
        Assert.Throws<ReportException>(() => _importer.ImportAllPages("""<StiSerializer><Pages/></StiSerializer>"""));
    }
}
