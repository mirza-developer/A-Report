using AReport.Import;
using AReport.Model;

namespace AReport.Designer.Services;

/// <summary>Everything the view-model needs from the window system. WPF implements it with real dialogs; tests use a fake.</summary>
public interface IDesignerShell
{
    string? PickOpenFile(string title, string filter);

    string? PickSaveFile(string title, string filter, string suggestedFileName);

    void ShowError(string title, string message);

    /// <summary>Asks whether unsaved changes may be thrown away. True = continue.</summary>
    bool ConfirmDiscardChanges();

    /// <summary>Edits a table's columns. Returns the new list, or null when cancelled.</summary>
    List<TableColumn>? EditColumns(IReadOnlyList<TableColumn> columns);

    /// <summary>Edits variables, data sources and images. Returns the edited dictionary, or null when cancelled.</summary>
    ReportDictionary? EditDictionary(ReportDictionary dictionary);

    /// <summary>
    /// Asks whether the other pages of an imported report may be saved as separate .art files in <paramref name="folder"/>
    /// (a design holds one page). Files that already exist are listed in <paramref name="existing"/> and are never overwritten. True = save.
    /// </summary>
    bool ConfirmSaveImportedPages(IReadOnlyList<string> fileNames, IReadOnlyList<string> existing, string folder);

    /// <summary>Shows what an import converted and what it could not.</summary>
    void ShowImportReport(ImportResult result);

    /// <summary>Opens a file with the system's default application (used for the PDF preview).</summary>
    void OpenExternally(string path);
}

public static class FileFilters
{
    public const string Design = "A-Report design (*.art)|*.art";
    public const string Image = "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp";
    public const string SampleData = "Sample data (*.json)|*.json";
    public const string Stimulsoft = "Stimulsoft report (*.mrt)|*.mrt";
    public const string FastReport = "FastReport report (*.frx)|*.frx";
}
