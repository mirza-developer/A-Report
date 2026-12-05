using AReport.Model;

namespace AReport.Import;

public enum ImportSeverity
{
    /// <summary>Something was converted in a way worth knowing about, but nothing is lost.</summary>
    Info,

    /// <summary>Something could not be converted exactly; the report needs a look.</summary>
    Warning,
}

public sealed record ImportMessage(ImportSeverity Severity, string Text);

/// <summary>The converted design plus everything the converter could not carry over exactly.</summary>
public sealed class ImportResult(ReportDesign design, IReadOnlyList<ImportMessage> messages, int pageNumber = 1, int pageCount = 1)
{
    public ReportDesign Design { get; } = design;

    /// <summary>The 1-based page of the source report this design was made from.</summary>
    public int PageNumber { get; } = pageNumber;

    /// <summary>How many pages the source report has.</summary>
    public int PageCount { get; } = pageCount;

    /// <summary>The same result with more messages (for example, what was done with the other pages).</summary>
    public ImportResult WithMessages(IEnumerable<ImportMessage> more) => new(Design, [.. Messages, .. more], PageNumber, PageCount);

    public IReadOnlyList<ImportMessage> Messages { get; } = messages;

    public bool HasWarnings => Messages.Any(m => m.Severity == ImportSeverity.Warning);
}
