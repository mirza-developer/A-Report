using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using AReport.Imaging;
using AReport.Model;
using Microsoft.Win32;

namespace AReport.Designer.Views;

public partial class DictionaryDialog : Window
{
    public static Array TypeValues => Enum.GetValues(typeof(VariableType));

    public DictionaryDialog(ReportDictionary dictionary)
    {
        // Edit copies so Cancel leaves the design untouched.
        Variables = new ObservableCollection<VariableDefinition>(dictionary.Variables.Select(v => new VariableDefinition
        {
            Name = v.Name, Type = v.Type, DefaultValue = v.DefaultValue, Description = v.Description,
        }));
        DataSources = new ObservableCollection<DataSourceDefinition>(dictionary.DataSources.Select(s => new DataSourceDefinition
        {
            Name = s.Name, Description = s.Description,
            Fields = s.Fields.Select(f => new DataFieldDefinition { Name = f.Name, Type = f.Type }).ToList(),
        }));
        Images = new ObservableCollection<ImageResource>(dictionary.Images.Select(i => new ImageResource { Name = i.Name, Base64 = i.Base64 }));
        InitializeComponent();
    }

    public ObservableCollection<VariableDefinition> Variables { get; }
    public ObservableCollection<DataSourceDefinition> DataSources { get; }
    public ObservableCollection<ImageResource> Images { get; }

    public ReportDictionary? Result { get; private set; }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Result = new ReportDictionary
        {
            Variables = Variables.Where(v => !string.IsNullOrWhiteSpace(v.Name)).ToList(),
            DataSources = DataSources.Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList(),
            Images = Images.ToList(),
        };
        foreach (var source in Result.DataSources)
            source.Fields = source.Fields.Where(f => !string.IsNullOrWhiteSpace(f.Name)).ToList();
        DialogResult = true;
    }

    private void OnAddImage(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Add image", Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(this) != true) return;

        var bytes = File.ReadAllBytes(dialog.FileName);
        if (!ImageReader.TryRead(bytes, out _, out var error))
        {
            MessageBox.Show(this, error, "Error: cannot use the image", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        Images.Add(new ImageResource { Name = Path.GetFileNameWithoutExtension(dialog.FileName), Base64 = Convert.ToBase64String(bytes) });
    }

    private void OnRemoveImage(object sender, RoutedEventArgs e)
    {
        if (ImageList.SelectedItem is ImageResource image) Images.Remove(image);
    }
}
