using System.Collections.ObjectModel;
using System.Windows.Input;
using AReport.Data;
using AReport.Designer.Mvvm;
using AReport.Model;
using AReport.Services;

namespace AReport.Designer;

/// <summary>One line of the Checks list: something where the PDF will differ from the page view.</summary>
public sealed class CheckRow(DesignCheckIssue issue, string where)
{
    public string Message { get; } = issue.Message;

    public string? ElementId { get; } = issue.ElementId;

    /// <summary>The element it is about, or "Report" for problems that belong to no element.</summary>
    public string Where { get; } = where;

    public bool IsError { get; } = issue.Severity == DesignIssueSeverity.Error;

    /// <summary>The word that goes with the colour, so the severity never depends on colour alone.</summary>
    public string SeverityText => IsError ? "Error" : "Check";

    public bool CanSelect => ElementId is not null;
}

// "Where will the PDF differ from this page?": the real PDF layout runs on the sample data and what it finds is listed here and marked on the page.
public sealed partial class DesignerViewModel
{
    private IDesignChecker _checker = null!;
    private DesignCheckResult _checks = new(0, []);
    private HashSet<string> _flagged = [];

    public ObservableCollection<CheckRow> Checks { get; } = [];

    public ICommand SelectCheckCommand { get; private set; } = null!;

    /// <summary>Raised after <see cref="RefreshChecks"/> so the page can redraw its flags.</summary>
    public event EventHandler? ChecksChanged;

    /// <summary>The ids of the elements the page should flag.</summary>
    public IReadOnlySet<string> FlaggedElementIds => _flagged;

    public bool HasChecks => Checks.Count > 0;

    public string ChecksTabHeader => Checks.Count == 0 ? "Checks" : $"Checks ({Checks.Count})";

    public string ChecksSummary => _checks switch
    {
        { HasErrors: true } => "The report cannot be turned into a PDF yet. Fix the errors below.",
        { IsClean: true } => "Nothing found. The PDF should match this page; only the shape of the letters can differ slightly.",
        _ => Checks.Count == 1 ? "1 thing to look at: the PDF will differ from this page." : $"{Checks.Count} things to look at: the PDF will differ from this page.",
    };

    public int PdfPageCount => _checks.PageCount;

    private void InitializeChecks(IDesignChecker? checker)
    {
        _checker = checker ?? ReportServiceFactory.CreateChecker();
        SelectCheckCommand = new RelayCommand(p =>
        {
            if (p is CheckRow { ElementId: { } id } && SectionLayout.Enumerate(Design).FirstOrDefault(placed => placed.Element.Id == id)?.Element is { } element)
                Select(element);
        });
    }

    /// <summary>Runs the PDF layout on the sample data and updates the list and the flags. The window calls it a moment after each change.</summary>
    public void RefreshChecks()
    {
        DesignCheckResult result;
        try
        {
            result = _checker.Check(Design, _sampleData ?? SampleData.CreateFor(Design));
        }
        catch (ReportException ex)
        {
            result = new DesignCheckResult(0, [new DesignCheckIssue(DesignIssueSeverity.Error, ex.Message)]);
        }

        _checks = result;
        var labels = SectionLayout.Enumerate(Design).ToDictionary(p => p.Element.Id, p => p.Element.Label);

        Checks.Clear();
        foreach (var issue in result.Issues)
            Checks.Add(new CheckRow(issue, issue.ElementId is not null && labels.TryGetValue(issue.ElementId, out var label) ? label : "Report"));

        _flagged = [.. result.ElementIds];
        OnPropertyChanged(nameof(HasChecks));
        OnPropertyChanged(nameof(ChecksTabHeader));
        OnPropertyChanged(nameof(ChecksSummary));
        OnPropertyChanged(nameof(FlaggedElementIds));
        OnPropertyChanged(nameof(PdfPageCount));
        ChecksChanged?.Invoke(this, EventArgs.Empty);
    }
}
