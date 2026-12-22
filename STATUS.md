# Round 2 implementation and verification status

This is a record of the last reported local verification, not a live CI result or a guarantee about later changes. For reproducible checks and a manual smoke-test checklist, see [TESTING.md](TESTING.md).

## Implemented and verified

| Area | Result |
|---|---|
| Windows/.NET baseline | Built the full solution on Windows with .NET SDK 9.0.321 (the repository pins 9.0.200 with feature roll-forward). The WPF project compiles. |
| Automated tests | Real xUnit `dotnet test A-Report.slnx -c Release --no-build` passed: Core 521, Designer 103, Blazor 6. |
| Designer sections | Page/report bands are drawn on the canvas and can be enabled, sized and activated in the Sections panel. The report body can be explicitly reselected. |
| Data bands | Canvas draws the data-band boundary and header/row/footer cells. Users can edit each section, set its height, and add/remove a footer. Element drag and resize use page coordinates while preserving section-relative model coordinates. |
| Design tools | Toolbox exposes text, line, image, table, data band, all modeled shapes, QR, Data Matrix, Code 128, Code 39, EAN-13, EAN-8, UPC-A and ITF. Canvas previews shapes and literal barcodes; unresolved barcode templates are shown as labeled placeholders. |
| Text and colors | Format bar exposes font family, size, bold, italic, alignment and RTL. Properties include editable colors and palette choices. Installed Windows fonts populate the family picker. |
| Dictionary/import UI | Dictionary, Stimulsoft and FastReport import commands are reachable from the top bar Import menu and the Data tab. Dictionary placeholders can be inserted into text/barcode selections. Import messages no longer promise visual equivalence. |
| Import diagnostics | Added explicit warnings for duplicate singleton bands, conditional formatting on bands/components, unsupported underline/strikeout, and orphan footers that cannot be represented. Warnings also cover pages that are not open in the designer (importing a multi-page report), groups by an expression and unsupported group options, unreadable sort definitions, master-detail relations, unsupported components/images and approximated barcode symbologies. |
| Windows font check | On this Windows host, tests discovered Tahoma and Microsoft YaHei, checked representative glyph coverage and verified their TrueType outlines can be subsetted. |
| Documentation | Updated `README.md`, `DESIGN.md` and this status file to reflect implemented features and known limits. |

The baseline uncovered a parallel-test race: `PropertyRow` shared a mutable `NullabilityInfoContext`. It now creates the context per property row; the formerly failing designer test and the complete suite pass.

A later Blazor viewer change was checked on Windows with .NET SDK 9.0.321: all 11 Blazor tests passed, and a headless Chrome package-consumer check observed one circuit while loading the preview, opening its blob URL in a new tab and handling two host events. This smoke app uses placeholder PDF bytes and no authentication; it does not verify PDF display or authenticated host behavior.

## Stimulsoft compatibility boundaries

The importer supports a defined subset; “no warnings” means only that the importer did not identify a known unsupported item. It does **not** establish visual equivalence. Review and preview every imported report before production use.

| Feature | Current behavior |
|---|---|
| Report pages; page/report headers and footers; data-band header, row and footer | Every page is converted to its own design (a design holds one page). The designer opens page 1 and offers to save the other pages as separate `.art` files next to the `.mrt` file, never overwriting existing files; declining leaves them unsaved and says so in the import report. Extra singleton bands are skipped with a warning. |
| Text, common expressions, supported primitives/shapes, images and supported barcode types | Converted where representable. Expressions that cannot be converted are retained literally and warned about. `DateString` is preserved as a variable placeholder whether or not it is declared; other reserved importer expressions retain their built-in mappings. Reports previously relying on `DateString` as the current date must use `{Now:d}` in the imported design. See [reserved names](ART_FORMAT.md#reserved-names). |
| Data-band sorting; group header/footer bands grouping by a plain field | Converted: sort keys, group levels (nested too), group sort direction and group-scoped totals. Not converted, and reported: groups defined by an expression (the group and its footer are skipped), group options such as `KeepGroupTogether` and page breaks (ignored), and sort definitions that cannot be read. |
| Charts, master-detail relations, conditional formatting | Unsupported; the importer reports these losses. |
| Unsupported image encodings | Image is skipped and the reader's warning is shown. PNG, JPEG, GIF (first frame) and BMP are supported in the renderer's documented forms below. |
| Barcode types other than Code 128, Code 39, EAN-13, EAN-8, UPC-A, ITF, QR and Data Matrix | Approximated as Code 128 with a warning; verify that the result encodes the intended data and that the symbology is acceptable. |
| Underline and strikeout font styles | Omitted with warnings. |

## FastReport compatibility boundaries

The FastReport importer (`.frx`, also gzip-compressed files) supports a defined subset, exactly like the Stimulsoft importer: “no warnings” means only that the importer did not identify a known unsupported item. It does **not** establish visual equivalence. Review and preview every imported report before production use.

| Feature | Current behavior |
|---|---|
| Report pages | Every `ReportPage` is converted to its own design (a design holds one page). The designer opens page 1 and offers to save the other pages as separate `.art` files next to the `.frx` file, never overwriting existing files. Dialog forms are not imported (noted in the import report). Inherited reports (`<inherited>`) are rejected with an explanation; import the base report instead. |
| Bands | Report title, page header/footer and report summary map to the matching `.art` bands. Data bands become data bands (their nested data header/footer and column header/footer bands become the header and footer; a child band becomes part of the row). A band fill becomes a rectangle behind its objects. A data band without a data source (FastReport applications often set it in code) repeats over the source its fields refer to, for example `[Table.Size]` gives a `Table` source, which is added to the dictionary (its description says it was inferred) without a message, while fields of several sources are reported; a band that shows no fields prints once, so its objects are placed on the page once. Overlay bands, several columns, watermarks and mirrored margins are reported as unsupported. |
| Data and totals | Data sources (with aliases and nested columns) and parameters become dictionary entries. `Total` objects with Sum, Avg, Min, Max or Count become aggregate placeholders (scoped to the group inside a group band); other totals are kept as text and warned about. Data connections, queries, relations and report scripts that contain code are not imported and are reported; the empty script skeleton that FastReport writes into every report is not reported. |
| Sorting and groups | Data-band sorting and group header/footer bands that group by a plain field are converted (including nested groups and the group sort order). Not converted, and reported: groups by an expression (the group and its footer are skipped), group options such as `KeepTogether`, `StartNewPage` and `RepeatOnEveryPage` (ignored), sorts by an expression, and data-band filters. |
| Text and expressions | Text, fonts, colors (including .NET color names), alignment, borders, padding, rotation, RTL and number/date formats are converted. `[Field]`, `[Page#]`, `[TotalPages#]`, `[Date]`, `[Time]`, `[Row#]`, `[PageN]`, `[PageNofM]`, parameters and totals become placeholders. Any other expression (calls, operators, nested brackets) is kept as text and warned about; fields read through a data relation are reported. Styles are applied where an object does not set a value; `EvenStyle` fill becomes the zebra color. |
| Pictures, lines, shapes, barcodes | Embedded pictures (PNG, JPEG, GIF, BMP) are kept; pictures bound to a column or loaded from a location are skipped with a warning. Lines are converted when they are horizontal, vertical or run down to the right; lines that run up to the right are skipped and reported. Rectangle, rounded rectangle, ellipse, triangle and diamond shapes are converted. QR, Data Matrix, Code 128, Code 39, EAN-13, EAN-8, UPC-A and ITF barcodes are converted; other types are approximated as Code 128 and warned about. |
| Not converted, and reported | Conditional formatting (Highlight), HTML-formatted text, hyperlinks, underline/strikeout, check boxes, polygons, tables, matrices, charts, rich text, sub-reports and other object types, rotated pictures and barcodes, and line caps. |

## Known limitations and validation still needed

* CFF/CFF2 OpenType fonts are not embedded. Only TrueType `glyf` outlines are supported; a `.ttc` face is usable only if it has those outlines. Unsupported faces are skipped during font discovery and fallback is used where available.
* Underline/strikeout and OpenType mark positioning are not implemented. Complex-script results may differ where combining marks require positioning. Validate target scripts and installed fonts on the deployment OS; missing glyphs use fallback fonts or produce a warning.
* Images supported by the renderer are PNG (8-bit, non-interlaced), JPEG (grayscale/RGB), GIF (first frame; transparent pixels become white) and BMP (uncompressed, 1 to 32 bits per pixel). CMYK JPEG, 16-bit or interlaced PNG, RLE-compressed BMP and other formats such as WebP or TIFF are rejected with a warning.
* The WPF canvas is a design preview, not a pixel-identical PDF renderer. The Checks tab runs the real PDF layout on sample data and flags issues such as clipped text, replaced fonts, missing images and data, or barcodes that cannot be encoded. Letter shapes and spacing can still differ; preview the PDF (F5) when layout fidelity matters. Supported imported group headers and footers are retained for PDF output but are not displayed or editable on the canvas.
* The repository does not contain the referenced 26-report `.mrt` corpus, so those reports were not rerun here. The real Stimulsoft renderer was also unavailable; visual comparison against it remains unverified.
* The newest designer changes (light/dark themes, new icon, Import menu with its Stimulsoft and FastReport commands, update banner, Checks tab and flags, new barcode tiles) were written and unit-tested without a Windows build: the Core and view-model code was compiled and its tests were run, but the WPF project (XAML and code-behind) was not compiled in the authoring environment. Build it on Windows first and review its XAML for compile errors.
* The Stimulsoft importer is regression-tested against one real report written by a Stimulsoft user (`Fixtures/ExitAction-Detail_6_Main.mrt`, see `StimulsoftRealWorldTests`): it must import with no messages, keep its Persian right-to-left text, pictures, variables and business-object source, paginate with the large footer form printed once after the last row, and render. The report itself uses two variables that its dictionary never declares; the designer's Checks tab flags them, as it should. Output was not compared with the real Stimulsoft renderer.
* The FastReport importer is regression-tested against one real report written by a FastReport user (`Fixtures/RepRegisterTab2.frx`, see `FastReportRealWorldTests`): it must import with no messages, repeat its data band over the `Table` source, keep its Persian right-to-left text and logo, paginate and render. It was also run on the 24 demo reports taken from the FastReport open-source repository (`Demos/Reports`): every one imports and lays out to a PDF without errors, except one inherited report, which is rejected with an explanation. The output was not compared with the real FastReport renderer, so visual equivalence is unverified. Importer behavior that depends on details of the `.frx` format not visible in those demos (for example the direction of text rotation, and other object types) is reported or approximated, not proven.
* The WPF app and dialogs were compiled earlier, but an interactive visual/usability check at the documented window breakpoints remains outstanding.
* The GitHub CI/release workflows were not triggered from this workspace. The Windows solution tests above include Blazor tests, but do not validate the remote workflow environment.

## Suggested next steps

1. Run the designer smoke test in [TESTING.md](TESTING.md#interactive-windows-designer-smoke-test) and fix any confirmed usability or layout defects.
2. With permission and appropriate data handling, obtain the report corpus and representative inputs; import and compare exported PDFs with Stimulsoft, recording warnings and visual differences.
3. Verify CI on a pull request or push and inspect its artifacts. Treat the tag-triggered release workflow as a publishing operation, not a harmless test.
4. Decide whether the listed font and import exclusions are acceptable or need separately scoped implementations and regression tests.
