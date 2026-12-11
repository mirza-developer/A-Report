using AReport.Import;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Designer.Tests;

public class FastReportImportTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public FastReportImportTests() => _vm = new DesignerViewModel(_shell);

    public void Dispose() => _shell.Dispose();

    private const string OnePage = """
        <?xml version="1.0" encoding="utf-8"?>
        <Report>
          <Dictionary><TableDataSource Name="Items"><Column Name="Name" DataType="System.String"/></TableDataSource></Dictionary>
          <ReportPage Name="Page1">
            <PageHeaderBand Name="PH" Width="718.2" Height="18.9"><TextObject Name="Head" Width="200" Height="18.9" Text="Page [Page#]"/></PageHeaderBand>
            <ReportTitleBand Name="RT" Width="718.2" Height="37.8"><ChartObject Name="Chart1" Width="100" Height="100"/></ReportTitleBand>
          </ReportPage>
        </Report>
        """;

    private const string ThreePages = """
        <?xml version="1.0" encoding="utf-8"?>
        <Report>
          <ReportPage Name="Summary"><ReportTitleBand Name="T1" Width="718.2" Height="37.8"><TextObject Name="a" Width="100" Height="18.9" Text="first page"/></ReportTitleBand></ReportPage>
          <ReportPage Name="Details" PaperWidth="210" PaperHeight="148"><ReportTitleBand Name="T2" Width="718.2" Height="37.8"><TextObject Name="b" Width="100" Height="18.9" Text="second page"/></ReportTitleBand></ReportPage>
          <ReportPage Name="Charts"><ReportTitleBand Name="T3" Width="718.2" Height="37.8"><ChartObject Name="Chart1" Width="100" Height="100"/></ReportTitleBand></ReportPage>
        </Report>
        """;

    private string Write(string content, string name = "Delivery.frx")
    {
        var path = _shell.Path_(name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void The_import_command_asks_for_a_frx_file_and_loads_it_as_an_unsaved_design()
    {
        _shell.OpenAnswers.Enqueue(Write(OnePage));

        _vm.ImportFastReportCommand.Execute(null);

        var request = Assert.Single(_shell.OpenRequests);
        Assert.Equal("Import FastReport report", request.Title);
        Assert.Equal(AReport.Designer.Services.FileFilters.FastReport, request.Filter);
        Assert.Contains("*.frx", request.Filter);

        Assert.Equal("Delivery", _vm.Design.Name);
        Assert.Null(_vm.FilePath);                                  // saving asks for a new .art file
        Assert.True(_vm.IsDirty);
        Assert.Equal("Page {PageNumber}", Assert.IsType<TextElement>(Assert.Single(_vm.Design.PageHeader!.Elements)).Text);
        Assert.False(_vm.UndoCommand.CanExecute(null));             // history starts fresh
    }

    [Fact]
    public void The_import_report_lists_what_was_not_converted_and_the_status_counts_it()
    {
        _vm.ImportFastReportFile(Write(OnePage));

        var report = Assert.Single(_shell.ImportReports);
        Assert.Same(report, _vm.LastImport);
        Assert.Contains(report.Messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("Chart1"));
        Assert.Contains("1 warning", _vm.Status);
        Assert.Contains("Delivery.frx", _vm.Status);
    }

    [Fact]
    public void An_import_without_warnings_says_so_in_the_status_bar()
    {
        _vm.ImportFastReportFile(Write("""<Report><ReportPage Name="P"><ReportTitleBand Name="T" Width="718.2" Height="37.8"><TextObject Name="a" Width="100" Height="18.9" Text="hi"/></ReportTitleBand></ReportPage></Report>"""));
        Assert.Equal("Imported Delivery.frx", _vm.Status);
    }

    [Fact]
    public void A_report_whose_data_source_is_set_in_code_imports_as_a_repeating_band_without_warnings()
    {
        const string script = "using System;\nnamespace FastReport { public class ReportScript { private void Data1_AfterData(object sender, EventArgs e) { } } }";
        string xml = $"""
            <Report><ScriptText>{System.Security.SecurityElement.Escape(script)}</ScriptText>
              <Dictionary><Parameter Name="RepDate" DataType="System.String"/></Dictionary>
              <ReportPage Name="Page1" Landscape="true" PaperWidth="297" PaperHeight="210">
                <ReportTitleBand Name="T" Width="1047.06" Height="37.8"><TextObject Name="d" Width="200" Height="18.9" Text="[RepDate]"/></ReportTitleBand>
                <DataBand Name="Data1" Top="60" Width="1047.06" Height="29.35" AfterDataEvent="Data1_AfterData">
                  <TextObject Name="a" Width="100" Height="28.35" Text="[Table.Line]"/><TextObject Name="b" Left="100" Width="100" Height="28.35" Text="[Table.Size]"/>
                </DataBand>
              </ReportPage>
            </Report>
            """;

        _vm.ImportFastReportFile(Write(xml, "Register.frx"));

        var repeater = Assert.IsType<RepeaterElement>(Assert.Single(_vm.Design.Elements));
        Assert.Equal("Table", repeater.DataSource);
        Assert.Equal(["Line", "Size"], Assert.Single(_vm.Design.Dictionary.DataSources).Fields.Select(f => f.Name));
        Assert.DoesNotContain(Assert.Single(_shell.ImportReports).Messages, m => m.Severity == ImportSeverity.Warning);
        Assert.Equal("Imported Register.frx", _vm.Status);                 // information is not a warning

        // the placeholder list of the Data tab offers the fields, so they can be inserted in new text boxes
        Assert.Contains(_vm.DictionaryItems, i => i.Placeholder == "{Table.Line}");
    }

    [Fact]
    public void A_report_with_several_pages_opens_page_one_and_saves_the_others_after_a_yes()
    {
        _vm.ImportFastReportFile(Write(ThreePages, "Monthly.frx"));

        Assert.Equal("first page", Assert.IsType<TextElement>(Assert.Single(_vm.Design.ReportHeader!.Elements)).Text);
        Assert.Equal("Monthly", _vm.Design.Name);

        var question = Assert.Single(_shell.PageQuestions);
        Assert.Equal(["Monthly-page2.art", "Monthly-page3.art"], question.FileNames);
        Assert.Equal(_shell.Directory, question.Folder);

        var serializer = new ArtSerializer();
        var second = serializer.LoadFromFileAsync(_shell.Path_("Monthly-page2.art")).GetAwaiter().GetResult();
        Assert.Equal("second page", Assert.IsType<TextElement>(Assert.Single(second.ReportHeader!.Elements)).Text);
        Assert.Equal(148, second.Page.HeightMm);
        Assert.True(File.Exists(_shell.Path_("Monthly-page3.art")));

        var messages = Assert.Single(_shell.ImportReports).Messages;
        Assert.Contains(messages, m => m.Severity == ImportSeverity.Info && m.Text.Contains("Page 2 was saved as Monthly-page2.art"));
        Assert.Contains(messages, m => m.Severity == ImportSeverity.Warning && m.Text.Contains("Page 3 was saved as Monthly-page3.art") && m.Text.Contains("Chart1"));
    }

    [Fact]
    public void Saying_no_leaves_the_other_pages_unsaved_and_says_so()
    {
        _shell.SaveImportedPages = false;

        _vm.ImportFastReportFile(Write(ThreePages, "Monthly.frx"));

        Assert.False(File.Exists(_shell.Path_("Monthly-page2.art")));
        Assert.Equal("first page", Assert.IsType<TextElement>(Assert.Single(_vm.Design.ReportHeader!.Elements)).Text);
        Assert.Contains(Assert.Single(_shell.ImportReports).Messages, m => m.Text.Contains("pages 2 to 3 were converted but not saved"));
    }

    [Fact]
    public void An_existing_design_file_is_never_overwritten_by_an_imported_page()
    {
        File.WriteAllText(_shell.Path_("Monthly-page2.art"), "precious");

        _vm.ImportFastReportFile(Write(ThreePages, "Monthly.frx"));

        Assert.Equal("precious", File.ReadAllText(_shell.Path_("Monthly-page2.art")));
        Assert.Equal(["Monthly-page2.art"], Assert.Single(_shell.PageQuestions).Existing);
        Assert.Contains(Assert.Single(_shell.ImportReports).Messages, m => m.Text.Contains("already exists"));
    }

    [Fact]
    public void A_single_page_report_asks_nothing_about_other_pages()
    {
        _vm.ImportFastReportFile(Write(OnePage));
        Assert.Empty(_shell.PageQuestions);
    }

    [Fact]
    public void Problems_are_reported_as_errors_and_leave_the_open_design_alone()
    {
        _vm.AddElement("text");

        _vm.ImportFastReportFile(Write("<html/>", "bad.frx"));
        Assert.StartsWith("Error: cannot import", Assert.Single(_shell.Errors).Title);

        _vm.ImportFastReportFile(_shell.Path_("missing.frx"));
        Assert.Equal(2, _shell.Errors.Count);

        _vm.ImportFastReportFile(Write("""<inherited BaseReport="Base.frx"><ReportPage Name="P"/></inherited>""", "child.frx"));
        Assert.Contains("inherited", _shell.Errors[2].Message);

        Assert.Empty(_shell.ImportReports);
        Assert.Single(_vm.Design.Elements);
    }

    [Fact]
    public void Importing_respects_unsaved_changes_and_a_cancelled_picker()
    {
        _vm.AddElement("text");
        _shell.ConfirmDiscardAnswer = false;
        _shell.OpenAnswers.Enqueue(Write(OnePage));
        _vm.ImportFastReportCommand.Execute(null);
        Assert.Empty(_shell.OpenRequests);                       // the picker was never shown

        _shell.ConfirmDiscardAnswer = true;
        _shell.OpenAnswers.Clear();
        _shell.OpenAnswers.Enqueue(null);
        _vm.ImportFastReportCommand.Execute(null);
        Assert.Single(_vm.Design.Elements);                      // cancelled: nothing changed
        Assert.Single(_shell.OpenRequests);
    }

    [Fact]
    public void The_two_importers_do_not_mix_up_their_commands_or_filters()
    {
        _shell.OpenAnswers.Enqueue(null);
        _vm.ImportStimulsoftCommand.Execute(null);
        _shell.OpenAnswers.Enqueue(null);
        _vm.ImportFastReportCommand.Execute(null);

        Assert.Equal([AReport.Designer.Services.FileFilters.Stimulsoft, AReport.Designer.Services.FileFilters.FastReport], _shell.OpenRequests.Select(r => r.Filter));
        Assert.Equal(["Import Stimulsoft report", "Import FastReport report"], _shell.OpenRequests.Select(r => r.Title));
    }

    [Fact]
    public void An_imported_report_can_be_edited_saved_and_reopened()
    {
        _vm.ImportFastReportFile(Write(OnePage));
        _vm.AddElement("text");
        var target = _shell.Path_("Delivery.art");
        _shell.SaveAnswers.Enqueue(target);

        Assert.True(_vm.SaveAsync(false).GetAwaiter().GetResult());

        var reopened = new ArtSerializer().LoadFromFileAsync(target).GetAwaiter().GetResult();
        Assert.Equal(_vm.Design.Elements.Count, reopened.Elements.Count);
        Assert.Equal("Page {PageNumber}", Assert.IsType<TextElement>(Assert.Single(reopened.PageHeader!.Elements)).Text);
    }
}
