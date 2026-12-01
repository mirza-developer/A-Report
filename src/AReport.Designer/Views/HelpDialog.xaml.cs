using System.Windows;
using System.Windows.Input;

namespace AReport.Designer.Views;

/// <summary>A short guide: how a report is built, how to add data, and the shortcuts.</summary>
public partial class HelpDialog : Window
{
    private readonly ICommand _showWelcomeAgain;

    public HelpDialog(ICommand showWelcomeAgain)
    {
        _showWelcomeAgain = showWelcomeAgain;
        InitializeComponent();
    }

    private void OnShowWelcomeAgain(object sender, RoutedEventArgs e)
    {
        _showWelcomeAgain.Execute(null);
        DialogResult = true;
    }
}
