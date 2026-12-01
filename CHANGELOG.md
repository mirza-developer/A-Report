# Changelog

All notable changes are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/) and the project uses [Semantic Versioning](https://semver.org/).

## [1.2.1] - Unreleased

### Fixed
- Include the compiled `ReportViewer` component and its JavaScript static asset in `AReport.Blazor`.

## [1.0.0] - Unreleased

### Added
- `.art` version 2: report and page bands, dictionary, shapes, barcodes, repeaters and richer text; version 1 files remain readable.
- `AReport.Core`: serialization, validation, template and aggregate binding, paginated layout, Stimulsoft import with conversion messages, and a dependency-free PDF writer with TrueType-outline font embedding and text shaping.
- `ReportExporter`, a compatibility adapter for the old `PdfExporter` call shape.
- `AReport.Blazor`: `AddAReport()`, `IReportBrowser` (download / blob URL), `<ReportViewer>`.
- WPF designer and platform-independent view-models: canvas and section editing, dictionary and import dialogs, text formatting, undo/redo and PDF preview.
- Core, designer view-model and Blazor registration test suites; design-system rules enforced by tests.
- Designer redesign: command bar with icons and labels, an **Add** palette grouped into Basics, Data and codes, and Shapes, and a tabbed side panel (Properties, Sections, Data).
- Designer **update check**: on start-up it asks GitHub for the latest release and, if newer, shows a banner with Download (installer), What's new, Later and Skip this version. It is silent offline, can be turned off in Help, and Help has a manual "Check for updates".
- Designer **Import** menu in the top bar: Stimulsoft (.mrt) is connected to the existing converter; FastReport is listed as "coming soon".
- Designer teaching aids: welcome card on an empty report, a hint line that follows the selection, tooltips, and a help guide on `F1`.
- Designer light and dark themes: **Auto** follows the Windows setting live, **Light** and **Dark** override it; the choice is remembered. The report page stays white.
- New app icon (`assets/icon.png`, `assets/icon.ico` with 16–256 px images) and an in-app vector logo.
- Complete `DESIGN.md` (tokens for both themes with computed contrast, layout, components, teaching rules, R1–R20) with tests for theme parity, contrast, resource references and icon files.

### Known limitations
- CFF/CFF2 fonts, underline, strikeout and OpenType mark positioning are unsupported. Stimulsoft import covers a subset and does not guarantee visual fidelity; see [README.md](README.md#limitations) and [STATUS.md](STATUS.md).
