# A-Report

Design reports in a Windows app, render them to PDF inside your .NET 9 / Blazor Server app.

| Piece | What it is |
|---|---|
| **`AReport.Core`** (NuGet) | Loads `.art` report files, binds your data, paginates tables and writes PDF. No third-party dependencies. |
| **`AReport.Blazor`** (NuGet) | `AddAReport()` for DI, a `<ReportViewer>` component and a browser download helper for Blazor Server. |
| **`AReport.Designer.ViewModels`** | Platform-independent designer state, commands, editing and undo/redo. |
| **`AReport.Designer`** | Windows (WPF) designer that creates and edits `.art` files. Follows [DESIGN.md](DESIGN.md). |

```
designer (.art file) ──► AReport.Core ──► PDF bytes ──► <ReportViewer> / download in the browser
                              ▲
                  your data (variables, tables, images)
```

## Quick start (Blazor Server)

Reference `AReport.Blazor` 1.2.1 or later and add `@using AReport.Blazor` and `@using AReport.Services` to your Razor imports. Version 1.2.0 did not include the viewer or its JavaScript asset. The viewer imports `_content/AReport.Blazor/areport.js` automatically; ensure your app serves static web assets.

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

## Limitations

* Embedded fonts must have TrueType `glyf` outlines. CFF/CFF2 OpenType faces (including some `.otf` and `.ttc` fonts) are not embedded; unsupported faces are skipped during font discovery and fallback is used where available. `.ttc` collections are supported only when the selected face has TrueType outlines.
* Underline and strikeout are not supported. Combining marks and diacritics are not positioned with OpenType GPOS; complex-script output can therefore differ from a shaping engine with full mark positioning. Validate target scripts and installed fonts on the deployment OS. Missing glyphs use fallback fonts or produce a warning.
* Stimulsoft import is a conversion, not a visual-equivalence guarantee. Every page is converted, but an A-Report design holds one page: the designer opens page 1 and offers to save the other pages as separate `.art` files next to the `.mrt` file (existing files are never overwritten). Data-band sorting and group bands (a plain field condition, header, footer, sort direction) are converted. Groups by an expression, group options such as `KeepGroupTogether` and page breaks, charts, master-detail relations and conditional formatting are unsupported and reported. Images can be PNG, JPEG, GIF or BMP. QR, Data Matrix, Code 128, Code 39, EAN-13, EAN-8, UPC-A and ITF barcodes are converted; other barcode types (for example PDF417, UPC-E or Codabar) are approximated as Code 128 and warned about, so verify that the result encodes the intended data.
* Import messages report known unsupported conversions, not all possible differences between Stimulsoft and A-Report. Review and preview every imported report before production use.
* Images supported by the renderer: PNG (8-bit, non-interlaced), JPEG (grayscale/RGB), GIF (first frame; transparent pixels become white) and BMP (uncompressed, 1 to 32 bits per pixel). CMYK JPEG, 16-bit PNG, RLE-compressed BMP and other formats such as WebP or TIFF are rejected with a warning.
* The designer canvas is a design view drawn with WPF. After each change the designer runs the real PDF layout on the sample data and lists where the PDF will differ in the **Checks** tab, flagging those elements on the page: text that does not fit, fonts that are replaced, missing images and data, barcodes that cannot be encoded. What it cannot show is the exact shape and spacing of the letters, which WPF and the PDF engine draw differently. Preview the PDF (F5) when layout fidelity matters.

## Building and testing

```
dotnet build A-Report.slnx
dotnet test  A-Report.slnx          # the designer needs Windows to build
```

* `tests/AReport.Core.Tests` – model, serializer, binding, layout, PDF structure (every xref offset is verified), services, the sample report and the design-system rules.
* `tests/AReport.Designer.Tests` – the designer's view-model (undo/redo, drag, property editing, files, preview, theme choice, welcome card and hints, update check) without any UI.
* `tests/AReport.Blazor.Tests` – DI registration.

For contributors and agents: [architecture and code map](ARCHITECTURE.md), [format reference](ART_FORMAT.md), [testing and handoff](TESTING.md), [designer rules](DESIGN.md), and [current status](STATUS.md). These documents are guides; the source and tests remain authoritative.

## Design

SOLID/DRY in practice: one interface per pipeline step (`IDesignSource`, `IDesignSerializer`, `IDesignValidator`, `ILayoutEngine`, `IReportRenderer`, `IOutputValidator`, `IFontMetrics`, `ITemplateEngine`, `IValueResolver`), assembled by `ReportServiceFactory`; text wrapping, number formatting, colour parsing and PDF syntax each live in exactly one place.

## License

MIT, see [LICENSE](LICENSE).
