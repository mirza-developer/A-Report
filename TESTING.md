# Testing, validation and handoff

The commands below describe how to run checks, not a claim that they passed in your environment. The last reported local results and outstanding checks are recorded in [STATUS.md](STATUS.md). Use `global.json` for SDK selection; `dotnet --version` shows the selected SDK. The full solution contains WPF and its normal build/test workflow requires Windows.

## Automated checks

From the repository root on Windows:

```powershell
dotnet restore A-Report.slnx
dotnet build A-Report.slnx -c Release --no-restore
dotnet test A-Report.slnx -c Release --no-build
```

For a focused change, run the relevant test project, for example:

```powershell
dotnet test tests\AReport.Core.Tests\AReport.Core.Tests.csproj -c Release
dotnet test tests\AReport.Designer.Tests\AReport.Designer.Tests.csproj -c Release
dotnet test tests\AReport.Blazor.Tests\AReport.Blazor.Tests.csproj -c Release
```

Use `--filter` with the relevant fully qualified test name when narrowing further. Core tests cover model and serialization, binding, layout, PDF structure, imaging, fonts, barcodes, import and service behavior. Designer tests exercise view-models using a fake shell, not the WPF window; Blazor tests cover service registration and viewer prerendering, updates and disposal using fake browser interop, not a real browser or circuit. Design-system tests check token rules R1 and R2 and selected shortcut and automation-name bindings; they do not prove full design or accessibility compliance. Font tests that depend on installed fonts are environment-dependent; a passing run alone does not establish glyph coverage on another machine.

CI (`.github/workflows/ci.yml`) runs restore, full Release build and tests with coverage on `windows-latest`, uploads a coverage artifact, and runs Core and Designer tests separately on `ubuntu-latest`. To reproduce the portable checks on Linux:

```sh
dotnet test tests/AReport.Core.Tests -c Release
dotnet test tests/AReport.Designer.Tests -c Release
```

CI and the release workflow pack Core and Blazor and run `.github\scripts\test-blazor-package.ps1` against those artifacts. The check restores a separate Blazor consumer from an isolated local package cache, compiles its `ReportViewer` markup, and verifies that the published app prerenders the viewer with a report and serves the JavaScript asset over HTTP. It does not test browser interaction. For a manual browser check, run the package consumer as an interactive Server app, wait for the viewer iframe, click its open-in-new-tab link, and click the circuit-check button before and after; the circuit count should remain one. The smoke report contains placeholder bytes, not a valid PDF, so this check does not verify PDF rendering or authentication.

The release workflow runs on pushes to `master`, pushes packages to nuget.org using trusted publishing, publishes a Windows designer archive and creates a GitHub release. **Do not push to `master` merely to test CI**; publishing requires explicit authorization and its configured secret.

## Interactive Windows designer smoke test

This checklist is an outstanding manual validation until someone records actual results. Run on a Windows machine with the selected .NET SDK, appropriate fonts and a PDF viewer:

```powershell
dotnet run --project src\AReport.Designer\AReport.Designer.csproj -c Release
```

1. Open a copy of `samples\reports\invoice.art`; confirm the canvas, bands, data band, shapes and literal/placeholder barcodes are understandable. Inspect both normal and compact widths, including the minimum documented in [DESIGN.md](DESIGN.md); check for clipping, tooltips, focus and keyboard access.
2. Select body and each section; add and edit elements, move and resize them, and confirm section-relative positions persist after save and reopen. Change data-band header/row heights and add/remove its footer; exercise undo and redo for each meaningful edit.
3. Exercise the format bar, colors, dictionary editor and placeholder insertion. Save, reopen and check values. Test cancellation and an invalid input; verify the UI reports errors rather than implying success.
4. Open the Checks tab: with representative sample data it should list only real differences (clipped text, replaced fonts, missing images); fix one and watch its flag disappear. Preview a PDF with representative sample data; inspect pagination, fonts, images, barcodes and warnings. Compare the PDF rather than assuming the WPF canvas is pixel-identical.
5. Import an authorized `.mrt` file; inspect and record every import message, save the resulting `.art`, reopen and preview it. Ensure the import dialog does not imply warning-free means identical. For a report with several pages, check that page 1 opens, that the question about saving the other pages names the right files, and that each saved `-pageN.art` opens with its own page size; also answer No once and confirm the import report says the other pages were not saved. For a report with a data-band sort or group bands, compare the order of rows and the group totals with the original; groups by an expression and group options should appear in the import report.

Record OS/SDK, app revision and worktree state, window sizes, inputs, steps, expected and actual results, warnings and any defects. Do not put sensitive reports or customer data in a public issue or repository.

## Stimulsoft, FastReport and font verification

If the external 26-report corpus and a licensed reference renderer become available, obtain permission for files and inputs. Import each report, record conversion warnings and failures, generate PDFs with matching data and fonts, then compare representative pages, pagination, text, images and barcode scanability against the reference. A warning-free import is not proof of equivalence. Do the same for FastReport (the test suite already imports one real report from `tests/AReport.Core.Tests/Fixtures`; add more real `.frx` and `.mrt` files there as they come in): import real `.frx` reports (check that page 1 opens and the other pages are offered as separate files), compare the exported PDFs with the FastReport output for the same data, and check groups, sorting, totals, barcodes and any text rotation direction against the original. Record renderer/version, font inventory, input and results; do not claim that comparison was performed until it was.

For deployment fonts, test actual target operating systems, installed font faces and required scripts, including combining marks. Capture missing glyph/fallback warnings and inspect generated PDFs. CFF/CFF2 and mark positioning are currently unsupported; see [STATUS.md](STATUS.md). Availability on the last Windows test host is not evidence for a server or another OS.

## Troubleshooting and handoff

- SDK selection failure: install a suitable .NET 9 SDK consistent with `global.json`, then check `dotnet --version`.
- WPF build on a non-Windows host: use the portable test commands above or run the full solution on Windows; cross-target compilation is not an interactive WPF test.
- `ReportNotFoundException`: verify `ReportsDirectory`, report name and `.art` file. `FileSystemDesignSource` rejects paths outside its configured root.
- `ArtFormatException` or `ReportDesignException`: check format/version and the individual validation issues; see [ART_FORMAT.md](ART_FORMAT.md).
- Missing text/images or unexpected PDF: inspect `ReportResult.Warnings`, data names, configured fonts, supported image formats and the generated PDF. `StrictBindings` turns unresolved placeholders into exceptions.
- Remote CI failure: inspect the specific workflow job logs and artifacts; a local pass does not prove remote CI passed.

For an agent handoff, provide the repository at the intended revision **and its uncommitted changes**, the requested outcome, relevant environment and authorized sample data, commands actually run, their results, and remaining unknowns. Read [AGENTS.md](AGENTS.md), [ARCHITECTURE.md](ARCHITECTURE.md), [ART_FORMAT.md](ART_FORMAT.md), [DESIGN.md](DESIGN.md), and [STATUS.md](STATUS.md), then inspect the affected source and tests. Do not share secrets or sensitive report data without permission.
