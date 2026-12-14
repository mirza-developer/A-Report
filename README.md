# A-Report

Design reports in a Windows app, render them to PDF inside your .NET 9 / Blazor Server app.

| Piece | What it is |
|---|---|
| [**`AReport.Core`** (NuGet)](https://www.nuget.org/packages/AReport.Core/) | Loads `.art` report files, binds your data, paginates tables and writes PDF. No third-party dependencies. |
| [**`AReport.Blazor`** (NuGet)](https://www.nuget.org/packages/AReport.Blazor/) | `AddAReport()` for DI, a `<ReportViewer>` component and a browser download helper for Blazor Server. |
| **`AReport.Designer.ViewModels`** | Platform-independent designer state, commands, editing and undo/redo. |
| **`AReport.Designer`** | Windows (WPF) designer that creates and edits `.art` files and imports Stimulsoft (`.mrt`) and FastReport (`.frx`) reports. Follows [DESIGN.md](DESIGN.md). |

```
designer (.art file) ──► AReport.Core ──► PDF bytes ──► <ReportViewer> / download in the browser
                              ▲
                  your data (variables, tables, images)
```

## Quick start (Blazor Server)

Reference `AReport.Blazor` 1.2.1 or later and add `@using AReport.Blazor` and `@using AReport.Services` to your Razor imports. Version 1.2.0 did not include the viewer or its JavaScript asset. The viewer imports `_content/AReport.Blazor/areport.js` automatically after interactive rendering; ensure your app serves static web assets. Prerendering can show the toolbar, but the PDF preview needs an interactive Blazor render mode and an active circuit. Call `IReportBrowser` methods only after interactivity is available.

```csharp
// Program.cs
builder.Services.AddAReport(o => o.ReportsDirectory = Path.Combine(builder.Environment.WebRootPath, "reports"));
```

Put `invoice.art` (made in the designer) in `wwwroot/reports/`, then:

```razor
@inject IReportService Reports
@inject IReportBrowser Browser

<ReportViewer Report="_report" Height="80vh" />
<button @onclick="Create">Create</button>

@code {
    private ReportResult? _report;

    private async Task Create()
    {
        var data = new ReportData()
            .AddVariable("InvoiceNumber", "INV-42")
            .AddVariable("Customer", new { Name = "Ada", Address = "12 Analytical Engine Road" })
            .AddDataSource("Lines", lines)                       // any IEnumerable, DataTable, list of dictionaries…
            .AddImageFile("logo", "wwwroot/img/logo.png");       // PNG, JPEG, GIF or BMP
        _report = await Reports.GenerateAsync("invoice", data, title: "Invoice 42");

        // or: await Browser.DownloadAsync(_report);
        // _report.Warnings lists unresolved placeholders, missing images, …
    }
}
```

Without Blazor or DI:

```csharp
var reports = ReportServiceFactory.Create(new ReportOptions { ReportsDirectory = "reports" });
ReportResult pdf = await reports.GenerateAsync("invoice", data);
File.WriteAllBytes(pdf.FileName, pdf.Content);
```

## The `.art` format

UTF-8 JSON, with geometry in millimetres. The current version is `"schemaVersion": 2`; version 1 files also load, and saving writes version 2. See the [format reference](ART_FORMAT.md) and [`samples/reports/invoice.art`](samples/reports/invoice.art).

| Element | Notes |
|---|---|
| `text` | Template with `{placeholders}`, font family, size, bold/italic, colour, alignment, wrapping, direction and rotation |
| `rectangle`, `line`, `shape` | Fill/stroke colour and width; shape includes geometric primitives and arrows |
| `image` | `imageKey` (supplied at run time) or `embeddedImageBase64`; fit `Contain` or `Stretch`; PNG, JPEG, GIF (first frame) or BMP |
| `table` | Repeats a row per item of a data source, header repeats on every page, column weights, formats, zebra rows, optional sorting |
| `repeater` | Data-band header, repeating row and optional footer; rows grow and flow across pages; optional sorting and group levels (each with a header and footer, group totals) |
| `barcode` | QR, Data Matrix, Code 128, Code 39, EAN-13, EAN-8, UPC-A or ITF (Interleaved 2 of 5) with placeholder content; EAN/UPC check digits are added or verified |

Ordinary body elements can set `repeatOnEveryPage` for page-level headers, footers or watermarks. Flowing tables and repeaters paginate their rows instead; ordinary body content below a flow element can move to a later page with it.

**Placeholders:** `{Name}`, `{Customer.Address.City}`, `{Total:N2}`, `{Now:yyyy-MM-dd}`, `{PageNumber}`, `{PageCount}`; `{{` and `}}` are literal braces. Inside a repeater, current-row fields take precedence over variables. Outside a row, lookup includes built-ins, variables and the first row of a named data source. Unresolved placeholders render empty and add a warning (set `StrictBindings` to make them throw). See [binding rules](ART_FORMAT.md#templates-and-binding) for aggregates and precedence.

**Layout rules worth knowing**
* Tables and data bands flow into subsequent pages within the printable area, reserving space for page bands. A report footer follows the content; a page footer repeats at the bottom of each page.
* Content below a growing table or repeater can move down with it; preview reports with representative data and check pagination.
* Text that does not fit its box is clipped and reported as a warning.

See [current limitations and verification status](STATUS.md#known-limitations-and-validation-still-needed) before deploying reports.

## Building and testing

```
dotnet build A-Report.slnx
dotnet test  A-Report.slnx          # the designer needs Windows to build
```

* `tests/AReport.Core.Tests` – model, serializer, binding, layout, PDF structure (every xref offset is verified), services, the sample report and the design-system rules.
* `tests/AReport.Designer.Tests` – the designer's view-model (undo/redo, drag, property editing, files, preview, theme choice, welcome card and hints, update check) without any UI.
* `tests/AReport.Blazor.Tests` – DI registration and viewer lifecycle tests with fake browser interop.

For contributors and agents: [architecture and code map](ARCHITECTURE.md), [format reference](ART_FORMAT.md), [testing and handoff](TESTING.md), [designer rules](DESIGN.md), and [current status](STATUS.md). These documents are guides; the source and tests remain authoritative.

## Design

SOLID/DRY in practice: one interface per pipeline step (`IDesignSource`, `IDesignSerializer`, `IDesignValidator`, `ILayoutEngine`, `IReportRenderer`, `IOutputValidator`, `IFontMetrics`, `ITemplateEngine`, `IValueResolver`), assembled by `ReportServiceFactory`; text wrapping, number formatting, colour parsing and PDF syntax each live in exactly one place.

## License

MIT, see [LICENSE](LICENSE).
