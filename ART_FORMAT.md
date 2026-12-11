# `.art` format reference

This is a guide to the implemented JSON model, not a separate formal JSON Schema. The authoritative definitions are `src/AReport.Core/Model/`, `Serialization/ArtSerializer.cs`, `Services/DesignValidator.cs` and their tests. See `samples/reports/invoice.art` for a complete report.

## File and version

Files are UTF-8 JSON (without a byte order mark) with camel-case properties. Text is written as it is, so Persian, Arabic and other scripts stay readable in the file; only quotes, backslashes and control characters are escaped, as JSON requires. Files written by earlier versions, which escaped every non-ASCII character as `\uXXXX`, are still read and become readable the next time they are saved. `format` identifies `art` and `schemaVersion` is currently `2`; version 1 is readable, version 2 added bands, dictionary, shapes, barcodes, repeaters and richer text. Saving stamps `art` and the current version on the supplied model. Versions below 1 or above the current version and other format identifiers are rejected. Deserialization uses model defaults for omitted fields, accepts case-insensitive property names, comments and trailing commas. `type` is the polymorphic discriminator for elements. Property defaults and serialization omission rules are defined in the model, not this guide.

```json
{
  "format": "art",
  "schemaVersion": 2,
  "name": "Example",
  "page": { "widthMm": 210, "heightMm": 297, "marginLeftMm": 10, "marginTopMm": 10, "marginRightMm": 10, "marginBottomMm": 10 },
  "dictionary": { "variables": [], "dataSources": [], "images": [] },
  "elements": [
    { "type": "text", "id": "title", "x": 10, "y": 20, "width": 100, "height": 8, "text": "Hello {Name}" }
  ]
}
```

Geometry uses millimetres; font sizes are points and `rotation` is degrees. Body `x`/`y` start at the page top-left; page/report band elements are relative to the band's top-left at the left margin; repeater section elements are relative to the repeater's left edge and section top. A line ends at `(x + width, y + height)`.

## Top-level properties and sections

| Property | Meaning |
|---|---|
| `format`, `schemaVersion`, `name` | Format marker, version and report title. |
| `page` | `widthMm`, `heightMm`, and the four `margin...Mm` values. Default is A4 portrait with 10 mm margins. |
| `dictionary` | Declared variables, data sources/fields and images. |
| `pageHeader`, `pageFooter` | Optional bands repeated at the top/bottom of each page. |
| `reportHeader`, `reportFooter` | Optional bands printed once, after the page header and after the report content respectively. |
| `elements` | Body elements in model drawing order; tables and repeaters flow over pages. |

A band has `heightMm` and `elements`. The designer places its report-footer preview near the bottom, but at runtime the report footer follows content. Page bands reserve room in the printable area. Tables and repeaters are permitted in the body, not nested in bands or repeater sections.

### Dictionary

`variables` entries have `name`, `type` (`Text`, `Number`, `Date`, `Boolean`), optional string `defaultValue` and `description`. `dataSources` entries have `name`, optional `description`, and `fields` with `name` and `type`. `images` entries have `name` and base64 PNG/JPEG `base64`. Missing runtime variables with defaults are added to a copy of the input; defaults for Number, Date and Boolean are parsed using invariant culture when possible, otherwise kept as text. Named images can also be supplied in the dictionary. Runtime values take precedence. The dictionary describes data and assists previews; it is not a database connection.

## Element properties

Common properties are `type`, `id`, `name`, `x`, `y`, `width`, `height`, `repeatOnEveryPage` and `growToHeight`. The latter stretches eligible elements to a growing repeater section. `repeatOnEveryPage` applies to ordinary body elements; tables and repeaters have their own pagination. Distinct nonempty IDs are checked across the design. Enum values below are serialized as strings.

| `type` | Additional properties |
|---|---|
| `text` | `text`, `fontFamily`, `fontSize`, `bold`, `italic`, `color`, `horizontalAlignment` (`Left`, `Center`, `Right`), `verticalAlignment` (`Top`, `Middle`, `Bottom`), `wordWrap`, `direction` (`Auto`, `LeftToRight`, `RightToLeft`), `digits` (`Latin`, `Persian`, `Arabic`), `fillColor`, `borders`, `borderColor`, `borderWidthMm`, `paddingMm`, `rotation`, `canGrow`. `canGrow` can increase a repeater row's height. `borders` is a flags enum (`None`, `Left`, `Top`, `Right`, `Bottom`, `All`). |
| `rectangle` | `fillColor`, `strokeColor`, `strokeWidthMm`; nullable colors represent no fill/stroke. |
| `line` | `strokeColor`, `strokeWidthMm`. |
| `shape` | `shape`, `fillColor`, `strokeColor`, `strokeWidthMm`, `cornerRadiusMm`. Shape values: `Rectangle`, `RoundedRectangle`, `Ellipse`, `Triangle`, `RightTriangle`, `Diamond`, `Pentagon`, `Hexagon`, `Star`, `ArrowRight`, `ArrowLeft`, `ArrowUp`, `ArrowDown`. |
| `image` | `imageKey`, `embeddedImageBase64`, `fit` (`Contain`, `Stretch`). A registered runtime image is preferred; embedded data is a fallback. Supported encodings are PNG, JPEG, GIF (first frame) and BMP, in the forms listed in [STATUS.md](STATUS.md#known-limitations-and-validation-still-needed). |
| `barcode` | `symbology` (`QrCode`, `DataMatrix`, `Code128`, `Code39`, `Ean13`, `Ean8`, `UpcA`, `Itf`), `content` template, `errorCorrection` (`Low`, `Medium`, `Quartile`, `High` for QR), `showText` (linear symbologies: the encoded text is printed under the bars), `foreColor`, `backColor`, `quietZoneModules`. |
| `table` | `dataSource`, `columns`, `headerHeightMm`, `rowHeightMm`, `fontFamily`, `fontSize`, `headerFillColor`, `headerTextColor`, `textColor`, `gridColor`, `zebraColor`, optional `sortBy`. Each column has `header`, `binding`, `weight`, `alignment`, optional `format` and optional `footer` template. `binding` of `#` gives the row number; weights set relative widths. |
| `repeater` | `dataSource`, `header`, `row`, optional `footer`, `repeatHeaderOnEveryPage`, `zebraColor`, optional `sortBy` and `groups`. These sections are bands; rows repeat for data, header may repeat on subsequent pages, footer appears after the rows. The model `height` is a designer extent, not the runtime height. |

### Barcodes

| `symbology` | Content | Notes |
|---|---|---|
| `QrCode`, `DataMatrix` | Any text | Square symbols; `quietZoneModules` of 1 is usual. |
| `Code128` | ASCII text | |
| `Code39` | `0-9 A-Z - . space $ / + %` (lower case is folded to upper case) | The `*` start/stop characters are added; they cannot be typed. |
| `Ean13`, `Ean8`, `UpcA` | 12, 7 or 11 digits (check digit added) or 13, 8 or 12 digits (check digit verified) | A wrong check digit is a warning and nothing is drawn. UPC-A has the same bars as EAN-13 with a leading zero. A quiet zone of 9 modules is typical. |
| `Itf` | Digits in pairs; an odd count gets a leading 0 | 13 digits are read as ITF-14 and the GS1 check digit is added. |

For linear symbologies the encoded text (with its check digit) is printed under the bars when `showText` is true.

### Sorting and groups

`sortBy` (on `table` and `repeater`) is a list of `{ "field": "Amount", "descending": true }`. Rows are ordered by the first field, ties by the next, and equal rows keep the order they were supplied in. Numbers sort as numbers, dates chronologically, text with the report culture, and empty values first. `field` may start with the data source name (`Items.Amount`). The supplied data is never changed.

`groups` (on `repeater`) is a list of group levels, outermost first. Each has `name`, `field`, `sort` (`Ascending`, `Descending`, or `None` when the data already arrives grouped: a new group then starts whenever the value changes), a `header` band and an optional `footer` band. Rows are ordered by the group fields (except `None`) and then by `sortBy`. Before the first row of a group its header is printed, after the last row its footer, closing the innermost group first. In a group header the row bindings read the group's first row, in a footer its last row. `Sum`, `Avg`, `Min`, `Max` and `Count()` over the data source inside a group band cover that group only. A group header is kept together with its first row on the same page. Neither `sortBy` nor `groups` is written to the file unless used.

## Templates and binding

Use `{Name}`, `{Customer.Name}`, `{Amount:N2}` or `{Now:yyyy-MM-dd}`; `{{` and `}}` escape literal braces. Resolution is case-insensitive for names. Inside a repeater row, `{.Field}` explicitly addresses that row; `{Source.Field}` for its source and `{Field}` also resolve against the row before variables. For other tokens the engine checks aggregates, built-ins (`PageNumber`, `PageCount`, `TotalPageCount`, `Now`, and `Line` when in a row), current row, variables, then a field from the first row of a named data source. `.Field` is specifically row-only. Page numbers and `Line` are 1-based.

### Reserved names

In `.art` templates, `PageNumber`, `PageCount`, `TotalPageCount`, `Now`, and `Line` are built-in names (case-insensitive). Built-ins take precedence over variables; `Line` is built-in only inside a row. Avoid using these names for variables. `Sum`, `Avg`, `Min`, `Max`, and `Count` are aggregate function names when followed by arguments in parentheses.

During Stimulsoft import, these exact-case expressions have special meanings even if a source variable has the same name: `PageNumber`, `TotalPageCount`, `PageCount`, `Line`, `Date`, `Today`, `DateTimeString`, `Now`, `DateTime.Now`, `TimeString`, `Time`, and `PageNofM`. The importer maps `Date` and `Today` to `{Now:d}`; `DateTimeString`, `Now`, and `DateTime.Now` to `{Now:g}`; `TimeString` and `Time` to `{Now:t}`; and `PageNofM` to `{PageNumber}/{PageCount}`. `DateString` is **not** reserved: it stays `{DateString}` and can be supplied as a variable. For a current date, use `{Now:d}` in the `.art` design. Existing `.art` files are not changed by re-import behavior.

During FastReport import, `[Page#]` and `[Page]` become `{PageNumber}`, `[TotalPages#]` and `[TotalPages]` become `{PageCount}`, `[Date]` becomes `{Now:d}`, `[Time]` becomes `{Now:t}`, `[Row#]` and `[Line#]` become `{Line}`, `[PageN]` becomes the text `Page {PageNumber}` and `[PageNofM]` becomes `Page {PageNumber} of {PageCount}`. A `Total` of the report dictionary becomes `Sum`, `Avg`, `Min`, `Max` or `Count` over its data source.

Aggregates are `Sum`, `Avg`, `Min`, `Max` on a numeric `Source.Field`, and `Count(Source)`; `Count()` uses the current row source. For Stimulsoft-style multiple arguments, the last argument is used. Non-convertible numeric cells are ignored; an aggregate with no numeric values returns zero. Format strings use `ReportOptions.Culture` (invariant by default). Unresolved tokens produce an empty string and warning, or `ReportBindingException` when `StrictBindings` is true. These expressions are not a general-purpose expression language.

`ReportData` accepts variables, enumerable/data-table/data-view/single-object sources and registered image bytes or files. Names are case-insensitive. `ReportData.FromJson` accepts `variables` and `dataSources` for sample input; the designer can also generate sample data.

## Validation and errors

`ArtSerializer` checks JSON, format and version. `DesignValidator` additionally checks, among other things, page sizes and margins, duplicate identifiers and dictionary names, element dimensions, text sizes, required image/barcode content, table columns and repeater dimensions. Invalid designs generate `ReportDesignException.Issues`; missing files produce `ReportNotFoundException`. Warnings in `ReportResult.Warnings` are nonfatal and must be reviewed. Validation is not a promise of visual correctness, supported glyph coverage or barcode scanability. Consult [STATUS.md](STATUS.md#known-limitations-and-validation-still-needed) for current exclusions.
