using AReport.Data;
using AReport.Fonts;
using AReport.Layout;
using AReport.Pdf;
using AReport.Serialization;
using AReport.Templates;

namespace AReport.Services;

/// <summary>Builds the default object graph. Used by the DI extension, the designer and tests; use it directly without DI.</summary>
public static class ReportServiceFactory
{
    /// <summary>The checker the designer uses to show where the PDF will differ from its page view. It lays the report out exactly as <see cref="Create"/> does.</summary>
    public static IDesignChecker CreateChecker(ReportOptions? options = null, TimeProvider? time = null, FontLibrary? fontLibrary = null) =>
        new DesignChecker(new DesignValidator(), CreateLayout(options ??= new ReportOptions(), time ?? TimeProvider.System, fontLibrary));

    private static LayoutEngine CreateLayout(ReportOptions options, TimeProvider time, FontLibrary? fontLibrary)
    {
        var resolver = new ValueResolver();
        var fonts = new FontSystem(fontLibrary ?? new FontLibrary(options.Fonts), options.Fonts);
        return new LayoutEngine(new StandardFontMetrics(), new TemplateEngine(resolver), resolver, options, time, fonts);
    }

    public static IReportService Create(ReportOptions? options = null, TimeProvider? time = null, IDesignSource? designSource = null, FontLibrary? fontLibrary = null)
    {
        options ??= new ReportOptions();
        time ??= TimeProvider.System;

        var layout = CreateLayout(options, time, fontLibrary);

        return new ReportService(
            designSource ?? new FileSystemDesignSource(options, new ArtSerializer()),
            new DesignValidator(),
            layout,
            new PdfRenderer(options, time),
            new PdfOutputValidator());
    }
}
