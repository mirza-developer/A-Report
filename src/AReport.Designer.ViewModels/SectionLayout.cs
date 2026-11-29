using AReport.Model;

namespace AReport.Designer;

/// <summary>Where a list of elements lives: the body, one of the four page/report bands, or a part of a data band.</summary>
public enum DesignSection { Body, ReportHeader, PageHeader, PageFooter, ReportFooter, RepeaterHeader, RepeaterRow, RepeaterFooter }

public sealed record Container(DesignSection Section, RepeaterElement? Repeater = null)
{
    public static Container Body { get; } = new(DesignSection.Body);

    public bool IsBand => Section is DesignSection.ReportHeader or DesignSection.PageHeader or DesignSection.PageFooter or DesignSection.ReportFooter;

    public string Title => Section switch
    {
        DesignSection.Body => "Body",
        DesignSection.ReportHeader => "Report header",
        DesignSection.PageHeader => "Page header",
        DesignSection.PageFooter => "Page footer",
        DesignSection.ReportFooter => "Report footer",
        DesignSection.RepeaterHeader => $"{Repeater?.Label} · header",
        DesignSection.RepeaterRow => $"{Repeater?.Label} · row",
        _ => $"{Repeater?.Label} · footer",
    };
}

/// <summary>An element together with where its coordinates start (millimetres from the page's top-left corner).</summary>
public sealed record PlacedElement(ReportElement Element, Container Container, double OriginX, double OriginY)
{
    public double X => OriginX + Element.X;
    public double Y => OriginY + Element.Y;
}

/// <summary>
/// Page geometry of the designer: band positions and the origin of every element list. Body elements use page coordinates,
/// band elements are relative to their band, data-band cells are relative to the data band's header, row or footer.
/// </summary>
public static class SectionLayout
{
    public static readonly DesignSection[] Bands = [DesignSection.ReportHeader, DesignSection.PageHeader, DesignSection.PageFooter, DesignSection.ReportFooter];

    public static Band? BandOf(ReportDesign design, DesignSection section) => section switch
    {
        DesignSection.ReportHeader => design.ReportHeader,
        DesignSection.PageHeader => design.PageHeader,
        DesignSection.PageFooter => design.PageFooter,
        DesignSection.ReportFooter => design.ReportFooter,
        _ => null,
    };

    public static void SetBand(ReportDesign design, DesignSection section, Band? band)
    {
        switch (section)
        {
            case DesignSection.ReportHeader: design.ReportHeader = band; break;
            case DesignSection.PageHeader: design.PageHeader = band; break;
            case DesignSection.PageFooter: design.PageFooter = band; break;
            case DesignSection.ReportFooter: design.ReportFooter = band; break;
        }
    }

    /// <summary>Position and size of a band on the page. The report footer is shown above the page footer (at run time it follows the content).</summary>
    public static (double X, double Y, double Width, double Height)? BandRect(ReportDesign design, DesignSection section)
    {
        var band = BandOf(design, section);
        if (band is null) return null;

        var page = design.Page;
        double width = page.WidthMm - page.MarginLeftMm - page.MarginRightMm;
        double pageHeader = design.PageHeader?.HeightMm ?? 0, pageFooter = design.PageFooter?.HeightMm ?? 0;
        double pageFooterTop = page.HeightMm - page.MarginBottomMm - pageFooter;

        double y = section switch
        {
            DesignSection.PageHeader => page.MarginTopMm,
            DesignSection.ReportHeader => page.MarginTopMm + pageHeader,
            DesignSection.PageFooter => pageFooterTop,
            _ => pageFooterTop - band.HeightMm,
        };
        return (page.MarginLeftMm, y, width, band.HeightMm);
    }

    /// <summary>Height of a data band as designed: header + one row + footer.</summary>
    public static double ExtentHeight(RepeaterElement repeater) =>
        repeater.Header.HeightMm + repeater.Row.HeightMm + (repeater.Footer?.HeightMm ?? 0);

    public static List<ReportElement>? ElementsOf(ReportDesign design, Container container) => container.Section switch
    {
        DesignSection.Body => design.Elements,
        DesignSection.RepeaterHeader => container.Repeater?.Header.Elements,
        DesignSection.RepeaterRow => container.Repeater?.Row.Elements,
        DesignSection.RepeaterFooter => container.Repeater?.Footer?.Elements,
        _ => BandOf(design, container.Section)?.Elements,
    };

    /// <summary>The origin of the coordinates of a container's elements.</summary>
    public static (double X, double Y)? OriginOf(ReportDesign design, Container container)
    {
        switch (container.Section)
        {
            case DesignSection.Body:
                return (0, 0);
            case DesignSection.RepeaterHeader or DesignSection.RepeaterRow or DesignSection.RepeaterFooter when container.Repeater is { } rep:
                double offset = container.Section switch
                {
                    DesignSection.RepeaterHeader => 0,
                    DesignSection.RepeaterRow => rep.Header.HeightMm,
                    _ => rep.Header.HeightMm + rep.Row.HeightMm,
                };
                return (rep.X, rep.Y + offset);
            default:
                return BandRect(design, container.Section) is { } r ? (r.X, r.Y) : null;
        }
    }

    /// <summary>Every element in drawing order: band content first, then the body, each data band followed by its cells.</summary>
    public static IEnumerable<PlacedElement> Enumerate(ReportDesign design)
    {
        foreach (var section in Bands)
        {
            var container = new Container(section);
            if (OriginOf(design, container) is not { } origin || BandOf(design, section) is not { } band) continue;
            foreach (var element in band.Elements) yield return new PlacedElement(element, container, origin.X, origin.Y);
        }

        foreach (var element in design.Elements)
        {
            yield return new PlacedElement(element, Container.Body, 0, 0);
            if (element is not RepeaterElement repeater) continue;

            foreach (var part in new[] { DesignSection.RepeaterHeader, DesignSection.RepeaterRow, DesignSection.RepeaterFooter })
            {
                var container = new Container(part, repeater);
                if (ElementsOf(design, container) is not { } cells || OriginOf(design, container) is not { } origin) continue;
                foreach (var cell in cells) yield return new PlacedElement(cell, container, origin.X, origin.Y);
            }
        }
    }

    public static PlacedElement? Find(ReportDesign design, ReportElement element) =>
        Enumerate(design).FirstOrDefault(p => ReferenceEquals(p.Element, element));

    /// <summary>Bounds of an element on the page. A data band's own bounds are its header, row and footer stacked.</summary>
    public static (double X, double Y, double Width, double Height) PageBounds(PlacedElement placed) =>
        placed.Element is RepeaterElement r && placed.Container.Section == DesignSection.Body
            ? (r.X, r.Y, r.Width, ExtentHeight(r))
            : (placed.X, placed.Y, placed.Element.Width, placed.Element.Height);
}
