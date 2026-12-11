# Changelog

All notable changes are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/) and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Fixed
- `.art` files now keep Persian, Arabic and every other non-ASCII text readable. The serializer used the default JSON encoder, which wrote each such character as a `\uXXXX` escape (`\u062A\u0627\u0631\u06CC\u062E ...` instead of `تاریخ`). Text is now written as it is in UTF-8 without a byte order mark; quotes, backslashes and control characters are still escaped as JSON requires. Files written by earlier versions still load, and become readable the next time they are saved.

### Tests
- `ArtSerializerUnicodeTests` (Persian everywhere in a design, strict UTF-8 files without a byte order mark, old escaped files, tricky characters such as the zero-width non-joiner, emoji and control characters), plus saved-file checks for the imported real Stimulsoft and FastReport reports and for saving from the designer.

## [1.4.0]

### Added
- FastReport import: the designer reads FastReport `.frx` reports (also gzip-compressed ones) from the Import menu and the Data tab, like the Stimulsoft import. Every report page becomes a design (page 1 opens, the others are offered as separate `.art` files), and bands, data sources and totals, data-band sorting, groups by a plain field, text with expressions and formats, pictures, lines, shapes and barcodes are converted. Anything that is not converted (conditional formatting, tables, charts, groups by an expression, master-detail, scripts and more) is listed in the import report.
- `FastReportImporter` in `AReport.Core` (`Import`, `ImportAllPages`, `ImportFile`, `ImportAllPagesFile`), returning the same `ImportResult` as the Stimulsoft importer.

### Fixed
- Stimulsoft import, found with a real report: a data band whose own height is 0 (it grows with its cells) now gets the height of its lowest cell instead of producing an invalid design; the columns of a business-object data source (`Name,System.Type`) are read into the dictionary; the page variables `PageNumberThrough`, `TotalPageCountThrough` and `PageNofMThrough` are mapped like their plain forms; and an empty picture placeholder without a size is skipped quietly instead of being reported.
- FastReport import no longer warns about the empty script skeleton that FastReport writes into every report; only a script with real code is reported, with the names of its methods.
- FastReport import: a data band without a data source in the file (applications often set it in code) now repeats over the source its fields refer to (for example `[Table.Size]`), adds that source to the dictionary (its description says it was inferred, so no import message is needed). Fields of several sources are reported. It used to print once.

### Changed
- The Import menu entry for FastReport is enabled; it was shown as "coming soon".
- Both importers share one table of all .NET colour names. Stimulsoft reports that use names such as `Firebrick` or `WhiteSmoke` now keep those colors instead of becoming transparent.
- The designer's prompt about saving the other pages of an imported report no longer names Stimulsoft.

### Tests
- A real Stimulsoft report (`tests/AReport.Core.Tests/Fixtures/ExitAction-Detail_6_Main.mrt`: A4, Persian right-to-left text, logo and stamps, a business-object list, a large signature form as the footer, 28 variables) is imported, laid out, saved, loaded and rendered in `StimulsoftRealWorldTests`, with small synthetic tests for each fix it led to.
- A real FastReport report (`tests/AReport.Core.Tests/Fixtures/RepRegisterTab2.frx`: landscape, Persian right-to-left text, a logo, page header and footer, a data source set in code) is imported, laid out, saved, loaded and rendered in `FastReportRealWorldTests`, so the importer is checked against a real file on every test run.
- Importer tests for the FastReport format (synthetic reports modeled on the real files), view-model tests for the FastReport import workflow, and tests for the shared color names.

## [1.3.0]

### Fixed
- Stimulsoft import preserves `{DateString}` as a variable instead of converting it to `{Now:d}`, whether or not the variable is declared in the report dictionary. Other reserved expressions, including `{DateTimeString}`, keep their existing mappings.

### Changed
- Imported reports that previously used `{DateString}` for the current date must use `{Now:d}` in the `.art` design. Existing `.art` files are not changed automatically. Reserved names are listed in the [format reference](ART_FORMAT.md#reserved-names).
- Clarified Stimulsoft import behavior: each source page becomes a separate design, the designer opens page 1 and offers to save the others without overwriting existing files, and data-band sorting and plain-field groups are converted. Expression-based groups, unsupported group options, and unreadable sorts are reported.
- Moved limitations from the README to [STATUS.md](STATUS.md), including import fidelity, image and font support, barcode approximations, and differences between the WPF design canvas and PDF output.
- Added NuGet package links for `AReport.Core` and `AReport.Blazor` to the README.

### Tests
- Added importer and designer regression tests for `{DateString}` in text and barcodes, declared and undeclared variables, saved pages, `.art` round trips, PDF output and the remaining reserved date/time mappings.

## [1.2.1] 

### Fixed
- Include the compiled `ReportViewer` component and its JavaScript static asset in `AReport.Blazor`.

## [1.0.0] 

### Added
- `.art` version 2: report and page bands, dictionary, shapes, barcodes, repeaters and richer text; version 1 files remain readable.
- `AReport.Core`: serialization, validation, template and aggregate binding, paginated layout, Stimulsoft import with conversion messages, and a dependency-free PDF writer with TrueType-outline font embedding and text shaping.
- `ReportExporter`, a compatibility adapter for the old `PdfExporter` call shape.
- `AReport.Blazor`: `AddAReport()`, `IReportBrowser` (download / blob URL), `<ReportViewer>`.
- WPF designer and platform-independent view-models: canvas and section editing, dictionary and import dialogs, text formatting, undo/redo and PDF preview.
- Core, designer view-model and Blazor registration test suites; design-system rules enforced by tests.
- Designer redesign: command bar with icons and labels, an **Add** palette grouped into Basics, Data and codes, and Shapes, and a tabbed side panel (Properties, Sections, Data).
- Stimulsoft import: every page is converted to its own design (the designer opens page 1 and offers to save the other pages as separate `.art` files), data-band sorting and group bands that group by a plain field (header, footer, sort direction, group totals) are converted while groups by an expression and group options such as `KeepGroupTogether` are reported as unsupported, and EAN-13, EAN-8, UPC-A, Code 39 and ITF barcodes are mapped to native symbologies instead of being approximated as Code 128.
- Layout: `sortBy` on tables and repeaters, and `groups` on repeaters (nested group headers and footers, group-scoped totals, headers kept with their first row).
- Barcodes: Code 39, EAN-13, EAN-8, UPC-A and Interleaved 2 of 5 (ITF), with check digits added or verified; one shared `BarcodeEncoder` for the PDF layout and the designer canvas.
- Images: GIF (first frame) and BMP (uncompressed) are decoded and drawn in the PDF.
- Designer **Checks** tab: after each change the real PDF layout runs on the sample data and lists where the PDF will differ from the canvas (clipped text, replaced fonts, missing images and data, barcodes that cannot be encoded); the affected elements are flagged on the page. Font substitution warnings now repeat on every layout instead of only the first.
- Designer **update check**: on start-up it asks GitHub for the latest release and, if newer, shows a banner with Download (installer), What's new, Later and Skip this version. It is silent offline, can be turned off in Help, and Help has a manual "Check for updates".
- Designer **Import** menu in the top bar: Stimulsoft (.mrt) is connected to the existing converter; FastReport is listed as "coming soon".
- Designer teaching aids: welcome card on an empty report, a hint line that follows the selection, tooltips, and a help guide on `F1`.
- Designer light and dark themes: **Auto** follows the Windows setting live, **Light** and **Dark** override it; the choice is remembered. The report page stays white.
- New app icon (`assets/icon.png`, `assets/icon.ico` with 16–256 px images) and an in-app vector logo.
- Complete `DESIGN.md` (tokens for both themes with computed contrast, layout, components, teaching rules, R1–R20) with tests for theme parity, contrast, resource references and icon files.
