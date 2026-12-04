using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Layout;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Core.Tests;

public class SortingTests
{
    private static object?[] Rows(params (string Name, object? Amount)[] rows) => rows.Select(r => (object?)new { r.Name, r.Amount }).ToArray();

    private static TextElement Cell(string text, double x = 0) => new() { Text = text, X = x, Width = 80, Height = 7, FontSize = 9 };

    private static RepeaterElement Band(params SortField[] sort) => new()
    {
        DataSource = "Items",
        X = 10,
        Y = 10,
        Width = 100,
        Header = new Band { HeightMm = 0 },
        Row = new Band { HeightMm = 7, Elements = [Cell("{.Name}")] },
        SortBy = sort.Length == 0 ? null : [.. sort],
    };

    private static List<string> Names(ReportDesign design, object?[] rows, List<string>? warnings = null)
    {
        var document = TestKit.Layout().Layout(design, new ReportData().AddDataSource("Items", rows));
        warnings?.AddRange(document.Warnings);
        return document.Pages.SelectMany(p => p.Items).OfType<TextItem>().SelectMany(t => t.Lines.Select(l => l.Text)).ToList();
    }

    private static readonly object?[] Fruit = Rows(("pear", 3), ("apple", 10), ("fig", 9), ("kiwi", null), ("banana", 10));

    [Fact]
    public void Without_a_sort_the_rows_keep_the_order_they_were_supplied_in() =>
        Assert.Equal(["pear", "apple", "fig", "kiwi", "banana"], Names(TestKit.Design(Band()), Fruit));

    [Fact]
    public void Text_sorts_ascending_and_descending()
    {
        Assert.Equal(["apple", "banana", "fig", "kiwi", "pear"], Names(TestKit.Design(Band(new SortField { Field = "Name" })), Fruit));
        Assert.Equal(["pear", "kiwi", "fig", "banana", "apple"], Names(TestKit.Design(Band(new SortField { Field = "Name", Descending = true })), Fruit));
    }

    [Fact]
    public void Numbers_sort_as_numbers_not_as_text_and_empty_values_come_first()
    {
        // as text "10" < "3" < "9"; as numbers 3 < 9 < 10. Equal amounts keep their supplied order (apple before banana).
        var names = Names(TestKit.Design(Band(new SortField { Field = "Amount" })), Fruit);
        Assert.Equal(["kiwi", "pear", "fig", "apple", "banana"], names);
        Assert.Equal(["apple", "banana", "fig", "pear", "kiwi"], Names(TestKit.Design(Band(new SortField { Field = "Amount", Descending = true })), Fruit));
    }

    [Fact]
    public void Several_keys_sort_by_the_first_then_the_next()
    {
        var names = Names(TestKit.Design(Band(new SortField { Field = "Amount", Descending = true }, new SortField { Field = "Name", Descending = true })), Fruit);
        Assert.Equal(["banana", "apple", "fig", "pear", "kiwi"], names);
    }

    [Fact]
    public void The_field_may_start_with_the_data_source_name_and_dates_sort_chronologically()
    {
        Assert.Equal(["kiwi", "pear", "fig", "apple", "banana"], Names(TestKit.Design(Band(new SortField { Field = "Items.Amount" })), Fruit));

        object?[] dated = [new { Name = "late", Day = new DateTime(2026, 12, 1) }, new { Name = "early", Day = new DateTime(2026, 1, 15) }, new { Name = "mid", Day = new DateTime(2026, 6, 30) }];
        Assert.Equal(["early", "mid", "late"], Names(TestKit.Design(Band(new SortField { Field = "Day" })), dated));
    }

    [Fact]
    public void Sorting_never_changes_the_supplied_data()
    {
        var rows = Rows(("b", 1), ("a", 2));
        Names(TestKit.Design(Band(new SortField { Field = "Name" })), rows);
        Assert.Equal("b", rows[0]!.GetType().GetProperty("Name")!.GetValue(rows[0]));
    }

    [Fact]
    public void A_sort_key_without_a_field_is_ignored_with_a_warning()
    {
        var warnings = new List<string>();
        Assert.Equal(["pear", "apple", "fig", "kiwi", "banana"], Names(TestKit.Design(Band(new SortField { Field = " " })), Fruit, warnings));
        Assert.Contains(warnings, w => w.Contains("sort key without a field"));
    }

    [Fact]
    public void A_field_the_rows_do_not_have_leaves_the_order_alone()
    {
        Assert.Equal(["pear", "apple", "fig", "kiwi", "banana"], Names(TestKit.Design(Band(new SortField { Field = "Missing" })), Fruit));
    }

    [Fact]
    public void Tables_sort_too()
    {
        var table = TestKit.Table("Items", 10, ("Name", "Name"));
        table.SortBy = [new SortField { Field = "Name" }];
        var names = Names(TestKit.Design(table), Fruit).Where(t => t != "Name").ToList();
        Assert.Equal(["apple", "banana", "fig", "kiwi", "pear"], names);
    }

    [Fact]
    public void Sorting_and_grouping_are_saved_only_when_used()
    {
        var serializer = new ArtSerializer();
        Assert.DoesNotContain("SortBy", serializer.Serialize(TestKit.Design(Band())));
        Assert.DoesNotContain("Groups", serializer.Serialize(TestKit.Design(Band())));

        var design = TestKit.Design(Band(new SortField { Field = "Name", Descending = true }));
        var loaded = Assert.IsType<RepeaterElement>(Assert.Single(serializer.Deserialize(serializer.Serialize(design)).Elements));
        var key = Assert.Single(loaded.SortBy!);
        Assert.Equal(("Name", true), (key.Field, key.Descending));
    }
}

public class GroupBandTests
{
    private static readonly object?[] Sales =
    [
        new { Category = "Fruit", Item = "pear", Amount = 3 },
        new { Category = "Dairy", Item = "milk", Amount = 4 },
        new { Category = "Fruit", Item = "apple", Amount = 10 },
        new { Category = "Dairy", Item = "cheese", Amount = 6 },
        new { Category = "Bakery", Item = "bread", Amount = 5 },
    ];

    private static TextElement Cell(string text) => new() { Text = text, X = 0, Width = 80, Height = 7, FontSize = 9 };

    private static Band BandOf(string text, double height = 7) => new() { HeightMm = height, Elements = [Cell(text)] };

    private static RepeaterElement Report(params GroupDefinition[] groups) => new()
    {
        DataSource = "Items",
        X = 10,
        Y = 10,
        Width = 100,
        Header = new Band { HeightMm = 0 },
        Row = BandOf("  {.Item}"),
        Groups = [.. groups],
    };

    private static GroupDefinition Category(GroupSort sort = GroupSort.Ascending, string footer = "end {.Category}: {Sum(Items.Amount)} of {Count()}") => new()
    {
        Name = "Category",
        Field = "Category",
        Sort = sort,
        Header = BandOf("== {.Category}"),
        Footer = footer.Length == 0 ? null : BandOf(footer),
    };

    private static LaidOutDocument Layout(ReportDesign design, object?[]? rows = null) =>
        TestKit.Layout().Layout(design, new ReportData().AddDataSource("Items", rows ?? Sales));

    private static List<string> Lines(LaidOutDocument document) =>
        document.Pages.SelectMany(p => p.Items).OfType<TextItem>().SelectMany(t => t.Lines.Select(l => l.Text)).ToList();

    [Fact]
    public void Each_group_prints_its_header_rows_and_footer_in_group_order()
    {
        var lines = Lines(Layout(TestKit.Design(Report(Category()))));

        Assert.Equal(
        [
            "== Bakery", "  bread", "end Bakery: 5 of 1",
            "== Dairy", "  milk", "  cheese", "end Dairy: 10 of 2",
            "== Fruit", "  pear", "  apple", "end Fruit: 13 of 2",
        ], lines);
    }

    [Fact]
    public void Group_totals_cover_the_group_while_the_data_band_footer_covers_everything()
    {
        var band = Report(Category());
        band.Footer = BandOf("all: {Sum(Items.Amount)} of {Count(Items)}");

        var lines = Lines(Layout(TestKit.Design(band)));

        Assert.Contains("end Fruit: 13 of 2", lines);
        Assert.Equal("all: 28 of 5", lines[^1]);
    }

    [Fact]
    public void A_descending_group_reverses_the_group_order_only()
    {
        var headers = Lines(Layout(TestKit.Design(Report(Category(GroupSort.Descending))))).Where(l => l.StartsWith("==")).ToList();
        Assert.Equal(["== Fruit", "== Dairy", "== Bakery"], headers);
    }

    [Fact]
    public void Rows_inside_a_group_follow_the_sort_keys()
    {
        var band = Report(Category());
        band.SortBy = [new SortField { Field = "Amount", Descending = true }];

        var lines = Lines(Layout(TestKit.Design(band)));

        Assert.Equal(["  cheese", "  milk"], lines.SkipWhile(l => l != "== Dairy").Skip(1).Take(2));
        Assert.Equal(["  apple", "  pear"], lines.SkipWhile(l => l != "== Fruit").Skip(1).Take(2));
    }

    [Fact]
    public void Without_sorting_a_group_starts_whenever_the_value_changes()
    {
        object?[] arrives =
        [
            new { Category = "A", Item = "1", Amount = 1 }, new { Category = "A", Item = "2", Amount = 2 },
            new { Category = "B", Item = "3", Amount = 3 }, new { Category = "A", Item = "4", Amount = 4 },
        ];

        var lines = Lines(Layout(TestKit.Design(Report(Category(GroupSort.None))), arrives));

        Assert.Equal(
        [
            "== A", "  1", "  2", "end A: 3 of 2",
            "== B", "  3", "end B: 3 of 1",
            "== A", "  4", "end A: 4 of 1",      // the data was not grouped, so A comes back as a new group
        ], lines);
    }

    [Fact]
    public void Nested_groups_open_outermost_first_and_close_innermost_first()
    {
        object?[] rows =
        [
            new { Region = "East", Category = "Fruit", Item = "pear", Amount = 1 },
            new { Region = "East", Category = "Dairy", Item = "milk", Amount = 2 },
            new { Region = "West", Category = "Fruit", Item = "fig", Amount = 4 },
            new { Region = "East", Category = "Fruit", Item = "apple", Amount = 8 },
        ];
        var region = new GroupDefinition { Name = "Region", Field = "Region", Header = BandOf("# {.Region}"), Footer = BandOf("total {.Region}: {Sum(Items.Amount)}") };
        var category = new GroupDefinition { Name = "Category", Field = "Category", Header = BandOf("== {.Category}"), Footer = BandOf("sub {.Category}: {Sum(Items.Amount)}") };

        var lines = Lines(Layout(TestKit.Design(Report(region, category)), rows));

        Assert.Equal(
        [
            "# East",
            "== Dairy", "  milk", "sub Dairy: 2",
            "== Fruit", "  pear", "  apple", "sub Fruit: 9",
            "total East: 11",
            "# West",
            "== Fruit", "  fig", "sub Fruit: 4",
            "total West: 4",
        ], lines);
    }

    [Fact]
    public void A_group_without_a_footer_prints_just_its_header()
    {
        var lines = Lines(Layout(TestKit.Design(Report(Category(footer: "")))));
        Assert.Equal(3, lines.Count(l => l.StartsWith("==")));
        Assert.DoesNotContain(lines, l => l.StartsWith("end"));
    }

    [Fact]
    public void Group_headers_read_the_first_row_and_footers_the_last_row()
    {
        var band = Report();
        band.Groups = [new GroupDefinition
        {
            Field = "Category", Header = BandOf("first: {.Item}"), Footer = BandOf("last: {.Item}"),
        }];
        object?[] rows = [new { Category = "A", Item = "one", Amount = 1 }, new { Category = "A", Item = "two", Amount = 2 }];

        Assert.Equal(["first: one", "  one", "  two", "last: two"], Lines(Layout(TestKit.Design(band), rows)));
    }

    [Fact]
    public void Group_bands_follow_the_group_row_numbers_and_zebra_stays_per_row()
    {
        var band = Report(Category());
        band.Row = BandOf("{Line}. {.Item}");
        var lines = Lines(Layout(TestKit.Design(band)));
        Assert.Equal(["1. bread", "2. milk", "3. cheese", "4. pear", "5. apple"], lines.Where(l => char.IsDigit(l[0])).ToList());
    }

    [Fact]
    public void An_empty_data_source_prints_no_groups_but_keeps_the_footer()
    {
        var band = Report(Category());
        band.Footer = BandOf("all: {Count(Items)}");
        Assert.Equal(["all: 0"], Lines(Layout(TestKit.Design(band), [])));
    }

    [Fact]
    public void A_group_without_a_field_is_ignored_with_a_warning()
    {
        var band = Report(new GroupDefinition { Name = "Broken", Field = "" });
        var document = Layout(TestKit.Design(band));
        Assert.Contains(document.Warnings, w => w.Contains("Broken") && w.Contains("no field"));
        Assert.Equal(Sales.Length, Lines(document).Count);
    }

    [Fact]
    public void A_group_header_never_ends_a_page_alone_and_groups_flow_over_pages()
    {
        var design = TestKit.Design(Report(Category()));
        design.Page.HeightMm = 60;   // 60 - margins leaves room for only a few 7 mm lines per page
        design.Page.MarginTopMm = 10;
        design.Page.MarginBottomMm = 10;

        var document = Layout(design);

        Assert.True(document.Pages.Count > 1);
        foreach (var page in document.Pages)
        {
            var last = page.Items.OfType<TextItem>().Select(t => t.Lines[0].Text).LastOrDefault();
            Assert.False(last?.StartsWith("==") ?? false, $"page ends with the group header '{last}'");
        }
        Assert.Equal(11, Lines(document).Count);   // nothing lost on the way
    }

    [Fact]
    public void Groups_are_saved_and_loaded_with_their_bands()
    {
        var serializer = new ArtSerializer();
        var design = TestKit.Design(Report(Category(GroupSort.Descending)));

        var loaded = Assert.IsType<RepeaterElement>(Assert.Single(serializer.Deserialize(serializer.Serialize(design)).Elements));

        var group = Assert.Single(loaded.Groups!);
        Assert.Equal(("Category", GroupSort.Descending), (group.Field, group.Sort));
        Assert.Equal("== {.Category}", Assert.IsType<TextElement>(Assert.Single(group.Header.Elements)).Text);
        Assert.NotNull(group.Footer);
        Assert.Equal(Lines(Layout(design)), Lines(Layout(serializer.Deserialize(serializer.Serialize(design)))));
    }

    [Fact]
    public void Group_bands_work_through_the_whole_pipeline_to_a_pdf()
    {
        var result = TestKit.Service().GenerateAsync(TestKit.Design(Report(Category())), new ReportData().AddDataSource("Items", Sales)).GetAwaiter().GetResult();
        Assert.True(result.Content.Length > 500);
        Assert.Empty(result.Warnings);
    }
}
