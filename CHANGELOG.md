# Changelog

All notable changes are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/) and the project uses [Semantic Versioning](https://semver.org/).

## [1.0.0] - Unreleased

### Added
- `.art` version 2: report and page bands, dictionary, shapes, barcodes, repeaters and richer text; version 1 files remain readable.
- `AReport.Core`: serialization, validation, template and aggregate binding, paginated layout, Stimulsoft import with conversion messages, and a dependency-free PDF writer with TrueType-outline font embedding and text shaping.
- `ReportExporter`, a compatibility adapter for the old `PdfExporter` call shape.
- `AReport.Blazor`: `AddAReport()`, `IReportBrowser` (download / blob URL), `<ReportViewer>`.
- WPF designer and platform-independent view-models: canvas and section editing, dictionary and import dialogs, text formatting, undo/redo and PDF preview.
- Core, designer view-model and Blazor registration test suites; two design-system rules enforced by tests.

### Known limitations
- CFF/CFF2 fonts, underline, strikeout and OpenType mark positioning are unsupported. Stimulsoft import covers a subset and does not guarantee visual fidelity; see [README.md](README.md#limitations) and [STATUS.md](STATUS.md).
