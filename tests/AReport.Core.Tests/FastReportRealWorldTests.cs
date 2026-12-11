using System.IO.Compression;
using System.Xml.Linq;
using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Import;
using AReport.Imaging;
using AReport.Layout;
using AReport.Model;
using AReport.Serialization;
using AReport.Services;

namespace AReport.Core.Tests;

/// <summary>
/// A real report written by a FastReport user (<c>Fixtures/RepRegisterTab2.frx</c>): a landscape production register with Persian
/// right-to-left text, a logo, a page header and footer, parameters only in the dictionary, FastReport's empty script skeleton, and a
/// data band whose data source ("Table") is assigned in code. It is the guard against the importer drifting from real files.
/// </summary>
public class FastReportRealWorldTests
{
    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "RepRegisterTab2.frx");

    private static ImportResult Import() => new FastReportImporter().ImportAllPagesFile(FixturePath).Single();

    private static readonly string[] TableFields =
    [
        "Line", "Size", "ProductType", "RegCode", "ProductStatus1", "ProductStatus2", "ProductStatus3",
        "ProductStatusSPC", "ProductStatusDepo", "ProductStatusEkh6", "ProductStatusEkh7", "ProductStatusEkh8",
    ];

    private static RepeaterElement Repeater(ReportDesign design) => Assert.IsType<RepeaterElement>(Assert.Single(design.Elements));

    private static IEnumerable<TextElement> AllTexts(ReportDesign design) =>
        new[] { design.ReportHeader, design.PageHeader, design.PageFooter, design.ReportFooter }
            .Where(b => b is not null).SelectMany(b => b!.Elements)
            .Concat(design.Elements.OfType<RepeaterElement>().SelectMany(r => r.Row.Elements))
            .OfType<TextElement>();

    private static object?[] Rows(int count) => Enumerable.Range(1, count).Select(i => (object?)new
    {
        Line = $"L{i:000}", Size = "30x30", ProductType = "Type", RegCode = $"R{i:000}",
        ProductStatus1 = i, ProductStatus2 = 0, ProductStatus3 = 0, ProductStatusSPC = 0, ProductStatusDepo = 0,
        ProductStatusEkh6 = 0, ProductStatusEkh7 = 0, ProductStatusEkh8 = 0,
    }).ToArray();

    private static ReportData Data(int rows) => new ReportData()
        .AddVariable("RepDate", "1405/01/01").AddVariable("RepTime", "10:30").AddVariable("RepFilter", "FILTER-X")
        .AddDataSource("Table", Rows(rows));

    private static List<(int Page, string Text)> Lines(LaidOutDocument document) =>
        document.Pages.SelectMany((page, index) => page.Items.OfType<TextItem>().SelectMany(t => t.Lines.Select(l => (index, l.Text)))).ToList();

    [Fact]
    public void The_real_report_is_part_of_the_test_run()
    {
        Assert.True(File.Exists(FixturePath), $"The fixture was not copied next to the test assembly: {FixturePath}");
        Assert.True(new FileInfo(FixturePath).Length > 10_000);
    }

    [Fact]
    public void It_imports_without_a_single_message()
    {
        // the empty script skeleton, the parameters-only dictionary and the data source set in code are all understood, not reported
        var result = Import();
        Assert.True(result.Messages.Count == 0, string.Join("\n", result.Messages.Select(m => $"{m.Severity}: {m.Text}")));
        Assert.Equal((1, 1), (result.PageNumber, result.PageCount));
        Assert.Equal("RepRegisterTab2", result.Design.Name);
    }

    [Fact]
    public void The_page_and_its_bands_are_as_designed()
    {
        var design = Import().Design;

        Assert.Equal((297.0, 210.0), (design.Page.WidthMm, design.Page.HeightMm));
        Assert.Equal((10.0, 10.0, 10.0, 10.0), (design.Page.MarginLeftMm, design.Page.MarginTopMm, design.Page.MarginRightMm, design.Page.MarginBottomMm));
        Assert.Equal(6, design.ReportHeader!.Elements.Count);       // frame, three headings, the date text and the logo
        Assert.Equal(16, design.PageHeader!.Elements.Count);        // frame, the filter text and the 14 column headings
        Assert.Single(design.PageFooter!.Elements);
        Assert.Null(design.ReportFooter);
        Assert.InRange(design.ReportHeader.HeightMm, 12, 13);
        Assert.InRange(design.PageHeader.HeightMm, 17, 18);
    }

    [Fact]
    public void The_data_band_repeats_over_the_table_set_in_code_with_one_cell_per_column()
    {
        var design = Import().Design;
        var repeater = Repeater(design);

        Assert.Equal(("Data1", "Table"), (repeater.Name, repeater.DataSource));
        Assert.Equal((10.0, 277.0), (repeater.X, repeater.Width));
        Assert.InRange(repeater.Row.HeightMm, 7, 8);
        Assert.Equal(14, repeater.Row.Elements.Count);

        var texts = repeater.Row.Elements.Cast<TextElement>().Select(t => t.Text).ToList();
        Assert.Equal("{Line}", texts[0]);                                            // [Row#]
        Assert.Equal(TableFields.Select(f => "{Table." + f + "}"), texts.Where(t => t.StartsWith("{Table.")));
        Assert.Contains(string.Empty, texts);                                        // the empty cell of the original is kept
    }

    [Fact]
    public void The_dictionary_describes_the_table_and_the_parameters()
    {
        var dictionary = Import().Design.Dictionary;

        var table = Assert.Single(dictionary.DataSources);
        Assert.Equal("Table", table.Name);
        Assert.Equal(TableFields, table.Fields.Select(f => f.Name));
        Assert.Contains("Supply a data source with this name", table.Description);
        Assert.Equal(["RepDate", "RepTime", "RepFilter"], dictionary.Variables.Select(v => v.Name));
    }

    [Fact]
    public void Persian_text_and_right_to_left_direction_are_kept_exactly()
    {
        var design = Import().Design;
        var document = XDocument.Load(FixturePath);

        // every plain text of the original (no [expression]) comes back unchanged
        var original = document.Descendants("TextObject").Select(t => (string?)t.Attribute("Text")).Where(t => !string.IsNullOrEmpty(t) && !t.Contains('[')).ToList();
        Assert.True(original.Count >= 15);
        var imported = AllTexts(design).Select(t => t.Text).ToHashSet();
        Assert.All(original, text => Assert.Contains(text!, imported));
        Assert.Contains(original, text => text!.Any(c => c is >= '\u0600' and <= '\u06FF'));   // it really is Persian text

        // and so does every right-to-left flag
        int rtlInFile = document.Descendants("TextObject").Count(t => string.Equals((string?)t.Attribute("RightToLeft"), "true", StringComparison.OrdinalIgnoreCase));
        Assert.True(rtlInFile > 0);
        Assert.Equal(rtlInFile, AllTexts(design).Count(t => t.Direction == TextDirection.RightToLeft));
    }

    [Fact]
    public void The_font_the_report_asks_for_is_kept_even_though_it_may_not_be_installed()
    {
        var families = AllTexts(Import().Design).Select(t => t.FontFamily).Distinct().ToList();
        Assert.Equal(["B Nazanin"], families);
    }

    [Fact]
    public void The_logo_is_an_embedded_picture_that_the_renderer_can_read()
    {
        var picture = Assert.Single(Import().Design.ReportHeader!.Elements.OfType<ImageElement>());
        Assert.False(string.IsNullOrEmpty(picture.EmbeddedImageBase64));
        Assert.True(ImageReader.TryRead(Convert.FromBase64String(picture.EmbeddedImageBase64!), out var image, out var error), error);
        Assert.True(image!.WidthPx > 0 && image.HeightPx > 0);
    }

    [Fact]
    public void A_few_rows_print_on_one_page_under_the_page_header_with_the_filter_and_row_numbers()
    {
        var design = Import().Design;

        var document = TestKit.Layout().Layout(design, Data(3));
        var lines = Lines(document);

        Assert.Single(document.Pages);
        foreach (var expected in new[] { "FILTER-X", "1405/01/01 - 10:30", "L001", "L002", "L003", "R001", "R003", "1", "2", "3" })
            Assert.Contains(lines, l => l.Text == expected);
        Assert.Equal(3, lines.Count(l => l.Text.StartsWith("L0")));
    }

    [Fact]
    public void Many_rows_flow_over_pages_that_each_repeat_the_page_header_and_footer_and_no_row_is_lost_or_doubled()
    {
        var design = Import().Design;
        const int total = 150;

        var document = TestKit.Layout().Layout(design, Data(total));
        var lines = Lines(document);

        Assert.True(document.Pages.Count >= 3, $"{document.Pages.Count} pages");
        for (int page = 0; page < document.Pages.Count; page++)
            Assert.Contains(lines, l => l.Page == page && l.Text == "FILTER-X");           // the page header on every page
        Assert.Equal(1, lines.Count(l => l.Text == "1405/01/01 - 10:30"));                   // the report header only once

        var rowLines = lines.Where(l => l.Text.StartsWith("L") && l.Text.Length == 4).Select(l => l.Text).ToList();
        Assert.Equal(Enumerable.Range(1, total).Select(i => $"L{i:000}"), rowLines.OrderBy(t => t, StringComparer.Ordinal));
    }

    [Fact]
    public void The_designers_layout_check_finds_no_errors_and_every_flag_is_about_the_missing_font_or_clipped_text()
    {
        var result = ReportServiceFactory.CreateChecker().Check(Import().Design, Data(5));

        Assert.False(result.HasErrors, string.Join("\n", result.Issues.Select(i => i.Message)));
        Assert.Equal(1, result.PageCount);
        Assert.All(result.Issues, issue =>
            Assert.True(issue.Message.Contains("was not found") || issue.Message.Contains("clipped") || issue.Message.Contains("does not fit"), issue.Message));
    }

    [Fact]
    public async Task It_renders_to_a_pdf_with_the_data_it_is_given()
    {
        var pdf = await TestKit.Service().GenerateAsync(Import().Design, Data(40));

        Assert.True(pdf.Content.Length > 5_000);
        Assert.StartsWith("%PDF", System.Text.Encoding.Latin1.GetString(pdf.Content, 0, 8));
        Assert.True(pdf.PageCount >= 1);
    }

    [Fact]
    public void The_imported_design_survives_saving_and_loading_with_the_same_result()
    {
        var design = Import().Design;
        var serializer = new ArtSerializer();
        var loaded = serializer.Deserialize(serializer.Serialize(design));

        Assert.Equal(
            string.Join("|", Lines(TestKit.Layout().Layout(design, Data(12))).Select(l => l.Page + ":" + l.Text)),
            string.Join("|", Lines(TestKit.Layout().Layout(loaded, Data(12))).Select(l => l.Page + ":" + l.Text)));
        Assert.Equal("Table", Repeater(loaded).DataSource);
        Assert.Equal(TableFields, loaded.Dictionary.DataSources.Single().Fields.Select(f => f.Name));
    }

    [Fact]
    public async Task The_saved_art_file_shows_the_persian_text_as_it_is_not_as_unicode_escapes()
    {
        var design = Import().Design;
        var serializer = new ArtSerializer();
        var path = Path.Combine(Path.GetTempPath(), "areport-real-" + Guid.NewGuid().ToString("N") + ".art");
        try
        {
            await serializer.SaveToFileAsync(design, path);
            var text = await File.ReadAllTextAsync(path);

            Assert.DoesNotContain("\\u06", text);
            var persianTexts = AllTexts(design).Select(t => t.Text)
                .Where(t => t.Any(c => c is >= '\u0600' and <= '\u06FF') && t.All(c => c is not ('\n' or '\r' or '"' or '\\'))).Distinct().ToList();
            Assert.True(persianTexts.Count >= 10, $"{persianTexts.Count} persian texts");
            Assert.All(persianTexts, persian => Assert.Contains(persian, text));

            Assert.Equal(AllTexts(design).Select(t => t.Text), AllTexts(await serializer.LoadFromFileAsync(path)).Select(t => t.Text));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_text_the_file_path_and_the_compressed_file_all_give_the_same_design()
    {
        var folder = Path.Combine(Path.GetTempPath(), "areport-real-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var importer = new FastReportImporter();
            var fromFile = importer.ImportFile(FixturePath);
            var fromText = importer.Import(File.ReadAllText(FixturePath), "RepRegisterTab2");

            var packed = Path.Combine(folder, "RepRegisterTab2.frx");
            using (var output = File.Create(packed))
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
                gzip.Write(File.ReadAllBytes(FixturePath));
            var fromPacked = importer.ImportFile(packed);

            // every import gives its elements new random ids; apart from those the designs are identical
            var serializer = new ArtSerializer();
            string Json(ReportDesign design) => System.Text.RegularExpressions.Regex.Replace(serializer.Serialize(design), "\"id\": \"[0-9a-f]{32}\"", "\"id\": \"-\"");
            var expected = Json(fromFile.Design);
            Assert.Equal(expected, Json(fromText.Design));
            Assert.Equal(expected, Json(fromPacked.Design));
            Assert.Empty(fromPacked.Messages);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
