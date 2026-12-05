using AReport.Data;
using AReport.Layout;
using AReport.Model;

namespace AReport.Services;

public enum DesignIssueSeverity
{
    /// <summary>The design cannot be turned into a PDF as it is.</summary>
    Error,

    /// <summary>The PDF will differ from what the designer shows, or part of the design will not appear.</summary>
    Warning,
}

/// <summary>One thing the PDF layout found. <see cref="ElementId"/> is set when it belongs to a single element.</summary>
public sealed record DesignCheckIssue(DesignIssueSeverity Severity, string Message, string? ElementId = null);

public sealed record DesignCheckResult(int PageCount, IReadOnlyList<DesignCheckIssue> Issues)
{
    public bool IsClean => Issues.Count == 0;

    public bool HasErrors => Issues.Any(i => i.Severity == DesignIssueSeverity.Error);

    /// <summary>The ids of the elements that have something to look at.</summary>
    public IReadOnlySet<string> ElementIds => Issues.Where(i => i.ElementId is not null).Select(i => i.ElementId!).ToHashSet();
}

/// <summary>
/// Runs the real PDF layout (same fonts, same text measuring, same pagination) without writing a PDF, and reports where the
/// result differs from a design preview: text that does not fit, fonts that are replaced, images and data that are missing,
/// barcodes that cannot be encoded.
/// </summary>
public interface IDesignChecker
{
    DesignCheckResult Check(ReportDesign design, ReportData data);
}

public sealed class DesignChecker(IDesignValidator validator, ILayoutEngine layout) : IDesignChecker
{
    public DesignCheckResult Check(ReportDesign design, ReportData data)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(data);

        var issues = new List<DesignCheckIssue>();
        foreach (var problem in validator.Validate(design))
            issues.Add(new DesignCheckIssue(DesignIssueSeverity.Error, problem));
        if (issues.Count > 0) return new DesignCheckResult(0, issues);

        LaidOutDocument document;
        try
        {
            document = layout.Layout(design, data, design.Name);
        }
        catch (ReportException ex)
        {
            return new DesignCheckResult(0, [new DesignCheckIssue(DesignIssueSeverity.Error, ex.Message)]);
        }

        foreach (var issue in document.Issues)
            issues.Add(new DesignCheckIssue(DesignIssueSeverity.Warning, issue.Message, issue.ElementId));

        // Warnings that belong to no single element (a missing data source, an invalid band ...).
        var attached = issues.Select(i => i.Message).ToHashSet();
        foreach (var warning in document.Warnings.Where(w => !attached.Contains(w)))
            issues.Add(new DesignCheckIssue(DesignIssueSeverity.Warning, warning));

        return new DesignCheckResult(document.Pages.Count, issues);
    }
}
