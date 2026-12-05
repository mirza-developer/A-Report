using AReport.Barcodes;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Designer.Tests;

public class MultiPageImportTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public MultiPageImportTests() => _vm = new DesignerViewModel(_shell);

    public void Dispose() => _shell.Dispose();

    private const string ThreePages = """
        <?xml version="1.0" encoding="utf-8" standalone="yes"?>
        <StiSerializer version="1.02"><ReportName>Monthly</ReportName><ReportUnit>Millimeters</ReportUnit>
          <Pages isList="true" count="3">
            <Page1 Ref="2" type="Page" isKey="true"><Components isList="true" count="1">
                <T1 Ref="9" type="Text" isKey="true"><ClientRectangle>10,10,50,8</ClientRectangle><Name>T1</Name><Text>first page</Text></T1></Components>
              <Margins>10,10,10,10</Margins><Name>Summary</Name><PageHeight>297</PageHeight><PageWidth>210</PageWidth></Page1>
            <Page2 Ref="3" type="Page" isKey="true"><Components isList="true" count="1">
                <T2 Ref="10" type="Text" isKey="true"><ClientRectangle>5,5,50,8</ClientRectangle><Name>T2</Name><Text>second page</Text></T2></Components>
              <Margins>5,5,5,5</Margins><Name>Details</Name><PageHeight>148</PageHeight><PageWidth>210</PageWidth></Page2>
            <Page3 Ref="4" type="Page" isKey="true"><Components isList="true" count="1">
                <Chart1 Ref="11" type="Chart" isKey="true"><ClientRectangle>0,0,40,40</ClientRectangle><Name>Chart1</Name></Chart1></Components>
              <Margins>10,10,10,10</Margins><Name>Charts</Name><PageHeight>297</PageHeight><PageWidth>210</PageWidth></Page3>
          </Pages></StiSerializer>
        """;

    private string Write(string name = "Monthly.mrt")
    {
        var path = _shell.Path_(name);
        File.WriteAllText(path, ThreePages);
        return path;
    }

    private ReportDesign Load(string fileName) => new ArtSerializer().LoadFromFileAsync(_shell.Path_(fileName)).GetAwaiter().GetResult();

    [Fact]
    public void The_first_page_opens_and_the_others_are_saved_next_to_the_file_after_a_yes()
    {
        _vm.ImportFile(Write());

        Assert.Equal("first page", Assert.IsType<TextElement>(Assert.Single(_vm.Design.Elements)).Text);
        Assert.Equal("Monthly", _vm.Design.Name);
        Assert.Null(_vm.FilePath);

        var question = Assert.Single(_shell.PageQuestions);
        Assert.Equal(["Monthly-page2.art", "Monthly-page3.art"], question.FileNames);
        Assert.Empty(question.Existing);
        Assert.Equal(_shell.Directory, question.Folder);

        var second = Load("Monthly-page2.art");
        Assert.Equal("second page", Assert.IsType<TextElement>(Assert.Single(second.Elements)).Text);
        Assert.Equal(148, second.Page.HeightMm);
        Assert.Equal("Monthly - Details", second.Name);
        Assert.True(File.Exists(_shell.Path_("Monthly-page3.art")));
    }

    [Fact]
    public void Declared_date_string_is_preserved_on_the_opened_and_saved_pages()
    {
        var path = _shell.Path_("Dates.mrt");
        var xml = ThreePages.Replace("<ReportName>Monthly</ReportName>", "<Dictionary><Variables><value>,DateString,DateString,,System.String,custom</value></Variables></Dictionary><ReportName>Monthly</ReportName>")
            .Replace("first page", "{DateString}")
            .Replace("second page", "{DateString}");
        File.WriteAllText(path, xml);

        _vm.ImportFile(path);

        Assert.Equal("{DateString}", Assert.IsType<TextElement>(Assert.Single(_vm.Design.Elements)).Text);
        var second = Load("Dates-page2.art");
        Assert.Equal("{DateString}", Assert.IsType<TextElement>(Assert.Single(second.Elements)).Text);
        Assert.Equal("DateString", Assert.Single(second.Dictionary.Variables).Name);
    }

    [Fact]
    public void Undeclared_date_string_is_preserved_on_each_page()
    {
        var path = _shell.Path_("Dates.mrt");
        File.WriteAllText(path, ThreePages.Replace("first page", "{DateString}").Replace("second page", "{DateString}"));

        _vm.ImportFile(path);

        Assert.Equal("{DateString}", Assert.IsType<TextElement>(Assert.Single(_vm.Design.Elements)).Text);
        Assert.Equal("{DateString}", Assert.IsType<TextElement>(Assert.Single(Load("Dates-page2.art").Elements)).Text);
        Assert.DoesNotContain(Assert.Single(_shell.ImportReports).Messages, message => message.Text.Contains("{DateString}"));
    }

    [Fact]
    public void What_happened_to_each_page_is_in_the_import_report()
    {
        _vm.ImportFile(Write());

        var messages = Assert.Single(_shell.ImportReports).Messages;
        Assert.Contains(messages, m => m.Severity == AReport.Import.ImportSeverity.Info && m.Text.Contains("Page 2 was saved as Monthly-page2.art"));
        Assert.Contains(messages, m => m.Severity == AReport.Import.ImportSeverity.Warning && m.Text.Contains("Page 3 was saved as Monthly-page3.art") && m.Text.Contains("Chart1"));
    }

    [Fact]
    public void Saying_no_writes_nothing_and_says_the_other_pages_were_left_out()
    {
        _shell.SaveImportedPages = false;

        _vm.ImportFile(Write());

        Assert.False(File.Exists(_shell.Path_("Monthly-page2.art")));
        Assert.False(File.Exists(_shell.Path_("Monthly-page3.art")));
        Assert.Equal("first page", Assert.IsType<TextElement>(Assert.Single(_vm.Design.Elements)).Text);   // page 1 is still open
        Assert.Contains(Assert.Single(_shell.ImportReports).Messages, m => m.Text.Contains("pages 2 to 3 were converted but not saved") && m.Text.Contains("answer Yes"));
    }

    [Fact]
    public void An_existing_file_is_never_overwritten()
    {
        File.WriteAllText(_shell.Path_("Monthly-page2.art"), "precious");

        _vm.ImportFile(Write());

        Assert.Equal("precious", File.ReadAllText(_shell.Path_("Monthly-page2.art")));
        Assert.Equal(["Monthly-page2.art"], Assert.Single(_shell.PageQuestions).Existing);
        Assert.Contains(Assert.Single(_shell.ImportReports).Messages, m => m.Text.Contains("Page 2 was not saved") && m.Text.Contains("already exists"));
        Assert.True(File.Exists(_shell.Path_("Monthly-page3.art")));   // the other page is still saved
    }

    [Fact]
    public void A_single_page_report_asks_nothing()
    {
        var path = _shell.Path_("One.mrt");
        File.WriteAllText(path, ThreePages[..ThreePages.IndexOf("<Page2", StringComparison.Ordinal)] + "</Pages></StiSerializer>");

        _vm.ImportFile(path);

        Assert.Empty(_shell.PageQuestions);
        Assert.Equal("first page", Assert.IsType<TextElement>(Assert.Single(_vm.Design.Elements)).Text);
        Assert.DoesNotContain(Assert.Single(_shell.ImportReports).Messages, m => m.Text.Contains("pages"));
    }

    [Fact]
    public void A_folder_that_cannot_be_written_to_is_reported_for_that_page()
    {
        var path = Write();
        Directory.CreateDirectory(_shell.Path_("Monthly-page2.art.d"));
        // a directory where page 3 should go makes the save fail without touching page 2
        Directory.CreateDirectory(_shell.Path_("Monthly-page3.art"));

        _vm.ImportFile(path);

        var messages = Assert.Single(_shell.ImportReports).Messages;
        Assert.True(File.Exists(_shell.Path_("Monthly-page2.art")));
        Assert.Contains(messages, m => m.Severity == AReport.Import.ImportSeverity.Warning && m.Text.Contains("Page 3"));
    }
}

public class NewBarcodeElementTests
{
    [Theory]
    [InlineData("barcode-code39", BarcodeSymbology.Code39)]
    [InlineData("barcode-ean13", BarcodeSymbology.Ean13)]
    [InlineData("barcode-ean8", BarcodeSymbology.Ean8)]
    [InlineData("barcode-upca", BarcodeSymbology.UpcA)]
    [InlineData("barcode-itf", BarcodeSymbology.Itf)]
    public void The_add_palette_creates_barcodes_that_encode_straight_away(string kind, BarcodeSymbology symbology)
    {
        var barcode = Assert.IsType<BarcodeElement>(ElementFactory.Create(kind, 10, 20));

        Assert.Equal(symbology, barcode.Symbology);
        Assert.Equal(BarcodeEncoder.DefaultQuietZoneModules(symbology), barcode.QuietZoneModules);
        Assert.True(BarcodeEncoder.Encode(symbology, barcode.Content).Columns > 0);   // sample content that is valid for the symbology
    }

    [Fact]
    public void Adding_one_selects_it_and_can_be_undone()
    {
        using var shell = new FakeShell();
        var vm = new DesignerViewModel(shell);

        vm.AddElement("barcode-ean13");

        var barcode = Assert.IsType<BarcodeElement>(vm.SelectedElement);
        Assert.Equal(BarcodeSymbology.Ean13, barcode.Symbology);
        vm.Undo();
        Assert.Empty(vm.Design.Elements);
    }

    [Fact]
    public void The_image_picker_offers_gif_and_bmp_files()
    {
        Assert.Contains("*.gif", AReport.Designer.Services.FileFilters.Image);
        Assert.Contains("*.bmp", AReport.Designer.Services.FileFilters.Image);
    }
}
