# Architecture and code map

This guide maps the current implementation for contributors and agents. Source and tests are authoritative if they differ from this overview. For public usage start with [README.md](README.md); for data contracts see [ART_FORMAT.md](ART_FORMAT.md).

## Solution and dependencies

| Project | Target and role | Depends on |
|---|---|---|
| `src/AReport.Core` | `net9.0`; report model, loading, binding, pagination and PDF generation; packable | .NET runtime; no third-party package references |
| `src/AReport.Blazor` | `net9.0`; Blazor Server DI, PDF viewer and browser interop; packable | Core and `Microsoft.AspNetCore.App` |
| `src/AReport.Designer.ViewModels` | `net9.0`; platform-independent designer state, commands and history | Core |
| `src/AReport.Designer` | `net9.0-windows`; WPF application and dialogs | Designer.ViewModels, transitively Core |
| `tests/AReport.Core.Tests` | Core, PDF, font, import and design-system tests | Core |
| `tests/AReport.Designer.Tests` | View-model tests using a fake shell, not WPF UI tests | Designer.ViewModels |
| `tests/AReport.Blazor.Tests` | Blazor service-registration and viewer lifecycle tests | Blazor |

`A-Report.slnx` includes all seven projects. `global.json` requests SDK 9.0.200 with `latestFeature` roll-forward. `Directory.Packages.props` centralizes package versions; `Directory.Build.props` sets C# 13, nullable and analyzer settings. `src/Directory.Build.props` contains shared packaging metadata. CI sets warnings as errors by default, but several project files explicitly opt out; consult the files rather than assuming uniform policy.

## Report generation

1. An application builds `ReportData` with variables, data sources and images, and calls `IReportService.GenerateAsync` by report name or with a `ReportDesign`.
2. For a name, `FileSystemDesignSource` resolves an `.art` file below `ReportsDirectory`; a custom `IDesignSource` can supply designs from elsewhere. `ArtSerializer` reads JSON into the model.
3. `DesignValidator` checks the design; invalid designs produce `ReportDesignException` with individual issues. See [ART_FORMAT.md](ART_FORMAT.md#validation-and-errors).
4. `LayoutEngine` clones input data, fills missing dictionary defaults, resolves templates and creates a `LaidOutDocument` of page draw items. It performs up to three layout passes to resolve page counts. Tables are compiled into repeater sections. Page/report bands and body flow have distinct placement rules.
5. `PdfRenderer` translates layout items to PDF, using font, barcode and image support. `PdfOutputValidator` checks the bytes. `ReportResult` carries bytes, filename, content type, page count and nonfatal warnings.

`ReportServiceFactory` assembles the default `IDesignSource`, validator, layout, renderer, output validator, font system and template engine. It accepts options, `TimeProvider`, a custom source and a font library. `ReportService.GenerateAsync` runs CPU-bound layout and rendering on a task; the service checks cancellation before scheduling but does not pass a token into those synchronous stages. `ReportExporter` provides the legacy API shape and intentionally retains its missing-image-file behavior.

### Core navigation

| Location | Responsibility |
|---|---|
| `Model/ReportDesign.cs`, `Elements.cs`, `Band.cs`, `ReportDictionary.cs`, `Enums.cs` | In-memory report contract, fields, elements and enums |
| `Serialization/ArtSerializer.cs` | JSON options, version checks, file and stream I/O |
| `Services/DesignValidator.cs`, `ReportService.cs`, `ReportServiceFactory.cs`, `IDesignSource.cs` | Validation and orchestration |
| `Data/ReportData.cs`, `ValueResolver.cs`, `SampleData.cs`, `ValueFormatter.cs` | Runtime inputs, member lookup, preview data and formatting |
| `Templates/TemplateEngine.cs`, `BindingContext.cs` | Template parsing, resolution, built-ins and aggregates |
| `Layout/LayoutEngine.cs`, `TableCompiler.cs`, `TextLayouter.cs`, `DrawItems.cs` | Pagination, table compilation, text layout and render-neutral output |
| `Pdf/PdfRenderer.cs`, `PdfFontResources.cs`, `PdfImageWriter.cs`, `PdfPrimitives.cs` | PDF output and embedded resources |
| `Fonts/FontSystem.cs`, `FontLibrary.cs`, `TextShaper.cs`, `TrueTypeFont.cs`, `TrueTypeSubsetter.cs` | Font discovery, fallback, shaping and TrueType subsets |
| `Imaging/`, `Barcodes/`, `Import/StimulsoftImporter.cs`, `Import/FastReportImporter.cs` | Image decoding (PNG, JPEG, GIF and BMP via PNG), barcode encoding (`BarcodeEncoder` is the single entry point) and `.mrt` / `.frx` conversion (one result per page; `ColorNames` is the shared table of .NET colour names) |
| `Services/DesignChecker.cs` | Runs the layout without a PDF and returns per-element issues; used by the designer's Checks tab |
| `ReportOptions.cs`, `Fonts/FontOptions.cs`, `Exceptions.cs` | Configuration and public error types |

## Designer

`DesignerViewModel` owns the current Core model, selection, editing commands and state. `ElementFactory` creates elements; `PropertyRow` exposes property editing. `HistoryService` stores serialized design snapshots for undo/redo. `IDesignerShell` abstracts file dialogs, confirmations, editors and external preview; `Views/WpfShell.cs` implements it for WPF and tests use fakes.

`Views/MainWindow.xaml` and its code-behind wire commands and responsive controls. `Views/DesignSurface.cs` draws and interacts with the canvas. `SectionLayout` maps an element and its container to page coordinates: body elements use page coordinates, band elements are relative to the band's left/top, and repeater cells to their section. Convert edits back to the model's relative coordinates. A repeater's designer extent is header + one row + optional footer; its runtime height depends on data. `Views/DictionaryDialog`, `ColumnsDialog`, and `ImportReportDialog` provide the corresponding workflows. `Themes/Tokens.xaml` (sizes, fonts, spacing), `Themes/Colors.Light.xaml` / `Colors.Dark.xaml` (colours and brushes, swapped at run time by `Views/ThemeService`), `Themes/Icons.xaml` (outline icons) and [DESIGN.md](DESIGN.md) define the design system. `DesignerViewModel.Guidance.cs` holds the theme choice, the welcome card and the hint line; `Services/DesignerSettings.cs` stores them in `%APPDATA%\A-Report\designer-settings.json`. `Views/HelpDialog` is the `F1` guide. `DesignerViewModel.Checks.cs` runs `IDesignChecker` a moment after each change and exposes the Checks list and the flagged element ids that `DesignSurface` marks on the page. `Services/UpdateChecker.cs` (`GitHubUpdateChecker`) reads the latest GitHub release and `DesignerViewModel.Updates.cs` turns it into the update banner; both are unit-tested without a network.

## Blazor

`ServiceCollectionExtensions.AddAReport` registers singleton options, time provider, report service and legacy adapter, plus scoped `IReportBrowser`; an `IDesignSource` may be registered before calling it. `ReportViewer.razor` creates its iframe URL after interactive rendering, not during prerendering, and cleans up stale URLs when reports change or the component is disposed. `ReportBrowser.cs` imports `wwwroot/areport.js` to stream/download bytes and create/revoke URLs. Viewer changes must consider overlapping updates, URL cleanup and disconnected circuits; the package smoke test checks server rendering with a report and asset delivery, not browser interaction.

## Operational boundaries

- The importers convert a subset of Stimulsoft `.mrt` and FastReport `.frx` reports and report known losses; absence of messages is not a visual comparison. See [STATUS.md](STATUS.md).
- Font fallback depends on available deployment fonts and configuration. TrueType `glyf` outlines are supported; CFF/CFF2 and mark positioning are not. WPF preview and final PDF can differ.
- `samples/reports/invoice.art` is a representative v2 report. Tests and their support/fixture files supply additional examples. No 26-report external corpus is included in this repository.
- `.github/workflows/ci.yml` defines Windows solution and Ubuntu portable checks; `.github/workflows/release.yml` builds, tests, publishes NuGet packages and creates release artifacts on pushes to `master`. See [TESTING.md](TESTING.md) before running workflows.
