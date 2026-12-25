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
/// A real report written by a Stimulsoft user (<c>Fixtures/ExitAction-Detail_6_Main.mrt</c>): an A4 gate-exit permit with Persian
/// right-to-left text, a logo in the page header, a one-column list over a business object (<c>TagMovementPrintDto</c>) whose band has
/// height 0 and grows with its cells, a big signature and transport form as the footer, 28 report variables with Persian names, and
/// leftover empty picture placeholders. It is the guard against the importer drifting from real files.
/// </summary>
public class StimulsoftRealWorldTests
{
    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "ExitAction-Detail_6_Main.mrt");

    private static ImportResult Import() => new StimulsoftImporter().ImportAllPagesFile(FixturePath).Single();

    private const string Source = "TagMovementPrintDto";

    /// <summary>
    /// Variables that texts of the report use but that the 28 declared in its dictionary do not include (the original relies on them
    /// being set from code). Found by reading the placeholders, so the test data can supply them.
    /// </summary>
    private static IReadOnlyList<string> UndeclaredVariables(ReportDesign design)
    {
        var declared = design.Dictionary.Variables.Select(v => v.Name).ToHashSet();
        var system = new HashSet<string> { "PageNumber", "PageCount", "Line" };
        return AllTexts(design).SelectMany(t => System.Text.RegularExpressions.Regex.Matches(t.Text, @"\{([^{}.:]+)\}").Select(m => m.Groups[1].Value))
            .Where(name => !declared.Contains(name) && !system.Contains(name)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    private static RepeaterElement Repeater(ReportDesign design) => Assert.IsType<RepeaterElement>(Assert.Single(design.Elements.OfType<RepeaterElement>()));

    private static IEnumerable<TextElement> AllTexts(ReportDesign design) =>
        new[] { design.ReportHeader, design.PageHeader, design.PageFooter, design.ReportFooter }
            .Where(b => b is not null).SelectMany(b => b!.Elements)
            .Concat(design.Elements.OfType<RepeaterElement>().SelectMany(r => new[] { r.Header, r.Row, r.Footer }.Where(b => b is not null).SelectMany(b => b!.Elements)))
            .Concat(design.Elements)
            .OfType<TextElement>();

    private static object?[] Rows(int count) => Enumerable.Range(1, count)
        .Select(i => (object?)new { ProductSerial = $"S{i:000}", ProductCode = $"C{i:000}", TechnicalCode = $"T{i:000}", ProductName = $"Item {i:000}", SumCount = i * 1.5m })
        .ToArray();

    /// <summary>Every variable of the report has a value (its own name), so nothing is reported as missing; a few get recognisable values.</summary>
    private static ReportData Data(int rows)
    {
        var data = new ReportData();
        foreach (var variable in Import().Design.Dictionary.Variables)
            data.AddVariable(variable.Name, variable.Name);
        // the report also uses variables that its own dictionary does not declare (see below)
        foreach (var name in UndeclaredVariables(Import().Design)) data.AddVariable(name, name);
        return data.AddVariable("OperationCode", "OP-4711").AddVariable("TruckDriverName", "DRIVER-X").AddVariable("TruckPlaque", "PLATE-77")
            .AddVariable("Document", "DOC-1").AddVariable("TruckType", "TRUCK-T")
            .AddDataSource(Source, Rows(rows));
    }

    private static List<(int Page, string Text)> Lines(LaidOutDocument document) =>
        document.Pages.SelectMany((page, index) => page.Items.OfType<TextItem>().SelectMany(t => t.Lines.Select(l => (index, l.Text)))).ToList();

    [Fact]
    public void The_real_report_is_part_of_the_test_run()
    {
        Assert.True(File.Exists(FixturePath), $"The fixture was not copied next to the test assembly: {FixturePath}");
        Assert.True(new FileInfo(FixturePath).Length > 50_000);
    }

    [Fact]
    public void It_imports_without_a_single_message()
    {
        // empty picture placeholders, a business-object source, "Through" system variables and a band of height 0 are all understood
        var result = Import();
        Assert.True(result.Messages.Count == 0, string.Join("\n", result.Messages.Select(m => $"{m.Severity}: {m.Text}")));
        Assert.Equal((1, 1), (result.PageNumber, result.PageCount));
    }

    [Fact]
    public void The_page_and_the_page_header_are_as_designed()
    {
        var design = Import().Design;

        Assert.Equal((210.06, 296.93), (design.Page.WidthMm, design.Page.HeightMm));                       // A4 in inches
        Assert.Equal((9.91, 9.91, 9.91, 9.91), (design.Page.MarginLeftMm, design.Page.MarginTopMm, design.Page.MarginRightMm, design.Page.MarginBottomMm));
        Assert.Null(design.ReportHeader);
        Assert.Null(design.PageFooter);
        Assert.Null(design.ReportFooter);

        var header = design.PageHeader!;
        Assert.Equal(25.4, header.HeightMm, 2);
        Assert.Equal(6, header.Elements.Count);                                                           // logo, title, document code, number, page, date
        var texts = header.Elements.OfType<TextElement>().Select(t => t.Text).ToList();
        Assert.Contains("{PageNumber}", texts);                                                           // {PageNumberThrough}
        Assert.Contains(texts, t => t.StartsWith("{DateTimeString}"));
        Assert.Contains(texts, t => t.Contains("{OperationCode}"));
    }

    [Fact]
    public void The_list_is_one_repeater_over_the_business_object_and_a_band_of_height_zero_is_as_tall_as_its_cells()
    {
        var repeater = Repeater(Import().Design);

        Assert.Equal(("DataBand1", Source), (repeater.Name, repeater.DataSource));
        Assert.Equal(3, repeater.Header.Elements.Count);
        Assert.Equal(5.08, repeater.Header.HeightMm, 2);
        Assert.Equal(["{Line}", "{" + Source + ".ProductName}", "{" + Source + ".SumCount:N2}"], repeater.Row.Elements.Cast<TextElement>().Select(t => t.Text));
        Assert.Equal(4.32, repeater.Row.HeightMm, 2);                                                     // the band says 0; its cells are 0.17 in high
        Assert.True(repeater.Row.Elements.OfType<TextElement>().All(t => t.CanGrow));                     // and they grow with their text
        Assert.Null(repeater.SortBy);
        Assert.Null(repeater.Groups);
    }

    [Fact]
    public void The_footer_band_carries_the_whole_signature_and_transport_form()
    {
        var footer = Repeater(Import().Design).Footer!;

        Assert.Equal(139.7, footer.HeightMm, 2);
        Assert.Equal(53, footer.Elements.Count);
        Assert.Equal(2, footer.Elements.OfType<ImageElement>().Count());                                  // the two stamps
        var texts = footer.Elements.OfType<TextElement>().Select(t => t.Text).ToList();
        foreach (var variable in new[] { "{Document}", "{TruckType}", "{TruckPlaque}", "{TruckDriverName}", "{TruckDriverPhone}", "{TruckDriverNationalCode}", "{TruckDriverLicenseCode}" })
            Assert.Contains(variable, texts);
        Assert.Contains(texts, t => t.Contains("{DateTimeString}"));
    }

    [Fact]
    public void The_page_level_shapes_lines_and_the_stamp_keep_their_places()
    {
        var design = Import().Design;

        Assert.Equal(3, design.Elements.OfType<ShapeElement>().Count());
        var frame = design.Elements.OfType<ShapeElement>().OrderByDescending(s => s.Height).First();
        Assert.Equal((9.91, 75.95, 190.5, 210.82), (frame.X, frame.Y, frame.Width, frame.Height));
        var line = Assert.Single(design.Elements.OfType<LineElement>());
        Assert.Equal((9.91, 286.77, 190.5, 0.0), (line.X, line.Y, line.Width, line.Height));
        var stamp = Assert.Single(design.Elements.OfType<ImageElement>());
        Assert.Equal(("Image5", 99.06, 48.26), (stamp.Name, stamp.Width, stamp.Height));
    }

    [Fact]
    public void The_dictionary_has_the_28_report_variables_with_persian_names_and_the_typed_business_object()
    {
        var dictionary = Import().Design.Dictionary;

        Assert.Equal(28, dictionary.Variables.Count);
        Assert.Equal(28, dictionary.Variables.Select(v => v.Name).Distinct().Count());
        Assert.Contains(dictionary.Variables, v => v.Name == "OperationCode");
        Assert.Equal(10, dictionary.Variables.Count(v => v.Name.Any(c => c is >= '\u0600' and <= '\u06FF')));      // names written in Persian
        Assert.Contains(dictionary.Variables, v => v.Name == "شماره_تماس_گیرنده");

        var source = Assert.Single(dictionary.DataSources);
        Assert.Equal(Source, source.Name);
        Assert.Equal(
            [("ProductSerial", VariableType.Text), ("ProductCode", VariableType.Text), ("TechnicalCode", VariableType.Text), ("ProductName", VariableType.Text), ("SumCount", VariableType.Number)],
            source.Fields.Select(f => (f.Name, f.Type)));
    }

    [Fact]
    public void Persian_text_and_the_right_to_left_flags_are_kept_exactly()
    {
        var design = Import().Design;
        var document = XDocument.Load(FixturePath);

        // every plain text of the original (no {expression}) comes back unchanged
        var original = document.Descendants().Where(e => e.Attribute("type")?.Value == "Text")
            .Select(e => e.Element("Text")?.Value).Where(t => !string.IsNullOrWhiteSpace(t) && !t!.Contains('{')).ToList();
        Assert.True(original.Count >= 30, $"{original.Count} plain texts");
        var imported = AllTexts(design).Select(t => t.Text).ToHashSet();
        Assert.All(original, text => Assert.Contains(text!, imported));
        Assert.Contains(original, text => text!.Any(c => c is >= '\u0600' and <= '\u06FF'));

        // Stimulsoft keeps the direction inside TextOptions ("...,RightToLeft=True,...")
        int rtlInFile = document.Descendants().Count(e => e.Attribute("type")?.Value == "Text" && (e.Element("TextOptions")?.Value ?? "").Contains("RightToLeft=True"));
        Assert.True(rtlInFile > 0);
        Assert.Equal(rtlInFile, AllTexts(design).Count(t => t.Direction == TextDirection.RightToLeft));
    }

    [Fact]
    public void The_logo_and_the_stamps_are_embedded_pictures_the_renderer_can_read()
    {
        var design = Import().Design;
        var pictures = design.PageHeader!.Elements.OfType<ImageElement>()
            .Concat(design.Elements.OfType<ImageElement>())
            .Concat(Repeater(design).Footer!.Elements.OfType<ImageElement>()).ToList();

        Assert.Equal(4, pictures.Count);
        Assert.Equal("Image_Logo", pictures[0].Name);
        foreach (var picture in pictures)
        {
            Assert.False(string.IsNullOrEmpty(picture.EmbeddedImageBase64), picture.Name);
            Assert.True(ImageReader.TryRead(Convert.FromBase64String(picture.EmbeddedImageBase64!), out var image, out var error), $"{picture.Name}: {error}");
            Assert.True(image!.WidthPx > 0 && image.HeightPx > 0);
        }
    }

    [Fact]
    public void A_few_rows_print_on_one_page_with_the_variables_the_form_and_the_totals_formatted()
    {
        var design = Import().Design;

        var document = TestKit.Layout().Layout(design, Data(3));
        var lines = Lines(document);

        Assert.Single(document.Pages);
        foreach (var expected in new[] { "OP-4711", "1", "2", "3", "Item 001", "Item 003", "DRIVER-X", "PLATE-77", "DOC-1", "TRUCK-T" })
            Assert.Contains(lines, l => l.Text == expected || l.Text.Contains(expected));
        Assert.Contains(lines, l => l.Text == "1.50");                    // {SumCount:N2}
        Assert.Contains(lines, l => l.Text == "4.50");
    }

    [Fact]
    public void Many_rows_flow_over_pages_that_each_repeat_the_page_header_and_the_form_comes_once_after_the_last_row()
    {
        var design = Import().Design;
        const int total = 120;

        var document = TestKit.Layout().Layout(design, Data(total));
        var lines = Lines(document);

        Assert.True(document.Pages.Count >= 3, $"{document.Pages.Count} pages");
        for (int page = 0; page < document.Pages.Count; page++)
            Assert.Contains(lines, l => l.Page == page && l.Text.Contains("OP-4711"));                     // the page header on every page
        Assert.Equal(Enumerable.Range(1, total).Select(i => $"Item {i:000}"),
            lines.Where(l => l.Text.StartsWith("Item ")).Select(l => l.Text).OrderBy(t => t, StringComparer.Ordinal));

        var plate = lines.Where(l => l.Text == "PLATE-77").ToList();                                         // the form is printed once ...
        Assert.Single(plate);
        int lastRowPage = lines.Where(l => l.Text == $"Item {total:000}").Select(l => l.Page).Single();
        Assert.True(plate[0].Page >= lastRowPage, "... and not before the last row");
    }

    [Fact]
    public void Variables_the_original_report_uses_but_never_declared_are_shown_by_the_designers_check_not_hidden()
    {
        var design = Import().Design;

        var undeclared = UndeclaredVariables(design);
        Assert.Equal(["نام_تحویل_گیرنده", "نحوه_ارسال"], undeclared);                                        // used by the footer, never declared

        // without values for them, the designer's check points at exactly those placeholders
        var data = new ReportData().AddDataSource(Source, Rows(2));
        foreach (var variable in design.Dictionary.Variables) data.AddVariable(variable.Name, "x");
        var result = ReportServiceFactory.CreateChecker().Check(design, data);
        foreach (var name in undeclared)
            Assert.Contains(result.Issues, i => i.Message.Contains("{" + name + "}") && i.Message.Contains("could not be resolved"));
    }

    [Fact]
    public void The_designers_layout_check_finds_no_errors_and_every_flag_is_about_a_missing_font_or_clipped_text()
    {
        var result = ReportServiceFactory.CreateChecker().Check(Import().Design, Data(5));

        Assert.False(result.HasErrors, string.Join("\n", result.Issues.Select(i => i.Message)));
        Assert.All(result.Issues, issue =>
            Assert.True(issue.Message.Contains("was not found") || issue.Message.Contains("clipped") || issue.Message.Contains("does not fit"), issue.Message));
    }

    [Fact]
    public async Task It_renders_to_a_pdf_with_the_data_it_is_given()
    {
        var pdf = await TestKit.Service().GenerateAsync(Import().Design, Data(40));

        Assert.True(pdf.Content.Length > 50_000);                                                             // the pictures are inside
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
        Assert.Equal(Source, Repeater(loaded).DataSource);
        Assert.Equal(5, loaded.Dictionary.DataSources.Single().Fields.Count);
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

            Assert.DoesNotContain("\\u06", text);                                   // no \u06xx escapes of Arabic-script letters
            Assert.Contains("شماره_تماس_گیرنده", text);                              // a variable name of the dictionary
            // every single-line Persian text of the design is in the file exactly as it is (line breaks and quotes are escaped in JSON, as they must be)
            var persianTexts = AllTexts(design).Select(t => t.Text)
                .Where(t => t.Any(c => c is >= '\u0600' and <= '\u06FF') && t.All(c => c is not ('\n' or '\r' or '"' or '\\'))).Distinct().ToList();
            Assert.True(persianTexts.Count >= 10, $"{persianTexts.Count} persian texts");
            Assert.All(persianTexts, persian => Assert.Contains(persian, text));

            var reopened = await serializer.LoadFromFileAsync(path);
            Assert.Equal(design.Dictionary.Variables.Select(v => v.Name), reopened.Dictionary.Variables.Select(v => v.Name));
            Assert.Equal(AllTexts(design).Select(t => t.Text), AllTexts(reopened).Select(t => t.Text));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_file_and_its_text_give_the_same_design()
    {
        var importer = new StimulsoftImporter();
        var fromFile = importer.ImportFile(FixturePath);
        var fromText = importer.Import(File.ReadAllText(FixturePath), "ExitAction-Detail_6_Main");

        // every import gives its elements new random ids; apart from those the designs are identical
        var serializer = new ArtSerializer();
        string Json(ReportDesign design) => System.Text.RegularExpressions.Regex.Replace(serializer.Serialize(design), "\"id\": \"[0-9a-f]{32}\"", "\"id\": \"-\"");
        Assert.Equal(Json(fromFile.Design), Json(fromText.Design));
        Assert.Empty(fromText.Messages);
    }
}
