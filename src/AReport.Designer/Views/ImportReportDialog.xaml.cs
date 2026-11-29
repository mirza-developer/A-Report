using System.Windows;
using AReport.Import;

namespace AReport.Designer.Views;

public partial class ImportReportDialog : Window
{
    public ImportReportDialog(ImportResult result)
    {
        InitializeComponent();

        int warnings = result.Messages.Count(m => m.Severity == ImportSeverity.Warning);
        Heading.Text = warnings == 0 ? "Imported without problems" : $"Imported with {warnings} warning(s)";
        Summary.Text = warnings == 0
            ? "Everything in the report was converted. Save it as an .art file to keep it."
            : "These parts could not be converted exactly. Check them in the designer, then save the report as an .art file.";
        Messages.ItemsSource = result.Messages;
    }
}
