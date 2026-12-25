# A-Report

Open-source reporting toolkit that lets you design once on Windows and turn data into polished PDFs across .NET 9 and Blazor Server.

<p align="center">
  <img src="images/Designer.png" width="48%" />
  <img src="images/Designer-dark.png" width=48%" />
</p>

## Current version : 1.5.0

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

# Quick start

## Designer

<p align="center">
  <img src="images/Designer-import.png" width="48%" />
</p>

Import your Stimulsoft (`.mrt`) or FastReport (`.frx`) report into the designer, edit it, and save it as a `.art` file. The designer is Window.     

## Blazor Server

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


## Contribution 
Feel free to fork and submit pull requests. Please follow the [working conventions](AGENTS.md) when contributing, and ensure that your changes are covered by tests.

For contributors and agents: [architecture and code map](ARCHITECTURE.md), [format reference](ART_FORMAT.md), [testing and handoff](TESTING.md), [designer rules](DESIGN.md), and [current status](STATUS.md). These documents are guides; the source and tests remain authoritative.

## License

MIT, see [LICENSE](LICENSE).
