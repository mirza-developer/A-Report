using System.Windows;

namespace AReport.Designer.Views;

/// <summary>A short guide: how a report is built, how to add data, and the shortcuts.</summary>
public partial class HelpDialog : Window
{
    private readonly DesignerViewModel _viewModel;

    public HelpDialog(DesignerViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnShowWelcomeAgain(object sender, RoutedEventArgs e)
    {
        _viewModel.ShowWelcomeAgainCommand.Execute(null);
        DialogResult = true;
    }

    /// <summary>Closes the guide so the answer (status bar, or the update banner) is visible in the main window.</summary>
    private void OnCheckForUpdates(object sender, RoutedEventArgs e)
    {
        _viewModel.CheckForUpdatesCommand.Execute(null);
        DialogResult = true;
    }
}
