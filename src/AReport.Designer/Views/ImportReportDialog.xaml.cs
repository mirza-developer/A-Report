using System.Windows;
using AReport.Import;

namespace AReport.Designer.Views;

public partial class ImportReportDialog : Window
{
    public ImportReportDialog(ImportResult result)
    {
        InitializeComponent();

        int warnings = result.Messages.Count(m => m.Severity == ImportSeverity.Warning);
        Heading.Text = warnings == 0 ? "Imported without reported warnings" : $"Imported with {warnings} warning(s)";
        Summary.Text = warnings == 0
            ? "The importer reported no unsupported items. Review the layout before relying on it; conversion does not guarantee visual equivalence."
            : "The importer reported items that could not be converted exactly. Review them in the designer, then save the report as an .art file.";
        Messages.ItemsSource = result.Messages;
    }
}
