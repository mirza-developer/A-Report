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
            .AddImageFile("logo", "wwwroot/img/logo.png");       // PNG or JPEG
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

## Replacing the old `PdfExporter`

`ReportExporter` has the same shape as the old `PdfExporter` (lists of key/value pairs, images as file paths, a `MemoryStream` back):

```csharp
// before                                          // after
PdfExporter.WebRootPath = env.WebRootPath;         services.AddAReport(o => o.ReportsDirectory = Path.Combine(env.WebRootPath, "reports"));
var pdf = new PdfExporter();                       // inject ReportExporter instead
using var s = await pdf.DownloadPdf(               using var s = await exporter.DownloadPdf(
    "invoice", "Invoice", dataSources, images, variables);   "invoice", "Invoice", dataSources, images, variables);
```

Same behaviour as before: a missing image file is skipped silently, an empty or invalid result is an error, `PrintReport` returns the same kind of stream.
What changes: report files are `.art` (made with the designer) instead of Stimulsoft `.mrt`, and **no license key is needed**.

## The `.art` format

UTF-8 JSON, with geometry in millimetres. The current version is `"schemaVersion": 2`; version 1 files also load, and saving writes version 2. See the [format reference](ART_FORMAT.md) and [`samples/reports/invoice.art`](samples/reports/invoice.art).

| Element | Notes |
|---|---|
| `text` | Template with `{placeholders}`, font family, size, bold/italic, colour, alignment, wrapping, direction and rotation |
| `rectangle`, `line`, `shape` | Fill/stroke colour and width; shape includes geometric primitives and arrows |
| `image` | `imageKey` (supplied at run time) or `embeddedImageBase64`; fit `Contain` or `Stretch`; PNG/JPEG |
| `table` | Repeats a row per item of a data source, header repeats on every page, column weights, formats, zebra rows |
| `repeater` | Data-band header, repeating row and optional footer; rows grow and flow across pages |
| `barcode` | QR, Data Matrix or Code 128 with placeholder content |

Ordinary body elements can set `repeatOnEveryPage` for page-level headers, footers or watermarks. Flowing tables and repeaters paginate their rows instead; ordinary body content below a flow element can move to a later page with it.

**Placeholders:** `{Name}`, `{Customer.Address.City}`, `{Total:N2}`, `{Now:yyyy-MM-dd}`, `{PageNumber}`, `{PageCount}`; `{{` and `}}` are literal braces. Inside a repeater, current-row fields take precedence over variables. Outside a row, lookup includes built-ins, variables and the first row of a named data source. Unresolved placeholders render empty and add a warning (set `StrictBindings` to make them throw). See [binding rules](ART_FORMAT.md#templates-and-binding) for aggregates and precedence.

**Layout rules worth knowing**
* Tables and data bands flow into subsequent pages within the printable area, reserving space for page bands. A report footer follows the content; a page footer repeats at the bottom of each page.
* Content below a growing table or repeater can move down with it; preview reports with representative data and check pagination.
* Text that does not fit its box is clipped and reported as a warning.

## Limitations

* Embedded fonts must have TrueType `glyf` outlines. CFF/CFF2 OpenType faces (including some `.otf` and `.ttc` fonts) are not embedded; unsupported faces are skipped during font discovery and fallback is used where available. `.ttc` collections are supported only when the selected face has TrueType outlines.
* Underline and strikeout are not supported. Combining marks and diacritics are not positioned with OpenType GPOS; complex-script output can therefore differ from a shaping engine with full mark positioning. Validate target scripts and installed fonts on the deployment OS. Missing glyphs use fallback fonts or produce a warning.
* Stimulsoft import is a conversion, not a visual-equivalence guarantee. Only the first page is imported. Group bands, charts, master-detail relations, sorting and conditional formatting are unsupported and reported. Images are limited to supported PNG/JPEG data. Unknown barcode types are approximated as Code 128 and warned about; verify that the result encodes the intended data.
* Import messages report known unsupported conversions, not all possible differences between Stimulsoft and A-Report. Review and preview every imported report before production use.
* Images supported by the renderer: PNG (8-bit, non-interlaced) and JPEG (grayscale/RGB). GIF/BMP/CMYK/16-bit images are rejected with a warning.
* Canvas output is a design preview. Font substitution and some rendering details may differ from the final PDF; compare the exported PDF when layout fidelity matters.

## Building and testing

```
dotnet build A-Report.slnx
dotnet test  A-Report.slnx          # the designer needs Windows to build
```

* `tests/AReport.Core.Tests` – model, serializer, binding, layout, PDF structure (every xref offset is verified), services, the sample report and the design-system rules.
* `tests/AReport.Designer.Tests` – the designer's view-model (undo/redo, drag, property editing, files, preview) without any UI.
* `tests/AReport.Blazor.Tests` – DI registration.

For contributors and agents: [architecture and code map](ARCHITECTURE.md), [format reference](ART_FORMAT.md), [testing and handoff](TESTING.md), [designer rules](DESIGN.md), and [current status](STATUS.md). These documents are guides; the source and tests remain authoritative.

## Automated releases

Every push to `master` builds and tests the solution, publishes `AReport.Core` and `AReport.Blazor` to nuget.org, and creates a GitHub release with a self-contained Windows x64 designer ZIP and a signed x64 MSIX installer. The NuGet packages and symbol packages are also attached to the release. Tag pushes alone do not start this workflow.

The version is `<major>.<minor>.<workflow run number>`, using the major and minor components of `VersionPrefix` in `src/Directory.Build.props`. The release tag is `v<version>` and the MSIX version is `<version>.0`. Each run number must fit in an MSIX version component (at most 65535); change the versioning scheme before that limit. Existing NuGet versions and release tags must not collide with generated versions. Publishing is not atomic: if one package has already been published when a later step fails, resolve the partial release before retrying; NuGet versions cannot be overwritten.

NuGet publishing uses [Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing), not a stored API key. On nuget.org, open **Trusted Publishing** and add a GitHub policy with:

* **Repository Owner:** `mirza-developer`
* **Repository:** `A-Report`
* **Workflow File:** `release.yml` (file name only, without `.github/workflows/`)
* **Environment:** leave empty; this workflow does not use a GitHub environment.
* **Policy owner and scopes:** select the user or organization owning the packages and allow publishing both `AReport.Core` and `AReport.Blazor`, including new packages if this is their first publication.

Configure these repository secrets before pushing:

* `NUGET_USER`: your nuget.org username (profile name), not your email address.
* `MSIX_CERTIFICATE`: the Base64-encoded contents of a password-protected PFX containing the MSIX code-signing certificate and private key.
* `MSIX_CERTIFICATE_PASSWORD`: the PFX password.

The publish job grants `id-token: write` and runs `NuGet/login@v1` immediately before pushing the packages. The action exchanges GitHub's OIDC token for a temporary NuGet API key valid for one hour, shared by both push steps. No `NUGET_API_KEY` repository secret is used; remove the old secret and revoke its long-lived key if it is no longer needed elsewhere.

The workflow checks the PFX certificate against a pinned SHA-256 fingerprint, then trusts its public certificate in the GitHub-hosted Windows runner's machine root store. This requires administrator access and is intended only for the disposable GitHub-hosted runner: it makes that certificate a machine-wide trust anchor until the runner is discarded. Do not use this step unchanged on a persistent self-hosted runner. The pin is for the self-signed certificate generated for this repository; when replacing or renewing it, independently verify and update the fingerprint in `release.yml` along with the secrets. The step has a two-minute timeout and logs its progress if certificate installation stalls.

Runner trust does **not** make the MSIX trusted on users' computers. Users must separately trust the verified public certificate before installing a self-signed MSIX; the self-contained ZIP does not require that or a separate .NET runtime. For public distribution, a publicly trusted code-signing certificate is preferable. The signing certificate must be valid; the manifest publisher is taken from its subject. SignTool uses the DigiCert timestamp service. Configure repository Actions permissions to allow creating releases and requesting OIDC tokens, and ensure the generated versions are available on nuget.org.

## Design

SOLID/DRY in practice: one interface per pipeline step (`IDesignSource`, `IDesignSerializer`, `IDesignValidator`, `ILayoutEngine`, `IReportRenderer`, `IOutputValidator`, `IFontMetrics`, `ITemplateEngine`, `IValueResolver`), assembled by `ReportServiceFactory`; text wrapping, number formatting, colour parsing and PDF syntax each live in exactly one place.

## License

MIT, see [LICENSE](LICENSE).
