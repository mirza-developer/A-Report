# A-Report Designer — Design System

The rules for the look, layout and behaviour of **AReport.Designer**, the Windows (WPF) app that creates `.art` report files.
Everything in `src/AReport.Designer` must follow this document. Rules are numbered (**R1…R22**) so reviews can cite them.
`DesignSystemTests` checks R1, R2, R9, R16, R17 and R19 automatically on every build.

## 1. Principles

| Principle | What it means in the designer |
|---|---|
| **Clear** | One obvious next step. Every command has a word next to its icon. Nothing important is hidden in a menu. |
| **Taught in context** | The app explains itself where the person is looking: a welcome card on an empty report, a hint line that follows the selection, tooltips, and a help guide on `F1`. Nobody should need a manual (section 7). |
| **Calm** | Neutral chrome so the report page is the most colourful thing on screen. One accent colour, used for action and selection only. |
| **Precise** | Millimetres everywhere, a 1 mm snap grid, numeric properties for every element, no "approximately". |
| **Responsive** | The window can be 720 px or 2560 px wide; labels disappear before panels clip (section 9). |
| **Accessible** | Keyboard-complete, visible focus, contrast that passes WCAG AA in **both** themes, names for screen readers. |
| **At home in Windows** | Light or dark follows the machine by default, and one button overrides it (section 3). |

## 2. Tokens

Tokens are the **only** place values are defined (R1). Theme-independent tokens live in `Themes/Tokens.xaml`; colours and their brushes live in `Themes/Colors.Light.xaml` and `Themes/Colors.Dark.xaml`, which define exactly the same keys (R16). Views reference tokens with `{DynamicResource Key}`; code reads them with `FindResource`.

### 2.1 Colour

Every colour token has a matching brush named `Brush.<name>` (for example `Brush.Primary`) in the same file. Contrast is computed from the exact values below (light / dark).

| Token | Light | Dark | Use | Contrast (light / dark) |
|---|---|---|---|---|
| `Color.Primary` | `#1F3A5F` | `#5B8DEF` | Primary buttons, selected-state accents | 11.5 : 1 / 5.8 : 1 |
| `Color.PrimaryHover` | `#274B7A` | `#7AA2F3` | Hover of primary | 8.8 : 1 / 7.4 : 1 |
| `Color.PrimaryPressed` | `#17304F` | `#6A98F0` | Pressed of primary | 13.4 : 1 / 6.6 : 1 |
| `Color.Accent` | `#E05A47` | `#F0705E` | Brand accent: logo header band, hint-bar bulb, "unsaved" dot only | — / — |
| `Color.Selection` | `#2563EB` | `#60A5FA` | Selected element outline, handles, focus ring, active tab underline | 4.2 : 1 / 7.1 : 1 |
| `Color.Background` | `#F3F4F6` | `#1F2329` | App chrome: command bar, panels, status bar | — / — |
| `Color.Surface` | `#FFFFFF` | `#2A2F37` | Inputs, cards, tiles | — / — |
| `Color.Canvas` | `#E5E7EB` | `#14171B` | Workspace behind the page, hover fill | — / — |
| `Color.Border` | `#D1D5DB` | `#3A414B` | Dividers (decorative) | — / — |
| `Color.BorderStrong` | `#8A94A3` | `#7C8796` | Outline of inputs and buttons | 3.1 : 1 / 3.7 : 1 |
| `Color.TextPrimary` | `#111827` | `#E8EAED` | Body text | 17.7 : 1 / 11.2 : 1 |
| `Color.TextSecondary` | `#4B5563` | `#B4BAC4` | Labels, hints | 7.6 : 1 / 6.9 : 1 |
| `Color.TextDisabled` | `#9CA3AF` | `#6B7380` | Disabled text only (exempt from contrast rules) | — / — |
| `Color.TextOnPrimary` | `#FFFFFF` | `#0B1220` | Text and icons on primary | 11.5 : 1 / 5.8 : 1 |
| `Color.Danger` | `#B91C1C` | `#F87171` | Errors, destructive actions | 6.5 : 1 / 4.9 : 1 |
| `Color.Success` | `#15803D` | `#4ADE80` | Confirmation | 5.0 : 1 / 7.7 : 1 |
| `Color.Warning` | `#B45309` | `#FBBF24` | Warnings, unsaved changes | 5.0 : 1 / 8.1 : 1 |
| `Color.Guide` | `#93C5FD` | `#93C5FD` | Page-margin guides drawn on the page | — / — |

Contrast column: the pair that matters for that token (text on its usual surface, outline on `Color.Surface`, selection on `Color.Canvas`).

### 2.2 Page and brand colours

The report page does not change with the theme. Anything drawn **on the page** uses a `Page*` token, never `Color.Surface` or `Color.TextPrimary` (R18).

| Token | Light | Dark | Use |
|---|---|---|---|
| `Color.Page` | `#FFFFFF` | `#FFFFFF` | The report page and barcode backgrounds. White in both themes: it is what will print. |
| `Color.PageText` | `#111827` | `#111827` | Default text and line colour on the page |
| `Color.PageTextSecondary` | `#4B5563` | `#4B5563` | Placeholders and band captions drawn on the page |
| `Color.PageMuted` | `#F3F4F6` | `#F3F4F6` | Fill of band outlines and placeholders on the page |
| `Color.PageBorder` | `#8A94A3` | `#8A94A3` | Page and table outlines |
| `Color.PageFlag` | `#B91C1C` | `#B91C1C` | Dashed outline and "!" badge of an element the Checks list reports (stays dark red on the white page in both themes) |
| `Color.PageShadow` | `#C4C9D1` | `#0A0C0F` | Page drop shadow, and the shadow of the slide-over panel |
| `Color.LogoTile` | `#1F3A5F` | `#1F3A5F` | Navy tile of the logo |
| `Color.LogoPage` | `#FFFFFF` | `#FFFFFF` | White sheet in the logo |
| `Color.LogoFold` | `#C7D2E3` | `#C7D2E3` | Folded corner of the sheet |
| `Color.LogoInk` | `#7C8FAD` | `#7C8FAD` | Text lines on the sheet |

### 2.3 Typography

Font: **Segoe UI Variable** with fallback **Segoe UI** (`Font.Family`). Sizes are device-independent pixels.

| Token | Size | Weight | Use |
|---|---|---|---|
| `Font.Size.Caption` | 12 | Regular | Status bar, hints, section labels (SemiBold) |
| `Font.Size.Body` | 13 | Regular | Everything by default |
| `Font.Size.Subtitle` | 15 | SemiBold | Panel headings, app name |
| `Font.Size.Title` | 20 | SemiBold | Dialog and welcome-card titles |

### 2.4 Spacing, size and shape

Spacing follows a **4 px grid** (R3): only these values appear in margins and padding.

| Token | Value |
|---|---|
| `Space.1` / `Space.2` / `Space.3` / `Space.4` / `Space.6` / `Space.8` | 4 / 8 / 12 / 16 / 24 / 32 |
| `Inset.1` … `Inset.8` | Uniform `Thickness` equal to the matching space step (for `Margin`/`Padding`) |
| `Inset.H2` / `Inset.H3` | Horizontal-only padding of 8 / 12 (inputs, buttons) |
| `Inset.Label` / `Inset.LabelTop` / `Inset.Right2` | 4 px left of a button label / 4 px above a tile label / 8 px right of a field |
| `Size.Control` | 32 (height of buttons, inputs, tabs) |
| `Size.Toolbar` | 48 |
| `Size.HintBar` / `Size.StatusBar` | 32 / 28 |
| `Size.PropertiesWidth` | 320 (side panel) |
| `Size.ToolboxWide` / `Size.ToolboxCompact` | 200 / 64 (Add palette) |
| `Size.Tile` | 40 (palette tiles and shape buttons) |
| `Size.Icon` | 20 (every icon is drawn on a 24 grid and shown at 20) |
| `Size.Logo` / `Size.LogoLarge` | 32 (command bar) / 56 (welcome card, help) |
| `Size.WelcomeWidth` | 440 |
| `Size.Row` | 32 (data-grid row) |
| `Size.Handle` | 8 |
| `Size.FontFamilyPicker` / `Size.FontSizeInput` / `Size.ColorPicker` | 150 / 56 / 110 |
| `Size.CanvasMin` | 320 (the canvas never gets narrower, R5) |
| `Radius.Control` | 4 |
| `Radius.Panel` | 6 |
| `Radius.Card` | 8 (welcome card, hint cards) |

### 2.5 Icons

* Icons are **outline geometries on a 24 × 24 grid** in `Themes/Icons.xaml` (`Icon.Text`, `Icon.Table`, `Icon.Save` …), drawn with a 1.6 stroke, round joins, in the control's foreground colour. They follow the theme and the disabled state automatically.
* Vector geometries are used instead of an icon font so nothing depends on which Windows version is installed.
* An icon **never stands alone for meaning** (R19): it has a visible label, or — when the window is narrow — a tooltip and `AutomationProperties.Name`.
* Shapes in the Shapes group are the exception: the icon *is* the shape, and each has a tooltip with its name.
* Attach an icon to a button with `local:Tile.Icon="{StaticResource Icon.Name}"`.

## 3. Light and dark themes

| Choice | Behaviour |
|---|---|
| **Auto** (default) | Follows the Windows "app mode" setting, and changes live when the person changes it in Windows. |
| **Light** / **Dark** | Forces that theme, whatever Windows says. |

* One button in the command bar — **Theme: Auto / Light / Dark** — cycles the three choices in that order. The tooltip says what the current choice means and what a click does.
* The choice is remembered in `%APPDATA%\A-Report\designer-settings.json`. A missing or damaged file silently means Auto.
* The colour dictionary is swapped at run time by `ThemeService`. Views use `DynamicResource`, so they change instantly with no code of their own (R1 pays off here).
* The same switch sets the built-in Fluent look of the controls the designer does not restyle (scroll bars, drop-downs, data grids) and darkens the Windows title bar of every window, including dialogs.
* **The report page stays white** in both themes (R18). The workspace around it goes dark; the page does not, because it shows what will print.
* Both themes must pass the same contrast rules (R9). A colour change is made in **both** files in the same commit (R17).

## 4. Brand and app icon

* The mark is a **report page** — white sheet, folded top-right corner, a coral header band and three grey text lines — on a **navy rounded tile**. It says "a designed page" without any lettering, so it reads at 16 px.
* The same drawing exists three times and must stay identical: `assets/icon.png` (512 px, NuGet package icon and in-app resource), `assets/icon.ico` (16, 24, 32, 48, 64, 128 and 256 px; used by the `.exe` and the taskbar) and the `LogoMark` control (vector, used in the command bar, welcome card and help).
* At 16 and 24 px the text lines are reduced to two, so the mark stays clean.
* Do not recolour, outline, rotate or add text to the mark.

## 5. Screen anatomy

```
+-----------------------------------------------------------------------------------+
| [logo] A-Report | New Open Save Save as | Import v | Undo Redo | [Preview PDF]  zoom Theme Help|  command bar
+-----------------------------------------------------------------------------------+
| Text format: font size B I RTL | Left Center Right   (only with a text selected)  |  format bar
+---------+-------------------------------------------------+-----------------------+
| Add to  |                                                 | Properties|Sections|Data|
| report  |        the page, true size, on the canvas       |                       |
| Basics  |        (welcome card on an empty report)        |  Duplicate Delete ... |
| Data    |                                                 |  one row per property |
| Shapes  |                                                 |                       |
+---------+-------------------------------------------------+-----------------------+
| (bulb) hint: what to do next                                                      |  hint bar
| status message                                    unsaved · selection · page · zoom|  status bar
+-----------------------------------------------------------------------------------+
```

| Area | What it holds | Why |
|---|---|---|
| **Command bar** | File, **Import** (a menu with two items: Stimulsoft report and FastReport report), edit, **Preview PDF** (the only primary button), then zoom, theme and help on the right | The things you do to a whole report |
| **Format bar** | Font, size, bold, italic, RTL and alignment — only while a text element is selected | Appears when relevant, so it never adds noise |
| **Add palette** (left) | Elements to place, in three groups: *Basics* (text, rectangle, line, image), *Data and codes* (table, data band, and the barcodes: QR code, Data Matrix, Code 128, Code 39, EAN-13, EAN-8, UPC-A, ITF) and *Shapes* | One place to add things; groups tell you what each is for |
| **Canvas** | The page at true size | The work |
| **Side panel** (right) | Four tabs. **Properties**: the selected element (or the report and page when nothing is selected), with Duplicate, Delete, order and Edit columns above it. **Sections**: bands and data-band parts. **Data**: dictionary, sample data, Stimulsoft and FastReport import shortcuts and placeholders. **Checks**: the list of places where the PDF will differ from this page | Editing *this thing* is separate from setting up *the report* and *its data* |
| **Update banner** | Appears under the command bar only when a newer designer release exists: what is new, **Download**, **What's new**, **Later**, **Skip this version** | The person chooses; nothing downloads or installs on its own (section 7.1) |
| **Hint bar** | One sentence about what to do next | Teaching in context (section 7) |
| **Status bar** | Last action, **Checks (n)** when there is something to look at, unsaved state, selection, page size, zoom | Facts, not advice |

Selecting an element on the page brings the **Properties** tab forward.

## 6. Components

| Component | Rules |
|---|---|
| **Button** | 32 px high, 4 px radius, 1 px `Color.BorderStrong` outline. Variants: *Primary* (filled, one per window), *Secondary* (default), *Ghost* (no outline). Hover, pressed, disabled and keyboard-focus states are all styled. |
| **Command button** (`Button.Command`, `Button.CommandPrimary`) | Command bar and format bar: icon, then label. Label hides below 1100 px wide. The primary variant is **Preview PDF**. |
| **Action button** (`Button.Action`) | Side-panel actions (Duplicate, Delete, Dictionary…): icon and label, always both, left aligned. |
| **Tile** (`Button.Tile`) | Add palette: icon above label, two per row. Below 900 px the label is hidden and one tile per row remains. |
| **Shape button** (`Button.Shape`) | 40 × 40 icon only, wraps in rows, tooltip names the shape. |
| **Tabs** | Text only; the selected tab is SemiBold with a 2 px `Color.Selection` underline. |
| **Card** (`Card`) | `Color.Surface` fill, 1 px `Color.Border`, `Radius.Card`, `Inset.4` padding. The welcome card uses `Inset.6`. |
| **Input** | 32 px high, `Color.Surface` fill, `Color.BorderStrong` outline, 2 px `Color.Selection` outline on focus. Numeric inputs accept `,` or `.` as decimal separator. |
| **Property row** | Label (`Font.Size.Caption`, `Color.TextSecondary`) above its input. One row per property, millimetres labelled in the name (`X mm`). |
| **Status bar** | 28 px, `Font.Size.Caption` text. Errors use `Color.Danger` plus the word "Error" — colour is never the only signal. |
| **Dialog** | Modal, centred on the owner, `Font.Size.Title` heading, primary action on the right, `Esc` cancels, `Enter` confirms. Uses the same theme as the main window. |

## 7. Teaching the user

The designer is learned by using it. Four layers, from loudest to quietest:

1. **Welcome card.** On an empty report, a card centred on the canvas shows the four steps — *Add elements, Place and edit, Connect your data, Preview and save* — with three buttons: **Add a text box**, **Show me around** (opens the guide) and **Got it, hide this**. It disappears by itself as soon as the report has an element. Closing it with "Got it" is remembered; **Help ▸ Show the welcome card again** brings it back (R20).
2. **Hint bar.** A single sentence under the canvas that follows the selection — nothing selected, text, table, data band, image, barcode, anything else. It says what the person can *do*, in the imperative, never what the app is. It is never longer than two lines and never contains a dialog or a link.
3. **Tooltips.** Every button has one: what it does and its shortcut ("Save (Ctrl+S)"). Tooltips on the Add palette say what the element is for.
4. **Help guide (`F1`, Help button).** One scrollable window: how a report is built, adding elements, showing data, preview and save, all shortcuts, and appearance. Plain sentences, no jargon, no screenshots to go stale.

Rules for all four: sentence case, second person, short; explain **what to do next**, not how the app is built; never use a modal pop-up to teach; never show the same tip twice in a row (R20).

Empty states say what is missing and how to fix it: the Properties tab with nothing selected says "Nothing is selected, so these are the report and page settings. Click an element on the page to edit it."

### 7.1 Updates

When the designer starts it asks GitHub for the latest published release of A-Report (`releases/latest`: never a draft or pre-release). If its version is newer than the running one, a **banner** appears under the command bar:

> **Version 1.2.0 of A-Report Designer is available** — You are using 1.1.0. Released 1 Dec 2026.  
> [Download] [What's new] [Later] [Skip this version]

| Button | What it does |
|---|---|
| **Download** | Opens the Windows installer (`…-win-x64-setup.exe`) in the browser, or the release page when a release has no installer. The banner closes and the status bar says to run the installer after closing the designer. |
| **What's new** | Opens the release notes page. The banner stays. |
| **Later** | Hides the banner until the next start. |
| **Skip this version** | Remembers that version and stays quiet about it; a newer version is announced again. |

Rules (R21): the check is silent when offline, rate-limited or when nothing is new; it never blocks start-up (8 second timeout, run after the window shows); only `https` links on `github.com` are opened; nothing is downloaded or installed without a click; **Help** has a "Check for updates" button (always answers in the status bar, even for a skipped version) and a check box to turn the start-up check off. Only the request itself leaves the computer: no report, file name or personal data.

### 7.2 Where the PDF differs from this page

The page on screen is a design view drawn by WPF; the PDF is made by the report engine with its own fonts and text measuring. Rather than pretend they are identical, the designer **runs the real PDF layout on the sample data** a moment after every change (and when the report or the sample data is opened) and says where the two will differ:

* text that does not fit its box and will be clipped;
* a font that is not installed and is replaced (the message names both fonts);
* a picture that was not supplied, damaged picture data, or an unsupported picture format;
* a barcode that cannot be encoded (wrong check digit, characters its type cannot hold);
* data sources and placeholders that the data does not provide, and groups or sort keys without a field;
* errors that stop the PDF altogether (for example margins that leave no printable area).

Each finding appears in the **Checks** tab (the tab title shows the count, and the status bar shows **Checks (n)** that opens it). When it belongs to one element, that element gets a dashed `Color.PageFlag` outline and a "!" badge on the page, and clicking the row selects it. Rows say "Check" or "Error" in words; the flag has a badge as well as a colour (R13). A report with nothing to report says so: "Nothing found. The PDF should match this page; only the shape of the letters can differ slightly." Everything the Add palette creates must start without findings.

R22: if the page view cannot show something exactly as the PDF will, the Checks must say so. The designer never silently draws something different.

## 8. Canvas

* The page is drawn at true size: **1 mm = 96 / 25.4 DIP** × zoom. Zoom range 25 %–400 %, default 100 %.
* The page is `Color.Page` with a soft `Color.PageShadow` shadow on the `Color.Canvas` workspace; margins are drawn as dashed `Color.Guide` lines.
* Selected element: 1.5 px `Color.Selection` outline and eight 8 px square handles (`Color.Surface` fill, `Color.Selection` border).
* **Snap:** moves and resizes snap to whole millimetres. Arrow keys nudge 1 mm, `Shift`+arrow 10 mm.
* Hit tolerance is 4 px so thin lines are selectable.
* Cursors: move (`SizeAll`) over an element, the matching resize cursor over a handle, arrow elsewhere.
* Text placeholders such as `{Customer.Name}` are shown exactly as typed; **Preview PDF** shows the result with real or generated sample data.
* Page/report bands are drawn in their page positions. The Sections tab enables/disables each band, edits its height and selects where new elements go; the Add palette names the current target ("Adding to: body").
* Data bands show their header, one representative row and optional footer, with dashed section boundaries. Header/row/footer elements are edited in their own section; the canvas uses page coordinates for hit testing and dragging while the model stores section-relative coordinates. Group headers and footers are not currently displayed or editable on the canvas; inspect a PDF preview for grouped reports.
* Tables show a header and sample rows. Data bands grow with their data at runtime; their displayed height is the header + one row + optional footer, not a runtime height setting.
* Shapes are previewed as their geometric paths. Literal barcode content is rendered as a barcode; placeholder content is labeled as a preview placeholder rather than presented as a scannable result.
* The format bar, Data tab and Add palette expose font settings, placeholders, shapes and supported barcode types. The canvas is not a pixel-perfect PDF renderer.
* Switching theme redraws the canvas at once; the page itself does not change colour.

## 9. Responsive behaviour

Breakpoints are measured on the window's width in DIPs. Minimum window size is **720 × 520**.

| Mode | Width | Command bar | Add palette | Side panel |
|---|---|---|---|---|
| **Compact** | < 900 | Icons only; zoom buttons hidden (use `Ctrl`+wheel or `Ctrl`+`+`/`-`); a **Panel** toggle appears | 64 px, icons only, one tile per row | Hidden; **Panel** slides it over the canvas (320 px, right edge, shadow) |
| **Narrow** | 900 – 1099 | Icons only (labels hidden), full set of buttons | 200 px with labels | Docked, 320 px |
| **Regular** | 1100 – 1399 | Icons and labels | 200 px with labels | Docked, 320 px |
| **Wide** | ≥ 1400 | Icons and labels | 200 px with labels | Docked, 320 px; the canvas centres the page |

R4: layouts are built with `Grid` and star sizing — no fixed window-sized widths. R5: the canvas never shrinks below 320 px; labels and panels give way first. The mode is applied with the `Layout.CommandLabel` and `Layout.TileLabel` resources, which `MainWindow` replaces at run time.

## 10. Interaction and keyboard

| Action | Shortcut |
|---|---|
| New / Open / Save / Save as | `Ctrl+N` / `Ctrl+O` / `Ctrl+S` / `Ctrl+Shift+S` |
| Undo / Redo | `Ctrl+Z` / `Ctrl+Y` |
| Duplicate / Delete | `Ctrl+D` / `Delete` |
| Preview PDF | `F5` |
| Help guide | `F1` |
| Zoom in / out / 100 % | `Ctrl++` / `Ctrl+-` / `Ctrl+0`; `Ctrl`+mouse wheel |
| Nudge | Arrow keys (1 mm), `Shift`+arrows (10 mm) |

R6: every command is reachable by keyboard. R7: every change goes through one undo step (a drag is one step). R8: destructive actions on unsaved work ask first; everything else is undoable instead of confirmed.

## 11. Accessibility

* R9: text contrast ≥ 4.5 : 1, control outlines ≥ 3 : 1, in **both** themes (the tables above are computed from these exact values, and a test recomputes them).
* R10: every focusable control shows a 2 px `Color.Selection` focus ring (`FocusVisual.Ring`). Never remove it.
* R11: every control that is not self-describing sets `AutomationProperties.Name`.
* R12: target size ≥ 32 × 32 px.
* R13: colour is never the only carrier of meaning (errors say "Error", unsaved changes show "●" *and* the word "unsaved" in the status bar).
* Theme follows the person's Windows choice by default, including high-contrast-friendly dark mode users.

## 12. Content and language

R14: sentence case ("Save as", not "Save As"); verbs for commands ("Preview PDF"); measurements always with unit in the label; error messages say what happened and what to do ("The file is not a valid .art document. Open a file saved by A-Report.").

## 13. Rules checklist for contributors

| # | Rule | Enforced |
|---|---|---|
| R1 | Every colour, size and font comes from a token; no hex colours or magic sizes in views or code. | **Test** |
| R2 | Every token named in this document exists in the token files. | **Test** |
| R3 | Margins and paddings use `Space.*` / `Inset.*` (4 px grid). | Review |
| R4 | `Grid` + star sizing; no fixed window-sized layouts. | Review |
| R5 | The canvas keeps ≥ 320 px; labels and panels collapse first. | Review |
| R6 | Every command has a keyboard route. | Review |
| R7 | One undo step per user action. | Review |
| R8 | Confirm only before losing unsaved work. | Review |
| R9 | Contrast ≥ 4.5 : 1 text, ≥ 3 : 1 controls, in both themes. | **Test** |
| R10 | Keep the focus ring. | Review |
| R11 | Name icon-only or ambiguous controls for screen readers. | Review |
| R12 | Targets ≥ 32 px. | Review |
| R13 | Colour is never the only signal. | Review |
| R14 | Sentence case, verbs, units, helpful errors. | Review |
| R15 | The designer edits the Core model directly; it never has its own copy of the file format. | Review |
| R16 | Light and dark colour dictionaries define exactly the same keys; views never name a theme. | **Test** |
| R17 | A colour change is made in both theme files together and keeps both passing R9. | **Test** |
| R18 | Anything drawn on the report page uses `Page*` colours; the page is white in both themes. | **Test** (page colours) + Review |
| R19 | Every icon is paired with a label, or a tooltip and an automation name; the app icon files exist with all sizes. | **Test** (icon files) + Review |
| R20 | Teach in context: welcome card, hint line, tooltips, `F1`. No modal teaching, no repeated tips, dismissal is remembered. | Review + view-model tests |
| R22 | Where the page view differs from the PDF, the Checks list and a flag on the element say so. | View-model + layout tests |
| R21 | Network features never interrupt: silent on failure, short timeout, off switch, the person chooses before anything is downloaded. | View-model tests + review |

## 14. Out of scope and rendering notes

Right-to-left application chrome and a user-selectable accent colour remain out of scope. Report text can use embedded TrueType-outline fonts and script shaping, but the designer canvas uses WPF font rendering and may substitute fonts; always inspect the PDF for final layout. CFF/CFF2 fonts, underline/strikeout and OpenType mark positioning are not currently supported by the PDF text pipeline.
