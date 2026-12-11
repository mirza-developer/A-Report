using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AReport.Barcodes;
using AReport.Imaging;
using AReport.Model;

namespace AReport.Import;

/// <summary>
/// Converts a FastReport .NET report (<c>.frx</c>) to an <see cref="ReportDesign"/>. The same rules as the Stimulsoft importer apply:
/// text, pictures, lines, shapes, barcodes, bands, the dictionary, totals and the usual <c>[expressions]</c> are converted; every report
/// page becomes its own design (<see cref="ImportAllPages"/>); data-band sorting and group bands that group by a plain field are
/// converted. Groups by an expression, group options such as page breaks, master-detail relations, conditional formatting (Highlight),
/// tables, matrices, charts and the other object types are not supported. Everything not converted is listed in
/// <see cref="ImportResult.Messages"/> instead of being dropped silently.
/// </summary>
public sealed partial class FastReportImporter
{
    /// <summary>FastReport measures objects in 1/96 inch; 3.78 of those are one millimetre (FastReport's own constant).</summary>
    private const double UnitsPerMm = 3.78;

    private const double DefaultPaperWidth = 210, DefaultPaperHeight = 297, DefaultMargin = 10;

    /// <summary>Converts the first page of the file only; the result says so when the report has more (use <see cref="ImportAllPagesFile"/> for every page).</summary>
    public ImportResult ImportFile(string path) => Import(ReadFile(path), Path.GetFileNameWithoutExtension(path));

    /// <summary>Converts every page of the file: one design per report page, the first one named after the report.</summary>
    public IReadOnlyList<ImportResult> ImportAllPagesFile(string path) => ImportAllPages(ReadFile(path), Path.GetFileNameWithoutExtension(path));

    /// <summary>Converts the first page only and adds a warning when the report has more. <see cref="ImportAllPages"/> converts every page (the designer uses it and offers to save the other pages as separate files).</summary>
    public ImportResult Import(string xml, string? fallbackName = null)
    {
        var all = ImportAllPages(xml, fallbackName);
        var first = all[0];
        if (all.Count == 1) return first;
        return first.WithMessages([new ImportMessage(ImportSeverity.Warning, $"The report has {all.Count} pages and only page 1 was converted by this call. Convert every page with ImportAllPages; the designer does, and offers to save the other pages as separate .art files.")]);
    }

    /// <summary>Reads a .frx file. FastReport can save compressed (gzip) files; those are unpacked first.</summary>
    private static string ReadFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > 2 && bytes[0] == 0x1F && bytes[1] == 0x8B)
        {
            try
            {
                using var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
                using var unpacked = new MemoryStream();
                gzip.CopyTo(unpacked);
                bytes = unpacked.ToArray();
            }
            catch (InvalidDataException ex)
            {
                throw new ReportException("The compressed FastReport file is damaged: " + ex.Message, ex);
            }
        }
        return Encoding.UTF8.GetString(bytes);
    }

    public IReadOnlyList<ImportResult> ImportAllPages(string xml, string? fallbackName = null)
    {
        ArgumentNullException.ThrowIfNull(xml);
        XDocument document;
        try
        {
            document = XDocument.Parse(xml.TrimStart('\uFEFF'));
        }
        catch (System.Xml.XmlException ex)
        {
            throw new ReportException("The file is not a valid FastReport report (.frx): " + ex.Message, ex);
        }

        var root = document.Root;
        if (root is not null && root.Name.LocalName == "inherited")
            throw new ReportException($"This FastReport file is an inherited report (it extends '{Attr(root, "BaseReport")}'), which is not supported. Import the base report instead.");
        if (root is null || root.Name.LocalName != "Report")
            throw new ReportException("The file is not a FastReport report (.frx).");

        var pages = root.Elements("ReportPage").ToList();
        if (pages.Count == 0) throw new ReportException("The FastReport report has no report page.");

        string reportName = FirstNonEmpty(fallbackName, Attr(root, "ReportInfo.Name"), "Imported report");
        var styles = root.Element("Styles")?.Elements("Style").Where(s => Attr(s, "Name") is not null).ToDictionary(s => Attr(s, "Name")!, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);

        var results = new List<ImportResult>();
        for (int index = 0; index < pages.Count; index++)
        {
            var state = new State { Styles = styles };
            string pageName = FirstNonEmpty(Attr(pages[index], "Name"), $"Page {index + 1}");
            var design = new ReportDesign { Name = index == 0 ? reportName : $"{reportName} - {pageName}" };

            // Every page design gets the dictionary; its warnings are listed once, with the first page.
            ImportDictionary(root, design, state, report: index == 0);
            if (index == 0) ReportUnsupportedReportParts(root, state);
            ImportPage(pages[index], design, state);
            results.Add(new ImportResult(design, state.Messages, index + 1, pages.Count));
        }
        return results;
    }

    // ---------- state ----------

    private sealed class State
    {
        public double MarginLeft, MarginTop;
        public Dictionary<string, XElement> Styles = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Data source names and aliases → the name used in the design (the alias when there is one).</summary>
        public Dictionary<string, string> Sources = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>The field names of each data source (by design name).</summary>
        public Dictionary<string, HashSet<string>> Fields = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, TotalInfo> Totals = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> BandSources = new(StringComparer.OrdinalIgnoreCase);
        public List<ImportMessage> Messages { get; } = [];
        private readonly HashSet<string> _seen = [];

        public void Warn(string text) { if (_seen.Add("W" + text)) Messages.Add(new ImportMessage(ImportSeverity.Warning, text)); }
        public void Info(string text) { if (_seen.Add("I" + text)) Messages.Add(new ImportMessage(ImportSeverity.Info, text)); }
    }

    private sealed record TotalInfo(string Function, string? Path, string Evaluator);

    // ---------- report-wide parts ----------

    private static void ReportUnsupportedReportParts(XElement root, State state)
    {
        if (root.Elements("DialogPage").Any())
            state.Info("Dialog forms are not imported; the report parameters they filled must be supplied as variables.");
        if (!string.IsNullOrWhiteSpace(Attr(root, "BaseReport")))
            state.Warn($"The report inherits from '{Attr(root, "BaseReport")}'; the content of the base report is not imported.");
        if (ScriptLogic(root.Element("ScriptText")?.Value) is { } methods)
        {
            string where = methods.Count > 0 ? $" ({string.Join(", ", methods.Take(5))}{(methods.Count > 5 ? ", ..." : "")})" : "";
            state.Warn($"The report script contains code{where} that is not imported; expressions and events that depend on it cannot be converted.");
        }
        if (root.Descendants().Any(e => e.Name.LocalName.EndsWith("Connection", StringComparison.Ordinal)))
            state.Info("Data connections and queries are not imported; supply the data sources at run time.");
    }

    /// <summary>
    /// FastReport writes a script skeleton (usings, a class and empty event handlers) into every report. This returns null for such a
    /// skeleton, and otherwise the names of the methods that have a body (empty when the code is something else, such as a field).
    /// </summary>
    internal static IReadOnlyList<string>? ScriptLogic(string? script)
    {
        if (string.IsNullOrWhiteSpace(script)) return null;

        var code = ScriptComments().Replace(script, " ");
        code = ScriptUsings().Replace(code, " ");
        code = ScriptContainers().Replace(code, " ");   // "namespace X {" and "class Y {": only their closing braces remain

        var methods = new List<string>();
        var leftover = new StringBuilder();
        int index = 0;
        while (index < code.Length)
        {
            var signature = ScriptMethod().Match(code, index);
            if (!signature.Success)
            {
                leftover.Append(code, index, code.Length - index);
                break;
            }

            leftover.Append(code, index, signature.Index - index);
            int open = signature.Index + signature.Length - 1, depth = 0, end = open;
            for (; end < code.Length; end++)
            {
                if (code[end] == '{') depth++;
                else if (code[end] == '}' && --depth == 0) break;
            }
            string body = end < code.Length ? code[(open + 1)..end] : code[(open + 1)..];
            if (body.Trim().Length > 0) methods.Add(signature.Groups["name"].Value);
            index = Math.Min(code.Length, end + 1);
        }

        string rest = leftover.ToString().Replace("{", "").Replace("}", "").Replace(";", "");
        bool otherCode = rest.Any(c => !char.IsWhiteSpace(c));
        return methods.Count == 0 && !otherCode ? null : methods;
    }

    // ---------- dictionary ----------

    private static void ImportDictionary(XElement root, ReportDesign design, State state, bool report)
    {
        var dictionary = root.Element("Dictionary");
        if (dictionary is null) return;

        foreach (var source in dictionary.Descendants().Where(e => e.Name.LocalName.EndsWith("DataSource", StringComparison.Ordinal) && Attr(e, "Name") is not null))
        {
            string name = Attr(source, "Name")!;
            string alias = Attr(source, "Alias") ?? "";
            string canonical = alias.Length > 0 ? alias : name;
            if (!state.Sources.TryAdd(name, canonical) && !state.Sources[name].Equals(canonical, StringComparison.OrdinalIgnoreCase)) continue;
            state.Sources[canonical] = canonical;

            var definition = new DataSourceDefinition { Name = canonical };
            AddColumns(source, "", definition);
            design.Dictionary.DataSources.Add(definition);
            state.Fields[canonical] = definition.Fields.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        foreach (var parameter in dictionary.Descendants("Parameter").Where(p => Attr(p, "Name") is not null))
        {
            string expression = (Attr(parameter, "Expression") ?? Attr(parameter, "Value") ?? "").Trim();
            string? value = LiteralOf(expression, out var calculated);
            if (calculated && report)
                state.Info($"Parameter '{Attr(parameter, "Name")}' is calculated by the expression {expression}; set its value at run time.");
            design.Dictionary.Variables.Add(new VariableDefinition
            {
                Name = Attr(parameter, "Name")!,
                Type = TypeOfColumn(Attr(parameter, "DataType") ?? ""),
                DefaultValue = value,
                Description = Attr(parameter, "Description"),
            });
        }

        foreach (var total in dictionary.Descendants("Total").Where(t => Attr(t, "Name") is not null))
        {
            string function = Attr(total, "TotalType") ?? "Sum";
            string? path = null;
            string expression = Attr(total, "Expression") ?? "";
            if (expression.Length > 0)
            {
                string inner = expression.Trim();
                if (inner.StartsWith('[') && inner.EndsWith(']') && inner.IndexOf('[', 1) < 0) inner = inner[1..^1].Trim();
                else inner = "";
                if (inner.Length > 0 && PathPattern().IsMatch(inner)) path = ResolvePath(inner, state);
            }
            state.Totals[Attr(total, "Name")!] = new TotalInfo(function, path, Attr(total, "Evaluator") ?? "");
        }

        if (report && dictionary.Descendants("Relation").Any())
            state.Warn("Data relations (master-detail) are not supported and were skipped.");
    }

    private static void AddColumns(XElement parent, string prefix, DataSourceDefinition definition)
    {
        foreach (var column in parent.Elements("Column").Where(c => Attr(c, "Name") is not null))
        {
            string name = prefix + Attr(column, "Name");
            if (column.Elements("Column").Any())
            {
                AddColumns(column, name + ".", definition);   // a nested business object: Parent.Child
                continue;
            }
            if (definition.Fields.All(f => f.Name != name))
                definition.Fields.Add(new DataFieldDefinition { Name = name, Type = TypeOfColumn(Attr(column, "DataType") ?? "") });
        }
    }

    /// <summary>The value of a constant expression ("text", 12, true); <paramref name="calculated"/> is true for anything else.</summary>
    private static string? LiteralOf(string expression, out bool calculated)
    {
        calculated = false;
        if (expression.Length == 0) return null;
        if (expression.Length >= 2 && expression[0] == '"' && expression[^1] == '"')
            return expression[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
        if (double.TryParse(expression, NumberStyles.Float, CultureInfo.InvariantCulture, out _) || expression is "true" or "false")
            return expression;
        calculated = true;
        return null;
    }

    private static VariableType TypeOfColumn(string clrType) => clrType.Trim() switch
    {
        "System.Decimal" or "System.Double" or "System.Single" or "System.Int16" or "System.Int32" or "System.Int64"
            or "System.Byte" or "System.UInt16" or "System.UInt32" or "System.UInt64" => VariableType.Number,
        "System.DateTime" or "System.DateTimeOffset" => VariableType.Date,
        "System.Boolean" => VariableType.Boolean,
        _ => VariableType.Text,
    };

    // ---------- page ----------

    private void ImportPage(XElement page, ReportDesign design, State state)
    {
        design.Page.WidthMm = Round(Number(page, "PaperWidth", DefaultPaperWidth));
        design.Page.HeightMm = Round(Number(page, "PaperHeight", DefaultPaperHeight));
        design.Page.MarginLeftMm = Round(Number(page, "LeftMargin", DefaultMargin));
        design.Page.MarginTopMm = Round(Number(page, "TopMargin", DefaultMargin));
        design.Page.MarginRightMm = Round(Number(page, "RightMargin", DefaultMargin));
        design.Page.MarginBottomMm = Round(Number(page, "BottomMargin", DefaultMargin));
        state.MarginLeft = design.Page.MarginLeftMm;
        state.MarginTop = design.Page.MarginTopMm;

        string pageName = Attr(page, "Name") ?? "Page";
        if (IsTrue(Attr(page, "Watermark.Enabled"))) state.Warn($"Page '{pageName}' has a watermark, which is not imported.");
        if (Number(page, "Columns.Count", 1) > 1) state.Warn($"Page '{pageName}' prints in several columns, which is not supported; the bands were imported as one column.");
        if (IsTrue(Attr(page, "MirrorMargins"))) state.Warn($"Page '{pageName}' mirrors its margins on odd and even pages, which is not supported.");
        if (IsTrue(Attr(page, "UnlimitedHeight"))) state.Warn($"Page '{pageName}' has an unlimited height; the page size was taken from its paper size.");
        if (IsTrue(Attr(page, "StartOnOddPage")) || IsTrue(Attr(page, "ResetPageNumber")))
            state.Warn($"Page '{pageName}' starts on an odd page or resets its page number, which is not supported.");

        var bands = page.Elements().Where(e => IsBand(e.Name.LocalName)).ToList();

        // data band name → data source, so a total that is evaluated by "Data1" can count its rows
        foreach (var band in page.Descendants().Where(e => e.Name.LocalName == "DataBand"))
            state.BandSources[Attr(band, "Name") ?? "DataBand"] = SourceOf(band, state);

        var pendingHeaders = new List<XElement>();
        RepeaterElement? lastRepeater = null;

        foreach (var band in bands)
        {
            string type = band.Name.LocalName;
            string name = Attr(band, "Name") ?? type;
            if (IsFalse(Attr(band, "Visible")))
            {
                state.Info($"Band '{name}' is hidden (Visible = false) and was skipped.");
                continue;
            }

            switch (type)
            {
                case "PageHeaderBand": ImportSingleton(design, band, state, "page header"); break;
                case "PageFooterBand": ImportSingleton(design, band, state, "page footer"); break;
                case "ReportTitleBand": ImportSingleton(design, band, state, "report header"); break;
                case "ReportSummaryBand": ImportSingleton(design, band, state, "report footer"); break;

                case "ColumnHeaderBand" or "DataHeaderBand":
                    pendingHeaders.Add(band);
                    lastRepeater = null;
                    break;

                case "DataBand":
                    lastRepeater = ImportDataBandTree(band, [], pendingHeaders, design, state);
                    pendingHeaders.Clear();
                    break;

                case "GroupHeaderBand":
                    lastRepeater = ImportGroupTree(band, [], pendingHeaders, design, state);
                    pendingHeaders.Clear();
                    break;

                case "ColumnFooterBand" or "DataFooterBand":
                    if (lastRepeater is null)
                    {
                        if (design.ReportFooter is null)
                        {
                            state.Warn($"Footer band '{name}' has no data band before it and became the report footer.");
                            design.ReportFooter = ImportBand(band, state);
                        }
                        else state.Warn($"Footer band '{name}' has no data band before it and was skipped because a report footer already exists.");
                    }
                    else SetFooter(lastRepeater, band, state);
                    break;

                case "OverlayBand":
                    state.Warn($"Band '{name}' (an overlay printed behind the page) is not supported and was skipped.");
                    break;

                default:
                    state.Warn($"Band '{name}' (type {type}) is not supported and was skipped.");
                    break;
            }
        }

        if (pendingHeaders.Count > 0) state.Warn("A header band without a data band was skipped.");
        foreach (var other in page.Elements().Where(e => !IsBand(e.Name.LocalName)))
            state.Warn($"Object '{Attr(other, "Name") ?? other.Name.LocalName}' (type {other.Name.LocalName}) is placed directly on the page and was skipped.");
    }

    private static bool IsBand(string type) => type.EndsWith("Band", StringComparison.Ordinal);

    private static string SourceOf(XElement band, State state)
    {
        string raw = Attr(band, "DataSource") ?? "";
        return state.Sources.TryGetValue(raw, out var canonical) ? canonical : raw;
    }

    private void ImportSingleton(ReportDesign design, XElement source, State state, string title)
    {
        Band? existing = title switch
        {
            "page header" => design.PageHeader,
            "page footer" => design.PageFooter,
            "report header" => design.ReportHeader,
            _ => design.ReportFooter,
        };
        if (existing is not null)
        {
            state.Warn($"Multiple {title} bands were found; '{Attr(source, "Name")}' and its contents were skipped because A-Report supports one {title} band.");
            return;
        }

        var imported = ImportBand(source, state);
        switch (title)
        {
            case "page header": design.PageHeader = imported; break;
            case "page footer": design.PageFooter = imported; break;
            case "report header": design.ReportHeader = imported; break;
            default: design.ReportFooter = imported; break;
        }
    }

    /// <summary>A band with its objects, plus the child bands printed under it (they become part of the same band).</summary>
    private Band ImportBand(XElement band, State state)
    {
        var rect = RectOf(band);
        var result = new Band { HeightMm = Round(rect.H) };
        ReportBandOptions(band, state);
        AddBandFill(result, band, rect.W, state);
        foreach (var child in ObjectsOf(band))
            AddObject(child, rect.X, 0, result.Elements, state);
        AppendChildBands(result, band, rect.X, state);
        return result;
    }

    /// <summary>A <c>ChildBand</c> prints directly under its parent band: its height and objects are added to the parent.</summary>
    private void AppendChildBands(Band target, XElement parent, double offsetX, State state)
    {
        foreach (var child in parent.Elements("ChildBand"))
        {
            var rect = RectOf(child);
            double top = target.HeightMm;
            AddBandFill(target, child, rect.W, state, top);
            foreach (var obj in ObjectsOf(child))
                AddObject(obj, offsetX, top, target.Elements, state);
            target.HeightMm = Round(top + rect.H);
            AppendChildBands(target, child, offsetX, state);
        }
    }

    private static void AddBandFill(Band target, XElement band, double width, State state, double top = 0)
    {
        string? fill = ColorHex(Attr(band, "Fill.Color"));
        if (fill is null) return;
        var rect = RectOf(band);
        // A band fill is a rectangle behind the band's objects (it stretches when the band grows).
        target.Elements.Insert(0, new ShapeElement
        {
            Name = (Attr(band, "Name") ?? "Band") + " background", X = 0, Y = top, Width = Round(width), Height = Round(rect.H),
            Shape = ShapeKind.Rectangle, FillColor = fill, StrokeColor = null, GrowToHeight = true,
        });
    }

    private static IEnumerable<XElement> ObjectsOf(XElement band) => band.Elements().Where(e => e.Name.LocalName.EndsWith("Object", StringComparison.Ordinal));

    private static void ReportBandOptions(XElement band, State state)
    {
        string name = Attr(band, "Name") ?? band.Name.LocalName;
        foreach (var option in new[] { "StartNewPage", "ResetPageNumber", "PrintOnBottom", "FirstRowStartsNewPage" })
            if (IsTrue(Attr(band, option)))
                state.Warn($"Band '{name}' uses {option}, which is not supported and was ignored.");
    }

    // ---------- data bands ----------

    /// <summary>Imports a group header (with the groups nested in it) and the data band it contains.</summary>
    private RepeaterElement? ImportGroupTree(XElement header, List<(XElement Header, XElement? Footer)> chain, List<XElement> columnHeaders, ReportDesign design, State state)
    {
        chain = [.. chain, (header, header.Element("GroupFooterBand"))];

        RepeaterElement? last = null;
        bool found = false;
        foreach (var inner in header.Elements().Where(e => e.Name.LocalName is "GroupHeaderBand" or "DataBand"))
        {
            found = true;
            last = inner.Name.LocalName == "GroupHeaderBand"
                ? ImportGroupTree(inner, chain, columnHeaders, design, state)
                : ImportDataBandTree(inner, chain, columnHeaders, design, state);
        }

        if (!found) state.Warn($"Group header band '{Attr(header, "Name")}' contains no data band and was skipped.");
        return last;
    }

    /// <summary>Imports a data band; a data band nested inside it is a detail band (master-detail), reported and imported on its own.</summary>
    private RepeaterElement? ImportDataBandTree(XElement data, List<(XElement Header, XElement? Footer)> chain, List<XElement> columnHeaders, ReportDesign design, State state)
    {
        var repeater = ImportDataBand(data, chain, columnHeaders, design, state);
        foreach (var detail in data.Elements("DataBand"))
        {
            state.Warn($"Data band '{Attr(detail, "Name")}' is a detail of '{Attr(data, "Name")}' (master-detail), which is not supported; it is imported as an independent data band that shows all of its rows.");
            ImportDataBandTree(detail, [], [], design, state);
        }
        return repeater;
    }

    private RepeaterElement? ImportDataBand(XElement data, List<(XElement Header, XElement? Footer)> chain, List<XElement> columnHeaders, ReportDesign design, State state)
    {
        var rect = RectOf(data);
        string name = Attr(data, "Name") ?? "Data band";
        string source = SourceOf(data, state);
        if (source.Length == 0) source = InferSource(data, columnHeaders, design, state);
        if (source.Length == 0)
        {
            PlaceBandOnce(data, columnHeaders, design, state);
            return null;
        }
        state.BandSources[name] = source;

        var repeater = new RepeaterElement
        {
            Name = name,
            DataSource = source,
            X = Round(state.MarginLeft + rect.X),
            Width = Round(rect.W),
            Row = new Band { HeightMm = Round(rect.H) },
            Header = new Band { HeightMm = 0 },
            RepeatHeaderOnEveryPage = false,
        };

        ReportBandOptions(data, state);
        if (!string.IsNullOrWhiteSpace(Attr(data, "Filter")))
            state.Warn($"Data band '{name}' has a filter expression, which is not imported; filter the data before passing it in.");
        if (Number(data, "Columns.Count", 1) > 1)
            state.Warn($"Data band '{name}' prints its rows in several columns, which is not supported; they are printed in one column.");
        if (!string.IsNullOrWhiteSpace(Attr(data, "RowCount")) && Number(data, "RowCount", -1) > 0 || IsTrue(Attr(data, "ResetPageNumber")))
            state.Warn($"Data band '{name}' limits or numbers its rows in a way that is not supported.");

        // header bands: those before the data band (column headers) and the ones nested in it (DataHeaderBand)
        var headers = columnHeaders.Concat(data.Elements("DataHeaderBand")).ToList();
        double top = rect.Y;
        if (headers.Count > 0)
        {
            var first = RectOf(headers[0]);
            var last = RectOf(headers[^1]);
            top = Math.Min(top, first.Y);
            repeater.Header.HeightMm = Round(last.Y + last.H - first.Y);
            foreach (var header in headers)
            {
                var r = RectOf(header);
                AddBandFillRelative(repeater.Header, header, r, first.Y, state);
                foreach (var child in ObjectsOf(header))
                    AddObject(child, r.X - rect.X, r.Y - first.Y, repeater.Header.Elements, state);
                if (header.Name.LocalName == "ColumnHeaderBand" || IsTrue(Attr(header, "RepeatOnEveryPage")))
                    repeater.RepeatHeaderOnEveryPage = true;
            }
        }

        double groupTop = chain.Count > 0 ? RectOf(chain[0].Header).Y : rect.Y;
        top = Math.Min(top, groupTop);
        repeater.Y = Round(state.MarginTop + top);

        // the data row: its own objects plus any child band printed under every row
        AddBandFill(repeater.Row, data, rect.W, state);
        foreach (var child in ObjectsOf(data))
            AddObject(child, 0, 0, repeater.Row.Elements, state);
        AppendChildBands(repeater.Row, data, 0, state);
        repeater.Height = Round(repeater.Header.HeightMm + repeater.Row.HeightMm * 2);

        ApplyEvenRowStyle(data, repeater, state);

        if (data.Element("DataFooterBand") is { } footer) SetFooter(repeater, footer, state);

        foreach (var (groupHeader, groupFooter) in chain)
            ImportGroup(groupHeader, groupFooter, rect.X, repeater, state);
        ImportSort(data, repeater, state);

        design.Elements.Add(repeater);
        return repeater;
    }

    /// <summary>
    /// FastReport applications often assign a band's data source in code, so the file has none. When every field the band shows comes
    /// from one source ("[Table.Size]", "[Table.Code]"), the band repeats over that source. It is added to the dictionary and reported.
    /// </summary>
    private string InferSource(XElement data, List<XElement> columnHeaders, ReportDesign design, State state)
    {
        var references = new Dictionary<string, (int Count, List<string> Fields)>(StringComparer.OrdinalIgnoreCase);
        foreach (var band in columnHeaders.Concat([data]).Concat(data.Elements("DataHeaderBand")).Concat(data.Elements("DataFooterBand")).Concat(data.Elements("ChildBand")))
        {
            foreach (var obj in SourceInferenceObjects(band))
            {
                var texts = new List<string>();
                if (!IsFalse(Attr(obj, "AllowExpressions"))) texts.Add(Attr(obj, "Text") ?? "");
                if (Attr(obj, "DataColumn") is { Length: > 0 } column) texts.Add("[" + column + "]");

                foreach (var expression in texts.SelectMany(BracketExpressions))
                {
                    if (!PathPattern().IsMatch(expression) || expression.IndexOf('.') is var dot && dot <= 0) continue;
                    string head = expression[..dot].Trim();
                    if (state.Totals.ContainsKey(head) || design.Dictionary.Variables.Any(v => v.Name.Equals(head, StringComparison.OrdinalIgnoreCase))) continue;
                    var entry = references.TryGetValue(head, out var known) ? known : (0, []);
                    entry.Fields.Add(expression[(dot + 1)..].Trim());
                    references[head] = (entry.Count + 1, entry.Fields);
                }
            }
        }

        if (references.Count == 0) return "";
        var source = references.OrderByDescending(r => r.Value.Count).First();
        string canonical = state.Sources.TryGetValue(source.Key, out var existing) ? existing : source.Key;

        if (!state.Sources.ContainsKey(source.Key))
        {
            var definition = new DataSourceDefinition
            {
                Name = canonical,
                Description = $"Inferred from the fields of data band '{Attr(data, "Name")}': the report file does not name the band's data source (FastReport applications set it in code). Supply a data source with this name.",
            };
            foreach (var field in source.Value.Fields.Distinct(StringComparer.OrdinalIgnoreCase))
                definition.Fields.Add(new DataFieldDefinition { Name = field, Type = VariableType.Text });
            design.Dictionary.DataSources.Add(definition);
            state.Sources[canonical] = canonical;
            state.Fields[canonical] = definition.Fields.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        // One source behind all its fields is the expected case and needs no message: the source is in the dictionary, described as inferred.
        // Fields of several sources are worth a word, because only the most used one is repeated.
        if (references.Count > 1)
            state.Warn($"Data band '{Attr(data, "Name")}' shows fields of several data sources ({string.Join(", ", references.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))}). It repeats over '{canonical}', the one used most; fields of the others are read from each row of '{canonical}'.");
        return canonical;
    }

    private static IEnumerable<XElement> SourceInferenceObjects(XElement parent)
    {
        foreach (var obj in ObjectsOf(parent))
        {
            yield return obj;
            if (obj.Name.LocalName == "ContainerObject")
                foreach (var nested in SourceInferenceObjects(obj))
                    yield return nested;
        }
    }

    /// <summary>The expressions between the outermost brackets of a text.</summary>
    private static IEnumerable<string> BracketExpressions(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '[') continue;
            int depth = 0, j = i;
            for (; j < text.Length; j++)
            {
                if (text[j] == '[') depth++;
                else if (text[j] == ']' && --depth == 0) break;
            }
            if (j >= text.Length) yield break;
            yield return text[(i + 1)..j].Trim();
            i = j;
        }
    }

    /// <summary>
    /// A data band without a data source prints once. Its objects (and those of its header, footer and child bands) are placed
    /// on the page where the band was designed; there is nothing to repeat.
    /// </summary>
    private void PlaceBandOnce(XElement data, List<XElement> columnHeaders, ReportDesign design, State state)
    {
        string name = Attr(data, "Name") ?? "Data band";
        state.Info($"Data band '{name}' has no data source; FastReport prints it once, so its objects were placed on the page once.");
        if (Number(data, "RowCount", 1) > 1)
            state.Warn($"Data band '{name}' repeats {(int)Number(data, "RowCount", 1)} times, which is not supported; it is placed once.");
        ReportBandOptions(data, state);

        var bands = columnHeaders.Concat(data.Elements("DataHeaderBand")).Append(data).Concat(data.Elements("DataFooterBand")).ToList();
        var elements = new List<ReportElement>();
        double childTop = 0;
        foreach (var band in bands)
        {
            var rect = RectOf(band);
            double bandTop = rect.Y;
            var local = new List<ReportElement>();
            string? fill = ColorHex(Attr(band, "Fill.Color"));
            if (fill is not null)
                local.Add(new ShapeElement { Name = (Attr(band, "Name") ?? "Band") + " background", X = 0, Y = 0, Width = Round(rect.W), Height = Round(rect.H), Shape = ShapeKind.Rectangle, FillColor = fill, StrokeColor = null });
            foreach (var child in ObjectsOf(band))
                AddObject(child, 0, 0, local, state);
            var withChildren = new Band();
            AppendChildBands(withChildren, band, 0, state);
            local.AddRange(withChildren.Elements.Select(e => { e.Y = Round(e.Y + rect.H); return e; }));
            foreach (var element in local)
            {
                element.X = Round(state.MarginLeft + rect.X + element.X);
                element.Y = Round(state.MarginTop + bandTop + element.Y);
                elements.Add(element);
            }
            childTop = Math.Max(childTop, bandTop + rect.H);
        }

        foreach (var element in elements)
            design.Elements.Add(element);
    }

    private void AddBandFillRelative(Band target, XElement band, (double X, double Y, double W, double H) rect, double firstTop, State state)
    {
        string? fill = ColorHex(Attr(band, "Fill.Color"));
        if (fill is null) return;
        target.Elements.Insert(0, new ShapeElement
        {
            Name = (Attr(band, "Name") ?? "Band") + " background", X = 0, Y = Round(rect.Y - firstTop), Width = Round(rect.W), Height = Round(rect.H),
            Shape = ShapeKind.Rectangle, FillColor = fill, StrokeColor = null, GrowToHeight = true,
        });
    }

    private void SetFooter(RepeaterElement repeater, XElement footer, State state)
    {
        if (repeater.Footer is not null)
        {
            state.Warn($"Data band '{repeater.Name}' has more than one footer; '{Attr(footer, "Name")}' was skipped.");
            return;
        }
        repeater.Footer = ImportBand(footer, state);
    }

    /// <summary>The zebra colour: the fill of the style that objects of the row use on even rows.</summary>
    private static void ApplyEvenRowStyle(XElement data, RepeaterElement repeater, State state)
    {
        var even = new[] { data }.Concat(data.Elements()).Select(e => Attr(e, "EvenStyle")).FirstOrDefault(s => !string.IsNullOrEmpty(s));
        if (even is null) return;
        if (!state.Styles.TryGetValue(even, out var style) || IsFalse(Attr(style, "ApplyFill"))) return;
        string? fill = ColorHex(Attr(style, "Fill.Color"));
        if (fill is not null) repeater.ZebraColor = fill;
    }

    // ---------- sorting and groups ----------

    /// <summary>The <c>Sort</c> of a data band: <c>&lt;Sort&gt;&lt;Sort Expression="[Source.Field]" Descending="true"/&gt;&lt;/Sort&gt;</c>.</summary>
    private static void ImportSort(XElement data, RepeaterElement repeater, State state)
    {
        var sort = data.Element("Sort");
        if (sort is null) return;

        var keys = new List<SortField>();
        foreach (var item in sort.Elements("Sort"))
        {
            string? path = PlainField(Attr(item, "Expression"), state);
            if (path is null)
            {
                state.Warn($"Sorting of data band '{repeater.Name}' by '{Attr(item, "Expression")}' could not be understood and was not imported; sort the data before passing it in.");
                return;
            }
            keys.Add(new SortField { Field = path, Descending = IsTrue(Attr(item, "Descending")) });
        }
        if (keys.Count > 0) repeater.SortBy = keys;
    }

    /// <summary>Converts a group header (and its footer) to a group level of the data band; groups by an expression are skipped and reported.</summary>
    private void ImportGroup(XElement header, XElement? footer, double dataBandX, RepeaterElement repeater, State state)
    {
        string name = Attr(header, "Name") ?? "Group";
        string condition = (Attr(header, "Condition") ?? "").Trim();
        string? field = PlainField(condition, state);
        if (field is null)
        {
            state.Warn($"Group band '{name}' groups by the expression '{condition}', which is not a plain field. The group and its footer were skipped.");
            return;
        }

        var rect = RectOf(header);
        var group = new GroupDefinition
        {
            Name = name,
            Field = field,
            Sort = Attr(header, "SortOrder") switch { "Descending" => GroupSort.Descending, "None" => GroupSort.None, _ => GroupSort.Ascending },
            Header = new Band { HeightMm = Round(rect.H) },
        };
        AddBandFill(group.Header, header, rect.W, state);
        foreach (var child in ObjectsOf(header))
            AddObject(child, rect.X - dataBandX, 0, group.Header.Elements, state);

        foreach (var option in new[] { "KeepTogether", "StartNewPage", "ResetPageNumber", "RepeatOnEveryPage" })
            if (IsTrue(Attr(header, option)))
                state.Warn($"Group band '{name}' uses {option}, which is not supported and was ignored.");

        if (footer is not null)
        {
            var footerRect = RectOf(footer);
            group.Footer = new Band { HeightMm = Round(footerRect.H) };
            AddBandFill(group.Footer, footer, footerRect.W, state);
            foreach (var child in ObjectsOf(footer))
                AddObject(child, footerRect.X - dataBandX, 0, group.Footer.Elements, state);
            foreach (var option in new[] { "StartNewPage", "ResetPageNumber" })
                if (IsTrue(Attr(footer, option)))
                    state.Warn($"Group band '{name}' uses {option} on its footer, which is not supported and was ignored.");
        }

        (repeater.Groups ??= []).Add(group);
    }

    /// <summary>"[Orders.CustomerID]" → "Orders.CustomerID"; null when the expression is anything but one field.</summary>
    private static string? PlainField(string? expression, State state)
    {
        string text = (expression ?? "").Trim();
        if (text.Length < 3 || text[0] != '[' || text[^1] != ']' || text.IndexOf('[', 1) >= 0) return null;
        string path = text[1..^1].Trim();
        return PathPattern().IsMatch(path) ? ResolvePath(path, state) : null;
    }

    // ---------- objects ----------

    private void AddObject(XElement c, double offsetX, double offsetY, List<ReportElement> output, State state)
    {
        string type = c.Name.LocalName;
        string name = Attr(c, "Name") ?? type;
        if (IsFalse(Attr(c, "Visible")))
        {
            state.Info($"Object '{name}' is hidden (Visible = false) and was skipped.");
            return;
        }
        if (IsFalse(Attr(c, "Printable")))
        {
            state.Info($"Object '{name}' is not printable and was skipped.");
            return;
        }

        var rect = RectOf(c);
        double x = Round(offsetX + rect.X), y = Round(offsetY + rect.Y);

        switch (type)
        {
            case "TextObject":
                output.Add(ImportText(c, name, x, y, rect, state));
                break;
            case "PictureObject":
                if (ImportPicture(c, name, x, y, rect, state) is { } picture) output.Add(picture);
                break;
            case "LineObject":
                if (ImportLine(c, name, x, y, state) is { } line) output.Add(line);
                break;
            case "ShapeObject":
                output.Add(ImportShape(c, name, x, y, rect, state));
                break;
            case "BarcodeObject":
                if (ImportBarcode(c, name, x, y, rect, state) is { } barcode) output.Add(barcode);
                break;
            case "ContainerObject":
                foreach (var child in ObjectsOf(c))
                    AddObject(child, x, y, output, state);
                break;
            default:
                state.Warn($"Object '{name}' (type {type}) is not supported and was skipped.");
                break;
        }
    }

    private TextElement ImportText(XElement c, string name, double x, double y, (double X, double Y, double W, double H) rect, State state)
    {
        var text = new TextElement { Name = name, X = x, Y = y, Width = Round(rect.W), Height = Round(rect.H) };

        string source = Attr(c, "Text") ?? "";
        text.Text = IsFalse(Attr(c, "AllowExpressions")) ? EscapeLiteral(source) : ConvertText(source, state, FormatOf(c, state));

        ApplyFont(text, Styled(c, "Font", state), name, state);
        text.Color = ColorHex(Styled(c, "TextFill.Color", state)) ?? "#000000";
        text.FillColor = ColorHex(Styled(c, "Fill.Color", state));
        text.HorizontalAlignment = Attr(c, "HorzAlign") switch { "Center" => HAlign.Center, "Right" => HAlign.Right, _ => HAlign.Left };
        if (Attr(c, "HorzAlign") == "Justify") state.Info("Justified text is aligned to the left.");
        text.VerticalAlignment = Attr(c, "VertAlign") switch { "Center" => VAlign.Middle, "Bottom" => VAlign.Bottom, _ => VAlign.Top };
        text.WordWrap = !IsFalse(Attr(c, "WordWrap"));
        text.CanGrow = IsTrue(Attr(c, "CanGrow"));
        if (IsTrue(Attr(c, "RightToLeft"))) text.Direction = TextDirection.RightToLeft;

        if (double.TryParse(Attr(c, "Angle"), NumberStyles.Float, CultureInfo.InvariantCulture, out var angle) && angle != 0)
        {
            text.Rotation = ((angle % 360) + 360) % 360;
            state.Info($"Text '{name}' is rotated by {angle}°; check that it reads in the same direction.");
        }

        var padding = Numbers(Attr(c, "Padding"));
        text.PaddingMm = Round((padding.Length == 4 ? padding.Average() : (2 + 1 + 2 + 1) / 4.0) / UnitsPerMm);

        ApplyBorder(text, c, state);

        if (c.Element("Highlight") is not null)
            state.Warn($"Text '{name}' has conditional formatting (Highlight), which is not imported.");
        if (!string.IsNullOrEmpty(Attr(c, "Hyperlink.Value")))
            state.Info("Hyperlinks are not imported; the text is shown without a link.");
        if (Attr(c, "TextRenderType") is { } render && !render.Equals("Default", StringComparison.OrdinalIgnoreCase))
            state.Warn($"Text '{name}' uses {render} formatting, which is not rendered; the markup is shown as text.");
        return text;
    }

    private static void ApplyFont(TextElement text, string? font, string elementName, State state)
    {
        text.FontFamily = "Arial";   // FastReport's default font
        text.FontSize = 10;
        if (string.IsNullOrWhiteSpace(font)) return;

        var parts = font.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (parts.Count > 0) text.FontFamily = parts[0];
        if (parts.Count > 1)
        {
            var size = FontSizePattern().Match(parts[1]);
            if (size.Success && double.TryParse(size.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0)
                text.FontSize = Round(size.Groups[2].Value.Equals("px", StringComparison.OrdinalIgnoreCase) ? value * 0.75 : value);
        }
        foreach (var style in parts.Skip(2).Select(p => p.StartsWith("style=", StringComparison.OrdinalIgnoreCase) ? p[6..] : p))
        {
            if (style.Equals("Bold", StringComparison.OrdinalIgnoreCase)) text.Bold = true;
            else if (style.Equals("Italic", StringComparison.OrdinalIgnoreCase)) text.Italic = true;
            else if (style.Contains("Underline", StringComparison.OrdinalIgnoreCase) || style.Contains("Strikeout", StringComparison.OrdinalIgnoreCase))
                state.Warn($"Text '{elementName}' uses {style} font decoration, which is not supported and was omitted.");
        }
    }

    private static void ApplyBorder(TextElement text, XElement c, State state)
    {
        string? lines = Styled(c, "Border.Lines", state);
        if (string.IsNullOrWhiteSpace(lines)) return;

        var sides = BorderSides.None;
        foreach (var side in lines.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            sides |= side switch
            {
                "All" => BorderSides.All,
                "Left" => BorderSides.Left,
                "Top" => BorderSides.Top,
                "Right" => BorderSides.Right,
                "Bottom" => BorderSides.Bottom,
                _ => BorderSides.None,
            };
        }
        text.Borders = sides;
        text.BorderColor = ColorHex(Styled(c, "Border.Color", state)) ?? "#000000";
        if (double.TryParse(Styled(c, "Border.Width", state), NumberStyles.Float, CultureInfo.InvariantCulture, out var width))
            text.BorderWidthMm = Round(Math.Max(0.1, width / UnitsPerMm));
        else
            text.BorderWidthMm = Round(1 / UnitsPerMm);   // FastReport's default border is 1 unit wide
    }

    /// <summary>The number or date format of a text object as an A-Report format string ("C2", "N0", "P1", "d").</summary>
    private static string? FormatOf(XElement c, State state)
    {
        string? kind = Attr(c, "Format");
        if (string.IsNullOrEmpty(kind)) return null;
        int digits = (int)Number(c, "Format.DecimalDigits", 2);
        string? custom = Attr(c, "Format.Format");
        switch (kind)
        {
            case "Currency": return "C" + digits;
            case "Number": return "N" + digits;
            case "Percent": return "P" + digits;
            case "Date": return string.IsNullOrEmpty(custom) ? "d" : custom;
            case "Time": return string.IsNullOrEmpty(custom) ? "t" : custom;
            case "Custom" when !string.IsNullOrEmpty(custom): return custom;
            case "General" or "Boolean" or "Custom": return null;
            default:
                state.Info($"Text format '{kind}' is not converted; the value is shown with the default format.");
                return null;
        }
    }

    private ImageElement? ImportPicture(XElement c, string name, double x, double y, (double X, double Y, double W, double H) rect, State state)
    {
        string? data = Attr(c, "Image");
        if (string.IsNullOrWhiteSpace(data))
        {
            if (!string.IsNullOrWhiteSpace(Attr(c, "DataColumn")))
                state.Warn($"Image '{name}' is bound to the data column '{Attr(c, "DataColumn")}'; add an image with that key at run time (ImageKey).");
            else if (!string.IsNullOrWhiteSpace(Attr(c, "ImageLocation")))
                state.Warn($"Image '{name}' is loaded from '{Attr(c, "ImageLocation")}', which is not imported; embed the picture or supply it at run time.");
            else
                state.Warn($"Image '{name}' has no picture data and was skipped.");
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(data.Trim());
            if (!ImageReader.TryRead(bytes, out _, out var error))
            {
                state.Warn($"Image '{name}' could not be imported: {error}");
                return null;
            }
            if (Number(c, "Angle", 0) != 0) state.Warn($"Image '{name}' is rotated, which is not supported; it was imported unrotated.");
            return new ImageElement
            {
                Name = name, X = x, Y = y, Width = Round(rect.W), Height = Round(rect.H),
                EmbeddedImageBase64 = Convert.ToBase64String(bytes),
                Fit = Attr(c, "SizeMode") == "StretchImage" ? ImageFit.Stretch : ImageFit.Contain,
            };
        }
        catch (FormatException)
        {
            state.Warn($"Image '{name}' has invalid picture data and was skipped.");
            return null;
        }
    }

    private LineElement? ImportLine(XElement c, string name, double x, double y, State state)
    {
        // x and y are already the top left corner of the (normalised) box; only the direction of a diagonal needs the signs
        double w = Number(c, "Width", 0) / UnitsPerMm, h = Number(c, "Height", 0) / UnitsPerMm;
        bool diagonal = IsTrue(Attr(c, "Diagonal"));

        if (!diagonal)
        {
            // a plain line is horizontal when it is wider than high, otherwise vertical
            if (Math.Abs(w) >= Math.Abs(h)) { w = Math.Abs(w); h = 0; }
            else { h = Math.Abs(h); w = 0; }
        }
        else if ((w < 0) != (h < 0) && w != 0 && h != 0)
        {
            state.Warn($"Line '{name}' runs from the bottom left to the top right; A-Report lines only run from the top left to the bottom right, so it was skipped.");
            return null;
        }
        else
        {
            w = Math.Abs(w);
            h = Math.Abs(h);
        }

        if (!string.IsNullOrEmpty(Attr(c, "StartCap.Style")) && Attr(c, "StartCap.Style") != "None"
            || !string.IsNullOrEmpty(Attr(c, "EndCap.Style")) && Attr(c, "EndCap.Style") != "None")
            state.Info($"Line '{name}' has an arrow or other end cap, which is not imported.");

        return new LineElement
        {
            Name = name, X = Round(x), Y = Round(y), Width = Round(w), Height = Round(h),
            StrokeColor = ColorHex(Attr(c, "Border.Color")) ?? "#000000",
            StrokeWidthMm = StrokeWidth(c),
        };
    }

    private static double StrokeWidth(XElement c) =>
        Round(Math.Max(0.1, (double.TryParse(Attr(c, "Border.Width"), NumberStyles.Float, CultureInfo.InvariantCulture, out var width) ? width : 1) / UnitsPerMm));

    private ShapeElement ImportShape(XElement c, string name, double x, double y, (double X, double Y, double W, double H) rect, State state)
    {
        string kind = Attr(c, "Shape") ?? "Rectangle";
        var shape = kind switch
        {
            "RoundRectangle" => ShapeKind.RoundedRectangle,
            "Ellipse" => ShapeKind.Ellipse,
            "Triangle" => ShapeKind.Triangle,
            "Diamond" => ShapeKind.Diamond,
            _ => ShapeKind.Rectangle,
        };
        if (kind != "Rectangle" && shape == ShapeKind.Rectangle) state.Warn($"Shape '{name}' of type {kind} was imported as a rectangle.");

        var result = new ShapeElement
        {
            Name = name, X = x, Y = y, Width = Round(rect.W), Height = Round(rect.H), Shape = shape,
            FillColor = ColorHex(Attr(c, "Fill.Color")),
            StrokeColor = ColorHex(Attr(c, "Border.Color")) ?? (string.Equals(Attr(c, "Border.Color"), "Transparent", StringComparison.OrdinalIgnoreCase) ? null : "#000000"),
            StrokeWidthMm = StrokeWidth(c),
        };
        if (shape == ShapeKind.RoundedRectangle)
        {
            double curve = Number(c, "Curve", 0) / UnitsPerMm;
            double limit = Math.Min(rect.W, rect.H) / 2;
            result.CornerRadiusMm = Round(curve > 0 ? Math.Min(curve, limit) : Math.Min(limit, 3));
        }
        return result;
    }

    private BarcodeElement? ImportBarcode(XElement c, string name, double x, double y, (double X, double Y, double W, double H) rect, State state)
    {
        string kind = Attr(c, "Barcode") ?? "Code39";   // FastReport's default barcode type
        var (symbology, note) = BarcodeSymbologyOf(kind);
        if (note is not null) state.Warn($"Barcode '{name}' {note}");
        if (Number(c, "Angle", 0) != 0) state.Warn($"Barcode '{name}' is rotated, which is not supported; it was imported unrotated.");

        string content = Attr(c, "Text") ?? "";
        if (content.Length == 0 && Attr(c, "DataColumn") is { Length: > 0 } column)
            content = "[" + column + "]";
        bool allowExpressions = !IsFalse(Attr(c, "AllowExpressions"));
        if (content.Length == 0)
        {
            content = SampleContent(symbology);
            allowExpressions = false;
            state.Warn($"Barcode '{name}' has no content; the sample value '{content}' was used. Set its content (a field or a value).");
        }

        return new BarcodeElement
        {
            Name = name, X = x, Y = y, Width = Round(rect.W), Height = Round(rect.H),
            Symbology = symbology,
            Content = allowExpressions ? ConvertText(content, state, null) : EscapeLiteral(content),
            ShowText = !IsFalse(Attr(c, "ShowText")),
            ForeColor = ColorHex(Attr(c, "Barcode.Color")) ?? "#000000",
            BackColor = ColorHex(Attr(c, "Fill.Color")),
            QuietZoneModules = IsFalse(Attr(c, "Barcode.QuietZone")) ? 0 : BarcodeEncoder.DefaultQuietZoneModules(symbology),
        };
    }

    /// <summary>Content that encodes in the symbology, for a barcode that was designed without any.</summary>
    private static string SampleContent(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.Ean13 => "590123412345",
        BarcodeSymbology.Ean8 => "7351353",
        BarcodeSymbology.UpcA => "03600029145",
        BarcodeSymbology.Itf => "123456",
        BarcodeSymbology.Code39 => "ABC-123",
        _ => "12345678",
    };

    /// <summary>Maps a FastReport barcode type to an A-Report symbology. The note is set when the type is only approximated (as Code 128).</summary>
    internal static (BarcodeSymbology Symbology, string? Note) BarcodeSymbologyOf(string kind)
    {
        string key = new string(kind.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return key switch
        {
            "qrcode" => (BarcodeSymbology.QrCode, null),
            "datamatrix" => (BarcodeSymbology.DataMatrix, null),
            "code128" or "code128a" or "code128b" or "code128c" or "code128auto" => (BarcodeSymbology.Code128, null),
            "code39" => (BarcodeSymbology.Code39, null),
            "code39extended" => (BarcodeSymbology.Code39, "is Code 39 Extended; it was imported as standard Code 39, which only holds capital letters, digits and - . space $ / + %."),
            "ean13" => (BarcodeSymbology.Ean13, null),
            "ean8" => (BarcodeSymbology.Ean8, null),
            "upca" => (BarcodeSymbology.UpcA, null),
            "25interleaved" or "itf14" or "interleaved25" => (BarcodeSymbology.Itf, null),
            _ => (BarcodeSymbology.Code128, $"of type {kind} is not supported and was imported as Code 128; check that it still encodes the intended data."),
        };
    }

    // ---------- expressions ----------

    /// <summary>Converts the <c>[expressions]</c> of a FastReport text into A-Report placeholders.</summary>
    private string ConvertText(string text, State state, string? defaultFormat)
    {
        var sb = new StringBuilder();
        var parts = new List<(int Start, int End)>();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '[') continue;
            int depth = 0, j = i;
            for (; j < text.Length; j++)
            {
                if (text[j] == '[') depth++;
                else if (text[j] == ']' && --depth == 0) break;
            }
            if (j >= text.Length) break;   // unbalanced: the rest is plain text
            parts.Add((i, j));
            i = j;
        }

        bool single = parts.Count == 1 && parts[0].Start == 0 && parts[0].End == text.TrimEnd().Length - 1;
        int last = 0;
        foreach (var (start, end) in parts)
        {
            sb.Append(EscapeLiteral(text[last..start]));
            string expression = text[(start + 1)..end].Trim();
            var converted = ConvertExpression(expression, state);
            if (converted is null)
            {
                state.Warn($"The expression [{expression}] cannot be converted automatically and is shown as text; replace it with a field, variable or total.");
                sb.Append(EscapeLiteral(text[start..(end + 1)]));
            }
            else if (converted.Path is not null)
            {
                string path = converted.Path;
                if (single && defaultFormat is not null && !path.Contains(':')) path += ":" + defaultFormat;
                sb.Append('{').Append(path).Append('}');
            }
            else sb.Append(converted.Replacement);
            last = end + 1;
        }
        sb.Append(EscapeLiteral(text[last..]));
        return sb.ToString();
    }

    /// <summary>The result of converting one expression: a placeholder path, or a ready replacement text (for system variables with words).</summary>
    private sealed record Converted(string? Path, string Replacement = "");

    private Converted? ConvertExpression(string expression, State state)
    {
        switch (expression.ToLowerInvariant())
        {
            case "page#" or "page": return new Converted("PageNumber");
            case "totalpages#" or "totalpages": return new Converted("PageCount");
            case "date": return new Converted("Now:d");
            case "time": return new Converted("Now:t");
            case "row#" or "line#": return new Converted("Line");
            case "absrow#" or "absline#":
                state.Info($"[{expression}] counts the rows of the whole report; it was imported as the row number inside the data band.");
                return new Converted("Line");
            case "pagen": return new Converted(null, "Page {PageNumber}");
            case "pagenofm": return new Converted(null, "Page {PageNumber} of {PageCount}");
        }

        if (state.Totals.TryGetValue(expression, out var total)) return ConvertTotal(expression, total, state);

        if (PathPattern().IsMatch(expression))
        {
            var resolved = ResolvePath(expression, state);
            WarnIfThroughRelation(expression, resolved, state);
            return new Converted(resolved);
        }
        return null;
    }

    /// <summary>"Orders.Customers.CompanyName" reads a field of another table through a relation, which A-Report does not have.</summary>
    private static void WarnIfThroughRelation(string expression, string resolved, State state)
    {
        var parts = resolved.Split('.');
        if (parts.Length < 3 || !state.Fields.TryGetValue(parts[0], out var fields) || fields.Contains(string.Join('.', parts[1..]))) return;
        if (fields.Contains(parts[1])) return;   // a field of the row that holds an object
        state.Warn($"The expression [{expression}] reads a field of another table through a data relation ('{parts[1]}'), which is not supported; the row data must contain that value.");
    }

    private Converted? ConvertTotal(string name, TotalInfo total, State state)
    {
        string source = state.BandSources.TryGetValue(total.Evaluator, out var s) ? s : "";
        string function = total.Function;
        switch (function)
        {
            case "Count":
                if (source.Length == 0) break;
                return new Converted($"Count({source})");
            case "Sum" or "Avg" or "Min" or "Max":
                if (total.Path is null)
                {
                    state.Warn($"Total '{name}' ({function}) is calculated from an expression that is not a single field and cannot be converted; it is shown as text.");
                    return new Converted(null, EscapeLiteral("[" + name + "]"));
                }
                return new Converted($"{function}({total.Path})");
        }

        state.Warn($"Total '{name}' ({function}) is not supported (supported: Sum, Avg, Min, Max and Count); it is shown as text.");
        return new Converted(null, EscapeLiteral("[" + name + "]"));
    }

    /// <summary>"Orders.Customer Name" → the data source part is replaced by its canonical (alias) name.</summary>
    private static string ResolvePath(string path, State state)
    {
        int dot = path.IndexOf('.');
        if (dot > 0 && state.Sources.TryGetValue(path[..dot].Trim(), out var canonical))
            return canonical + path[dot..];
        return path;
    }

    private static string EscapeLiteral(string text) => text.Replace("{", "{{").Replace("}", "}}");

    // ---------- styles and helpers ----------

    /// <summary>An attribute of an object, falling back to its named style (unless the style does not apply that kind of property).</summary>
    private static string? Styled(XElement c, string attribute, State state)
    {
        var own = Attr(c, attribute);
        if (own is not null) return own;

        var styleName = Attr(c, "Style");
        if (styleName is null || !state.Styles.TryGetValue(styleName, out var style)) return null;

        string flag = attribute.StartsWith("TextFill", StringComparison.Ordinal) ? "ApplyTextFill"
            : attribute.StartsWith("Fill", StringComparison.Ordinal) ? "ApplyFill"
            : attribute.StartsWith("Border", StringComparison.Ordinal) ? "ApplyBorder"
            : attribute == "Font" ? "ApplyFont" : "";
        if (flag.Length > 0 && IsFalse(Attr(style, flag))) return null;
        return Attr(style, attribute);
    }

    private static string? Attr(XElement e, string name) => e.Attribute(name)?.Value;

    private static double Number(XElement e, string attribute, double fallback) =>
        double.TryParse(Attr(e, attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static double[] Numbers(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        var result = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i])) return [];
        return result;
    }

    /// <summary>Left, Top, Width and Height in millimetres. A negative size (a line drawn backwards) is normalised.</summary>
    private static (double X, double Y, double W, double H) RectOf(XElement e)
    {
        double x = Number(e, "Left", 0), y = Number(e, "Top", 0), w = Number(e, "Width", 0), h = Number(e, "Height", 0);
        if (w < 0) { x += w; w = -w; }
        if (h < 0) { y += h; h = -h; }
        return (x / UnitsPerMm, y / UnitsPerMm, w / UnitsPerMm, h / UnitsPerMm);
    }

    private static bool IsTrue(string? value) => string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    private static bool IsFalse(string? value) => string.Equals(value?.Trim(), "false", StringComparison.OrdinalIgnoreCase);

    private static double Round(double value) => Math.Round(value, 2);

    private static string FirstNonEmpty(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

    /// <summary>Converts a FastReport colour ("Firebrick", "110, 145, 190", "128, 255, 0, 0") to #RRGGBB; null for transparent or none.</summary>
    internal static string? ColorHex(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        if (value.Equals("Transparent", StringComparison.OrdinalIgnoreCase)) return null;
        if (ColorNames.TryGet(value, out var named)) return named;
        if (value.StartsWith('#') && value.Length is 7 or 9) return "#" + value[^6..].ToUpperInvariant();

        var parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length is 3 or 4 && parts.All(p => byte.TryParse(p, out _)))
        {
            if (parts.Length == 4 && byte.Parse(parts[0]) == 0) return null;   // fully transparent
            var rgb = parts.Length == 4 ? parts[1..] : parts;
            return $"#{byte.Parse(rgb[0]):X2}{byte.Parse(rgb[1]):X2}{byte.Parse(rgb[2]):X2}";
        }
        return null;
    }

    // a data column or variable: letters (any script), digits, underscores, spaces and dots; no operators or calls
    [GeneratedRegex(@"^[\p{L}\p{N}_][\p{L}\p{N}_ \.]*$")]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"/\*.*?\*/|//[^\r\n]*", RegexOptions.Singleline)]
    private static partial Regex ScriptComments();

    [GeneratedRegex(@"^\s*using\s+[^;]+;", RegexOptions.Multiline)]
    private static partial Regex ScriptUsings();

    [GeneratedRegex(@"\b(?:namespace|class|struct)\s+[\w\.]+(?:\s*:\s*[\w\.,<>\s]+?)?\s*\{")]
    private static partial Regex ScriptContainers();

    [GeneratedRegex(@"(?:(?:public|private|protected|internal|static|override|virtual|async)\s+)*[\w<>\[\],\.]+\s+(?<name>\w+)\s*\([^)]*\)\s*\{")]
    private static partial Regex ScriptMethod();

    [GeneratedRegex(@"^\s*([0-9]*\.?[0-9]+)\s*(pt|px)?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FontSizePattern();
}
