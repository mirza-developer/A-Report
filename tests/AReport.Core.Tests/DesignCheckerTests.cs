using AReport.Core.Tests.Support;
using AReport.Data;
using AReport.Model;
using AReport.Services;

namespace AReport.Core.Tests;

public class DesignCheckerTests
{
    private static readonly IDesignChecker Checker = ReportServiceFactory.CreateChecker();

    private static DesignCheckResult Check(ReportDesign design, ReportData? data = null) => Checker.Check(design, data ?? new ReportData());

    private static TextElement Fits(string text = "Hello") => new() { Name = "ok", Text = text, X = 10, Y = 10, Width = 60, Height = 10, FontSize = 10 };

    [Fact]
    public void A_design_that_fits_has_nothing_to_check()
    {
        var result = Check(TestKit.Design(Fits()));

        Assert.True(result.IsClean);
        Assert.False(result.HasErrors);
        Assert.Equal(1, result.PageCount);
        Assert.Empty(result.ElementIds);
    }

    [Fact]
    public void Text_that_does_not_fit_is_flagged_on_its_element()
    {
        var clipped = new TextElement { Name = "Total", Text = "A very long line that cannot fit in such a small box without being cut off", X = 10, Y = 30, Width = 20, Height = 5, FontSize = 12, WordWrap = true };

        var result = Check(TestKit.Design(Fits(), clipped));

        var issue = Assert.Single(result.Issues);
        Assert.Equal(DesignIssueSeverity.Warning, issue.Severity);
        Assert.Equal(clipped.Id, issue.ElementId);
        Assert.Contains("'Total'", issue.Message);
        Assert.Contains("clipped", issue.Message);
        Assert.Equal([clipped.Id], result.ElementIds);
    }

    [Fact]
    public void Missing_images_barcodes_that_cannot_be_encoded_and_unknown_data_are_flagged()
    {
        var image = new ImageElement { Name = "Logo", ImageKey = "logo", X = 10, Y = 10, Width = 20, Height = 20 };
        var barcode = new BarcodeElement { Name = "Ean", Symbology = BarcodeSymbology.Ean13, Content = "4006381333932", X = 10, Y = 40, Width = 50, Height = 20 };   // wrong check digit
        var unknown = new TextElement { Name = "Who", Text = "Hello {Customer.Name}", X = 10, Y = 70, Width = 60, Height = 10 };

        var result = Check(TestKit.Design(image, barcode, unknown));

        Assert.Contains(result.Issues, i => i.ElementId == image.Id && i.Message.Contains("logo") && i.Message.Contains("not provided"));
        Assert.Contains(result.Issues, i => i.ElementId == barcode.Id && i.Message.Contains("check digit"));
        Assert.Contains(result.Issues, i => i.ElementId == unknown.Id);
        Assert.All(result.Issues, i => Assert.Equal(DesignIssueSeverity.Warning, i.Severity));
    }

    [Fact]
    public void A_font_that_is_not_available_is_flagged_where_it_is_used()
    {
        var text = new TextElement { Name = "Fancy", Text = "x", FontFamily = "No Such Font 123", X = 10, Y = 10, Width = 40, Height = 10 };

        var result = Check(TestKit.Design(text));

        Assert.Contains(result.Issues, i => i.ElementId == text.Id && i.Message.Contains("No Such Font 123"));
    }

    [Fact]
    public void A_font_warning_comes_back_every_time_not_only_the_first_time()
    {
        var text = new TextElement { Name = "Fancy", Text = "x", FontFamily = "No Such Font 456", X = 10, Y = 10, Width = 40, Height = 10 };
        var design = TestKit.Design(text);

        // the same checker, the same font: the font system remembers the stand-in, and must still warn on the later runs
        for (int run = 0; run < 3; run++)
            Assert.Contains(Check(design).Issues, i => i.ElementId == text.Id && i.Message.Contains("No Such Font 456"));
    }

    [Fact]
    public void Built_in_fonts_never_warn()
    {
        var texts = new[] { "Helvetica", "Arial", "Times New Roman", "Courier New" }
            .Select(f => new TextElement { Text = "x", FontFamily = f, X = 10, Y = 10, Width = 40, Height = 10 }).ToArray();
        Assert.True(Check(TestKit.Design(texts)).IsClean);
    }

    [Fact]
    public void The_same_element_in_every_row_is_reported_once()
    {
        var narrow = new TextElement { Name = "Cell", Text = "{.Name} is a long long long name", X = 0, Width = 15, Height = 5, FontSize = 12, WordWrap = true };
        var band = new RepeaterElement { DataSource = "Items", X = 10, Y = 10, Width = 100, Header = new Band(), Row = new Band { HeightMm = 5, Elements = [narrow] } };
        var data = new ReportData().AddDataSource("Items", new object?[] { new { Name = "a" }, new { Name = "b" }, new { Name = "c" } });

        var result = Check(TestKit.Design(band), data);

        Assert.All(result.Issues.Where(i => i.ElementId == narrow.Id), i => Assert.Contains("clipped", i.Message));
        Assert.Equal(1, result.Issues.Count(i => i.ElementId == narrow.Id && i.Message.Contains("clipped")));
    }

    [Fact]
    public void Problems_that_belong_to_no_element_are_listed_too()
    {
        var band = new RepeaterElement { DataSource = "Missing", X = 10, Y = 10, Width = 100, Header = new Band(), Row = new Band { HeightMm = 5 } };

        var result = Check(TestKit.Design(band));

        var issue = Assert.Single(result.Issues);
        Assert.Null(issue.ElementId);
        Assert.Contains("Missing", issue.Message);
    }

    [Fact]
    public void A_design_that_cannot_be_laid_out_has_errors_and_no_pages()
    {
        var design = TestKit.Design(Fits());
        design.Page.MarginLeftMm = 250;   // wider than the page: no printable area

        var result = Check(design);

        Assert.True(result.HasErrors);
        Assert.Equal(0, result.PageCount);
        Assert.All(result.Issues, i => Assert.Equal(DesignIssueSeverity.Error, i.Severity));
    }

    [Fact]
    public void The_check_agrees_with_the_pdf_service_about_warnings()
    {
        var clipped = new TextElement { Name = "Total", Text = "A very long line that cannot fit in such a small box without being cut off", X = 10, Y = 30, Width = 20, Height = 5, FontSize = 12, WordWrap = true };
        var design = TestKit.Design(clipped);

        var pdf = TestKit.Service().GenerateAsync(design, new ReportData()).GetAwaiter().GetResult();
        var check = Check(design);

        Assert.Equal(pdf.Warnings.OrderBy(w => w), check.Issues.Select(i => i.Message).OrderBy(w => w));
        Assert.Equal(pdf.PageCount, check.PageCount);
    }

    [Fact]
    public void Checking_never_changes_the_design()
    {
        var design = TestKit.Design(Fits(), new TextElement { Text = "{Missing}", X = 10, Y = 30, Width = 30, Height = 8 });
        var serializer = new AReport.Serialization.ArtSerializer();
        var before = serializer.Serialize(design);

        Check(design);

        Assert.Equal(before, serializer.Serialize(design));
    }

    [Fact]
    public void Layout_issues_carry_the_element_id_in_the_document()
    {
        var clipped = new TextElement { Name = "T", Text = "very long text that cannot possibly fit here", X = 10, Y = 10, Width = 10, Height = 4, FontSize = 12, WordWrap = true };

        var document = TestKit.Layout().Layout(TestKit.Design(clipped), new ReportData());

        var issue = Assert.Single(document.Issues, i => i.Message.Contains("clipped"));
        Assert.Equal(clipped.Id, issue.ElementId);
        Assert.Contains(issue.Message, document.Warnings);
    }
}
