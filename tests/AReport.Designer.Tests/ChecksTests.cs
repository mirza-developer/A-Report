using AReport.Data;
using AReport.Model;
using AReport.Services;

namespace AReport.Designer.Tests;

public class ChecksTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public ChecksTests() => _vm = new DesignerViewModel(_shell);

    public void Dispose() => _shell.Dispose();

    private static TextElement TooSmall() => new()
    {
        Name = "Total", Text = "A very long line that cannot fit in such a small box without being cut off",
        X = 10, Y = 30, Width = 20, Height = 5, FontSize = 12, WordWrap = true,
    };

    [Fact]
    public void An_empty_report_has_nothing_to_check()
    {
        _vm.RefreshChecks();

        Assert.False(_vm.HasChecks);
        Assert.Empty(_vm.FlaggedElementIds);
        Assert.Equal("Checks", _vm.ChecksTabHeader);
        Assert.StartsWith("Nothing found", _vm.ChecksSummary);
        Assert.Equal(1, _vm.PdfPageCount);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("rectangle")]
    [InlineData("line")]
    [InlineData("image")]
    [InlineData("table")]
    [InlineData("repeater")]
    [InlineData("barcode-qr")]
    [InlineData("barcode-datamatrix")]
    [InlineData("barcode-code128")]
    [InlineData("barcode-code39")]
    [InlineData("barcode-ean13")]
    [InlineData("barcode-ean8")]
    [InlineData("barcode-upca")]
    [InlineData("barcode-itf")]
    [InlineData("shape-star")]
    public void Everything_the_add_palette_creates_starts_without_warnings(string kind)
    {
        _vm.AddElement(kind);

        _vm.RefreshChecks();

        Assert.True(!_vm.HasChecks, string.Join(" | ", _vm.Checks.Select(c => c.Message)));
        Assert.Empty(_vm.FlaggedElementIds);
    }

    [Fact]
    public void Text_that_will_be_clipped_in_the_pdf_is_listed_and_flagged()
    {
        var text = TooSmall();
        _vm.Design.Elements.Add(text);

        _vm.RefreshChecks();

        var row = Assert.Single(_vm.Checks);
        Assert.Equal("Total", row.Where);
        Assert.Equal("Check", row.SeverityText);
        Assert.False(row.IsError);
        Assert.Contains("clipped", row.Message);
        Assert.Equal(text.Id, row.ElementId);
        Assert.Equal([text.Id], _vm.FlaggedElementIds);
        Assert.Equal("Checks (1)", _vm.ChecksTabHeader);
        Assert.Equal("1 thing to look at: the PDF will differ from this page.", _vm.ChecksSummary);
        Assert.True(_vm.HasChecks);
    }

    [Fact]
    public void Fixing_the_element_clears_the_flag()
    {
        var text = TooSmall();
        _vm.Design.Elements.Add(text);
        _vm.RefreshChecks();
        Assert.True(_vm.HasChecks);

        text.Width = 160;
        text.Height = 12;
        _vm.RefreshChecks();

        Assert.False(_vm.HasChecks);
        Assert.Empty(_vm.FlaggedElementIds);
        Assert.Equal("Checks", _vm.ChecksTabHeader);
    }

    [Fact]
    public void Clicking_a_check_selects_the_element_and_a_check_without_an_element_does_nothing()
    {
        var text = TooSmall();
        _vm.Design.Elements.Add(text);
        _vm.RefreshChecks();

        _vm.SelectCheckCommand.Execute(_vm.Checks[0]);
        Assert.Same(text, _vm.SelectedElement);

        _vm.Select(null);
        _vm.SelectCheckCommand.Execute(new CheckRow(new DesignCheckIssue(DesignIssueSeverity.Warning, "general"), "Report"));
        _vm.SelectCheckCommand.Execute(null);
        Assert.Null(_vm.SelectedElement);
    }

    [Fact]
    public void An_unknown_font_is_listed_with_the_element_that_uses_it()
    {
        var text = new TextElement { Name = "Fancy", Text = "x", FontFamily = "No Such Font 789", X = 10, Y = 10, Width = 40, Height = 10 };
        _vm.Design.Elements.Add(text);

        _vm.RefreshChecks();

        Assert.Contains(_vm.Checks, c => c.ElementId == text.Id && c.Message.Contains("No Such Font 789"));
    }

    [Fact]
    public void Refreshing_tells_the_page_to_redraw_its_flags()
    {
        int redraws = 0;
        _vm.ChecksChanged += (_, _) => redraws++;
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.RefreshChecks();

        Assert.Equal(1, redraws);
        Assert.Contains(nameof(DesignerViewModel.ChecksTabHeader), changed);
        Assert.Contains(nameof(DesignerViewModel.ChecksSummary), changed);
        Assert.Contains(nameof(DesignerViewModel.FlaggedElementIds), changed);
    }

    private sealed class FakeChecker(DesignCheckResult result) : IDesignChecker
    {
        public int Calls { get; private set; }
        public ReportData? LastData { get; private set; }

        public DesignCheckResult Check(ReportDesign design, ReportData data)
        {
            Calls++;
            LastData = data;
            return result;
        }
    }

    [Fact]
    public void Errors_are_shown_as_errors_with_their_own_summary()
    {
        var checker = new FakeChecker(new DesignCheckResult(0, [new DesignCheckIssue(DesignIssueSeverity.Error, "The page margins leave no printable area.")]));
        var vm = new DesignerViewModel(_shell, checker: checker);

        vm.RefreshChecks();

        var row = Assert.Single(vm.Checks);
        Assert.True(row.IsError);
        Assert.Equal("Error", row.SeverityText);
        Assert.Equal("Report", row.Where);
        Assert.False(row.CanSelect);
        Assert.StartsWith("The report cannot be turned into a PDF", vm.ChecksSummary);
    }

    [Fact]
    public void The_check_uses_the_loaded_sample_data()
    {
        var checker = new FakeChecker(new DesignCheckResult(1, []));
        var vm = new DesignerViewModel(_shell, checker: checker);
        var file = _shell.Path_("sample.json");
        File.WriteAllText(file, """{ "variables": { "Customer": "Ada" } }""");
        _shell.OpenAnswers.Enqueue(file);

        vm.RefreshChecks();
        var generated = checker.LastData;

        vm.LoadSampleData();
        vm.RefreshChecks();

        Assert.NotSame(generated, checker.LastData);
        Assert.True(vm.HasSampleData);
        Assert.Equal(2, checker.Calls);
    }

    private sealed class ThrowingChecker : IDesignChecker
    {
        public DesignCheckResult Check(ReportDesign design, ReportData data) => throw new ReportException("layout failed");
    }

    [Fact]
    public void A_checker_that_fails_becomes_an_error_row_and_never_crashes_the_designer()
    {
        var vm = new DesignerViewModel(_shell, checker: new ThrowingChecker());

        vm.RefreshChecks();

        var row = Assert.Single(vm.Checks);
        Assert.True(row.IsError);
        Assert.Equal("layout failed", row.Message);
    }

    [Fact]
    public void A_report_with_groups_and_sorting_checks_clean()
    {
        _vm.AddElement("repeater");
        var repeater = Assert.IsType<RepeaterElement>(_vm.SelectedElement);
        repeater.SortBy = [new SortField { Field = "Name" }];
        repeater.Groups = [new GroupDefinition { Field = "Name", Header = new Band { HeightMm = 6 }, Footer = new Band { HeightMm = 6 } }];

        _vm.RefreshChecks();

        Assert.False(_vm.HasChecks, string.Join(" | ", _vm.Checks.Select(c => c.Message)));
    }
}
