using System.Text;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Designer.Tests;

public class UnicodeSaveTests : IDisposable
{
    private const string Persian = "تاریخ و ساعت تولید گزارش";

    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public UnicodeSaveTests() => _vm = new DesignerViewModel(_shell);

    public void Dispose() => _shell.Dispose();

    [Fact]
    public void A_report_saved_from_the_designer_keeps_persian_text_readable_in_the_file()
    {
        _vm.AddElement("text");
        Assert.IsType<TextElement>(_vm.SelectedElement).Text = Persian + " {Customer.Name} ۱۲۳";
        var path = _shell.Path_("persian.art");
        _shell.SaveAnswers.Enqueue(path);

        Assert.True(_vm.SaveAsync(false).GetAwaiter().GetResult());

        var text = File.ReadAllText(path, new UTF8Encoding(false, throwOnInvalidBytes: true));
        Assert.Contains(Persian + " {Customer.Name} ۱۲۳", text);
        Assert.DoesNotContain("\\u06", text);

        var reopened = new ArtSerializer().LoadFromFileAsync(path).GetAwaiter().GetResult();
        Assert.Equal(Persian + " {Customer.Name} ۱۲۳", Assert.IsType<TextElement>(Assert.Single(reopened.Elements)).Text);
    }

    [Fact]
    public void An_old_file_with_unicode_escapes_opens_in_the_designer_and_is_saved_readable()
    {
        var serializer = new ArtSerializer();
        var design = new ReportDesign { Name = "قدیمی", Elements = [new TextElement { Text = Persian, X = 5, Y = 5, Width = 60, Height = 8 }] };
        var legacy = System.Text.RegularExpressions.Regex.Replace(serializer.Serialize(design), @"[^\x00-\x7F]", m => $"\\u{(int)m.Value[0]:x4}");
        var source = _shell.Path_("old.art");
        File.WriteAllText(source, legacy, new UTF8Encoding(false));
        Assert.DoesNotContain(Persian, legacy);

        _vm.OpenFile(source);
        Assert.Equal(Persian, Assert.IsType<TextElement>(Assert.Single(_vm.Design.Elements)).Text);
        Assert.True(_vm.SaveAsync(false).GetAwaiter().GetResult());                // Save over the same file

        var saved = File.ReadAllText(source);
        Assert.Contains(Persian, saved);
        Assert.DoesNotContain("\\u06", saved);
    }
}
