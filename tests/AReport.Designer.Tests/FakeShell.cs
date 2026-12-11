using AReport.Designer.Services;
using AReport.Import;
using AReport.Model;

namespace AReport.Designer.Tests;

internal sealed class FakeShell : IDesignerShell, IDisposable
{
    public string Directory { get; } = Path.Combine(Path.GetTempPath(), "areport-designer-" + Guid.NewGuid().ToString("N"));
    public Queue<string?> OpenAnswers { get; } = new();
    public Queue<string?> SaveAnswers { get; } = new();
    public bool ConfirmDiscardAnswer { get; set; } = true;
    public List<(string Title, string Message)> Errors { get; } = [];
    public List<string> OpenedExternally { get; } = [];
    public int ConfirmCalls { get; private set; }
    public Func<ReportDictionary, ReportDictionary?> DictionaryEditor { get; set; } = _ => null;
    public List<ImportResult> ImportReports { get; } = [];
    public Func<IReadOnlyList<TableColumn>, List<TableColumn>?> ColumnEditor { get; set; } = _ => null;

    public FakeShell() => System.IO.Directory.CreateDirectory(Directory);

    public string Path_(string name) => Path.Combine(Directory, name);

    /// <summary>The title and filter of every open-file dialog that was shown.</summary>
    public List<(string Title, string Filter)> OpenRequests { get; } = [];

    public string? PickOpenFile(string title, string filter)
    {
        OpenRequests.Add((title, filter));
        return OpenAnswers.Count > 0 ? OpenAnswers.Dequeue() : null;
    }

    public string? PickSaveFile(string title, string filter, string suggestedFileName) => SaveAnswers.Count > 0 ? SaveAnswers.Dequeue() : null;

    public void ShowError(string title, string message) => Errors.Add((title, message));

    public bool ConfirmDiscardChanges()
    {
        ConfirmCalls++;
        return ConfirmDiscardAnswer;
    }

    public List<TableColumn>? EditColumns(IReadOnlyList<TableColumn> columns) => ColumnEditor(columns);

    public ReportDictionary? EditDictionary(ReportDictionary dictionary) => DictionaryEditor(dictionary);

    public void ShowImportReport(ImportResult result) => ImportReports.Add(result);

    /// <summary>What the person answers when asked to save the other pages of an imported report.</summary>
    public bool SaveImportedPages { get; set; } = true;

    public List<(IReadOnlyList<string> FileNames, IReadOnlyList<string> Existing, string Folder)> PageQuestions { get; } = [];

    public bool ConfirmSaveImportedPages(IReadOnlyList<string> fileNames, IReadOnlyList<string> existing, string folder)
    {
        PageQuestions.Add((fileNames, existing, folder));
        return SaveImportedPages;
    }

    public Exception? OpenExternallyFails { get; set; }

    public void OpenExternally(string path)
    {
        if (OpenExternallyFails is not null) throw OpenExternallyFails;
        OpenedExternally.Add(path);
    }

    public void Dispose() => System.IO.Directory.Delete(Directory, true);
}
