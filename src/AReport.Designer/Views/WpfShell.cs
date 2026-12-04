using System.Diagnostics;
using System.Windows;
using AReport.Designer.Services;
using AReport.Import;
using AReport.Model;
using Microsoft.Win32;

namespace AReport.Designer.Views;

/// <summary>Real dialogs for <see cref="IDesignerShell"/>.</summary>
public sealed class WpfShell(Window owner) : IDesignerShell
{
    public string? PickOpenFile(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? PickSaveFile(string title, string filter, string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = suggestedFileName,
            AddExtension = true,
            DefaultExt = ArtFormat.Extension,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public void ShowError(string title, string message) =>
        MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public bool ConfirmDiscardChanges() =>
        MessageBox.Show(owner, "You have unsaved changes. Discard them?", "Unsaved changes",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public List<TableColumn>? EditColumns(IReadOnlyList<TableColumn> columns)
    {
        var dialog = new ColumnsDialog(columns) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    public ReportDictionary? EditDictionary(ReportDictionary dictionary)
    {
        var dialog = new DictionaryDialog(dictionary) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    public bool ConfirmSaveImportedPages(IReadOnlyList<string> fileNames, IReadOnlyList<string> existing, string folder)
    {
        var text = new System.Text.StringBuilder()
            .Append("This Stimulsoft report has more than one page, and an A-Report design holds one page. The first page is open now.\n\n")
            .Append("Save the other pages as separate designs in:\n").Append(folder).Append("\n\n")
            .Append(string.Join("\n", fileNames.Select(name => "• " + name + (existing.Contains(name) ? " (already exists, will be skipped)" : ""))))
            .Append("\n\nSave them now?");
        return MessageBox.Show(owner, text.ToString(), "Import: more pages", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    public void ShowImportReport(ImportResult result)
    {
        var dialog = new ImportReportDialog(result) { Owner = owner };
        dialog.ShowDialog();
    }

    public void OpenExternally(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
}
