using System.Collections.ObjectModel;
using System.Globalization;
using AReport.Data;

namespace AReport.Templates;

/// <summary>What a placeholder can see while a page is being built.</summary>
/// <param name="Data">Variables, data sources and images supplied by the application.</param>
/// <param name="PageNumber">1-based number of the page being built.</param>
/// <param name="PageCount">Total number of pages.</param>
/// <param name="Now">The time used for <c>{Now}</c>.</param>
/// <param name="Culture">Culture for number and date formatting.</param>
/// <param name="Strict">Throw on unresolved placeholders.</param>
/// <param name="Row">The current item inside a repeater row (null elsewhere).</param>
/// <param name="RowSource">Name of the data source the row comes from.</param>
/// <param name="Line">1-based number of the current row (0 outside a repeater).</param>
/// <param name="GroupRows">Inside a group header or footer: the rows of that group. Aggregates over the row source then cover only the group.</param>
public sealed record BindingContext(
    ReportData Data,
    int PageNumber,
    int PageCount,
    DateTimeOffset Now,
    CultureInfo Culture,
    bool Strict,
    object? Row = null,
    string? RowSource = null,
    int Line = 0,
    IReadOnlyList<object?>? GroupRows = null);

/// <summary>A warning list that ignores repeats (an element repeated on every page warns once).</summary>
public sealed class DistinctWarnings : Collection<string>
{
    private readonly List<LayoutIssue> _issues = [];

    /// <summary>While set, every warning is also recorded against this element, so a designer can point at it.</summary>
    public string? CurrentElementId { get; set; }

    /// <summary>The warnings raised while an element was being laid out, with the element they belong to.</summary>
    public IReadOnlyList<LayoutIssue> Issues => _issues;

    protected override void InsertItem(int index, string item)
    {
        if (!Contains(item)) base.InsertItem(index, item);
        if (CurrentElementId is { } id && !_issues.Any(i => i.ElementId == id && i.Message == item))
            _issues.Add(new LayoutIssue(id, item));
    }
}

/// <summary>A warning from the layout engine that belongs to one element (text that is clipped, a missing image, a barcode that cannot be encoded ...).</summary>
public sealed record LayoutIssue(string ElementId, string Message);
