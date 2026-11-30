using AReport.Model;
using AReport.Services;

namespace AReport.Designer.Tests;

public class SectionLayoutTests
{
    private static ReportDesign Design()
    {
        var d = new ReportDesign();   // A4, 10 mm margins
        d.PageHeader = new Band { HeightMm = 12, Elements = [new TextElement { X = 1, Y = 2 }] };
        d.ReportHeader = new Band { HeightMm = 20 };
        d.PageFooter = new Band { HeightMm = 8, Elements = [new TextElement { X = 3, Y = 4 }] };
        d.ReportFooter = new Band { HeightMm = 10 };
        return d;
    }

    [Fact]
    public void Bands_are_positioned_between_the_margins()
    {
        var d = Design();
        Assert.Equal((10.0, 10.0, 190.0, 12.0), SectionLayout.BandRect(d, DesignSection.PageHeader));
        Assert.Equal((10.0, 22.0, 190.0, 20.0), SectionLayout.BandRect(d, DesignSection.ReportHeader));
        Assert.Equal((10.0, 279.0, 190.0, 8.0), SectionLayout.BandRect(d, DesignSection.PageFooter));
        Assert.Equal((10.0, 269.0, 190.0, 10.0), SectionLayout.BandRect(d, DesignSection.ReportFooter));   // shown above the page footer
        Assert.Null(SectionLayout.BandRect(new ReportDesign(), DesignSection.PageHeader));
        Assert.Null(SectionLayout.BandRect(d, DesignSection.Body));
    }

    [Fact]
    public void Enumerate_lists_band_content_with_origins_then_the_body()
    {
        var d = Design();
        var body = new TextElement { X = 50, Y = 60 };
        d.Elements.Add(body);

        var placed = SectionLayout.Enumerate(d).ToList();
        Assert.Equal(3, placed.Count);
        Assert.Equal((DesignSection.PageHeader, 11.0, 12.0), (placed[0].Container.Section, placed[0].X, placed[0].Y));
        Assert.Equal((DesignSection.PageFooter, 13.0, 283.0), (placed[1].Container.Section, placed[1].X, placed[1].Y));
        Assert.Equal((DesignSection.Body, 50.0, 60.0), (placed[2].Container.Section, placed[2].X, placed[2].Y));
    }

    [Fact]
    public void Data_band_cells_are_relative_to_their_part_of_the_data_band()
    {
        var repeater = (RepeaterElement)ElementFactory.Create("repeater", 10, 100);
        repeater.Footer = new Band { HeightMm = 6, Elements = [new TextElement { X = 5, Y = 1 }] };
        var d = new ReportDesign { Elements = [repeater] };

        Assert.Equal(21.0, SectionLayout.ExtentHeight(repeater));                    // 8 + 7 + 6
        Assert.Equal((10.0, 100.0), SectionLayout.OriginOf(d, new Container(DesignSection.RepeaterHeader, repeater)));
        Assert.Equal((10.0, 108.0), SectionLayout.OriginOf(d, new Container(DesignSection.RepeaterRow, repeater)));
        Assert.Equal((10.0, 115.0), SectionLayout.OriginOf(d, new Container(DesignSection.RepeaterFooter, repeater)));

        var cells = SectionLayout.Enumerate(d).ToList();
        Assert.Equal(1 + 3 + 3 + 1, cells.Count);                                   // the data band, 3 header cells, 3 row cells, 1 footer cell
        Assert.Same(repeater, cells[0].Element);
        Assert.Equal((10.0, 108.0), (cells[4].OriginX, cells[4].OriginY));
        var bounds = SectionLayout.PageBounds(cells[0]);
        Assert.Equal((10.0, 100.0, 190.0, 21.0), bounds);                           // the data band's own box is its parts stacked
    }

    [Fact]
    public void Elements_can_be_found_wherever_they_live_and_lists_resolve_by_container()
    {
        var d = Design();
        var header = (TextElement)d.PageHeader!.Elements[0];
        var found = SectionLayout.Find(d, header)!;
        Assert.Equal(DesignSection.PageHeader, found.Container.Section);
        Assert.Same(d.PageHeader.Elements, SectionLayout.ElementsOf(d, found.Container));
        Assert.Same(d.Elements, SectionLayout.ElementsOf(d, Container.Body));
        Assert.Null(SectionLayout.Find(d, new TextElement()));
        Assert.Null(SectionLayout.ElementsOf(new ReportDesign(), new Container(DesignSection.PageHeader)));
        Assert.Null(SectionLayout.ElementsOf(d, new Container(DesignSection.RepeaterFooter, new RepeaterElement())));
    }

    [Fact]
    public void Container_titles_read_well()
    {
        Assert.Equal("Page header", new Container(DesignSection.PageHeader).Title);
        Assert.Equal("Body", Container.Body.Title);
        Assert.Equal("Lines · row", new Container(DesignSection.RepeaterRow, new RepeaterElement { Name = "Lines" }).Title);
        Assert.True(new Container(DesignSection.ReportFooter).IsBand);
        Assert.False(Container.Body.IsBand);
    }
}

public class DesignerSectionsTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public DesignerSectionsTests() => _vm = new DesignerViewModel(_shell);

    public void Dispose() => _shell.Dispose();

    private BandRow Row(DesignSection s) => _vm.Bands.Single(b => b.Section == s);

    [Fact]
    public void Data_band_footer_can_be_added_edited_removed_and_undone()
    {
        _vm.AddElement("repeater");
        var repeater = Assert.IsType<RepeaterElement>(_vm.SelectedElement);
        Assert.False(_vm.HasRepeaterFooter);
        _vm.RepeaterRowHeightText = "9";
        Assert.Equal(9, repeater.Row.HeightMm);
        _vm.Undo();
        repeater = Assert.IsType<RepeaterElement>(_vm.Design.Elements[0]);
        Assert.Equal(7, repeater.Row.HeightMm);
        _vm.RepeaterRowHeightText = "-1";
        Assert.Equal(7, repeater.Row.HeightMm);
        Assert.StartsWith("Error:", _vm.Status);

        _vm.ToggleRepeaterFooterCommand.Execute(null);
        Assert.True(_vm.HasRepeaterFooter);
        _vm.ActivateRepeaterPartCommand.Execute(nameof(DesignSection.RepeaterFooter));
        Assert.Equal(DesignSection.RepeaterFooter, _vm.ActiveContainer.Section);
        _vm.AddElement("text");
        Assert.Single(repeater.Footer!.Elements);

        _vm.ToggleRepeaterFooterCommand.Execute(null);
        Assert.Null(repeater.Footer);
        Assert.Null(_vm.SelectedElement);
        Assert.Equal(DesignSection.RepeaterRow, _vm.ActiveContainer.Section);

        _vm.Undo();
        Assert.Single(Assert.IsType<RepeaterElement>(_vm.Design.Elements[0]).Footer!.Elements);
    }

    [Fact]
    public void Body_can_be_explicitly_reselected_after_editing_a_band()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        _vm.ActivateBodyCommand.Execute(null);
        Assert.Equal(DesignSection.Body, _vm.ActiveContainer.Section);
        Assert.True(_vm.ActiveContainerTitle.Contains("body", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Starts_with_no_bands_and_one_row_per_band()
    {
        Assert.Equal(4, _vm.Bands.Count);
        Assert.All(_vm.Bands, b => Assert.False(b.IsEnabled));
        Assert.Equal("Adding to: body", _vm.ActiveContainerTitle);
    }

    [Fact]
    public void Switching_a_band_on_creates_it_with_a_default_height_and_makes_it_the_target()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        Assert.Equal(15, _vm.Design.PageHeader!.HeightMm);
        Assert.True(Row(DesignSection.PageHeader).IsActive);
        Assert.Equal("Adding to: page header", _vm.ActiveContainerTitle);
        Assert.True(_vm.IsDirty);

        Row(DesignSection.ReportFooter).IsEnabled = true;
        Row(DesignSection.PageFooter).IsEnabled = true;
        Row(DesignSection.ReportHeader).IsEnabled = true;
        Assert.Equal((30.0, 10.0, 20.0), (_vm.Design.ReportHeader!.HeightMm, _vm.Design.PageFooter!.HeightMm, _vm.Design.ReportFooter!.HeightMm));
    }

    [Fact]
    public void Switching_a_band_off_removes_it_and_returns_to_the_body()
    {
        Row(DesignSection.PageFooter).IsEnabled = true;
        var text = _vm.Design.PageFooter!;
        _vm.AddElement("text");
        Assert.NotNull(_vm.SelectedElement);

        Row(DesignSection.PageFooter).IsEnabled = false;
        Assert.Null(_vm.Design.PageFooter);
        Assert.Null(_vm.SelectedElement);                       // its content went with it
        Assert.Equal(DesignSection.Body, _vm.ActiveContainer.Section);
        Assert.NotNull(text);
    }

    [Fact]
    public void Band_changes_are_undoable()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        Row(DesignSection.PageHeader).HeightText = "22";
        Assert.Equal(22, _vm.Design.PageHeader!.HeightMm);

        _vm.Undo();
        Assert.Equal(15, _vm.Design.PageHeader!.HeightMm);
        Assert.True(Row(DesignSection.PageHeader).IsEnabled);
        _vm.Undo();
        Assert.Null(_vm.Design.PageHeader);
        Assert.False(Row(DesignSection.PageHeader).IsEnabled);
        Assert.Equal(DesignSection.Body, _vm.ActiveContainer.Section);
    }

    [Fact]
    public void An_invalid_height_is_refused_with_a_message()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        Row(DesignSection.PageHeader).HeightText = "-3";
        Assert.Equal(15, _vm.Design.PageHeader!.HeightMm);
        Assert.StartsWith("Error", _vm.Status);
        Row(DesignSection.PageHeader).HeightText = "abc";
        Assert.Equal(15, _vm.Design.PageHeader.HeightMm);
        Row(DesignSection.PageHeader).HeightText = "1000";
        Assert.Equal(15, _vm.Design.PageHeader.HeightMm);
    }

    [Fact]
    public void New_elements_go_into_the_active_band_with_band_relative_positions()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        _vm.AddElement("text");

        var element = Assert.Single(_vm.Design.PageHeader!.Elements);
        Assert.Empty(_vm.Design.Elements);
        Assert.Equal((2.0, 1.0), (element.X, element.Y));
        Assert.Same(element, _vm.SelectedElement);
    }

    [Fact]
    public void Tables_and_data_bands_always_go_to_the_body()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        _vm.AddElement("table");
        _vm.AddElement("repeater");
        Assert.Equal(2, _vm.Design.Elements.Count);
        Assert.Empty(_vm.Design.PageHeader!.Elements);
    }

    [Fact]
    public void Selecting_an_element_makes_its_section_the_target()
    {
        Row(DesignSection.PageFooter).IsEnabled = true;
        _vm.AddElement("text");                          // in the page footer
        _vm.Activate(Container.Body);
        _vm.AddElement("rectangle");                     // in the body
        Assert.Single(_vm.Design.Elements);

        _vm.Select(_vm.Design.PageFooter!.Elements[0]);
        Assert.Equal(DesignSection.PageFooter, _vm.ActiveContainer.Section);
        Assert.True(Row(DesignSection.PageFooter).IsActive);
        _vm.Select(_vm.Design.Elements[0]);
        Assert.Equal(DesignSection.Body, _vm.ActiveContainer.Section);
    }

    [Fact]
    public void Activating_a_band_that_is_off_does_nothing()
    {
        _vm.Activate(new Container(DesignSection.ReportHeader));
        Assert.Equal(DesignSection.Body, _vm.ActiveContainer.Section);
        Assert.False(Row(DesignSection.ReportHeader).ActivateCommand.CanExecute(null));
    }

    [Fact]
    public void Cells_are_added_to_the_row_of_the_selected_data_band()
    {
        _vm.AddElement("repeater");
        var repeater = (RepeaterElement)_vm.SelectedElement!;
        Assert.Equal(DesignSection.RepeaterRow, _vm.ActiveContainer.Section);
        Assert.Equal("Adding to: data band · row", _vm.ActiveContainerTitle);

        _vm.AddElement("text");
        Assert.Equal(4, repeater.Row.Elements.Count);
        Assert.Equal(3, repeater.Header.Elements.Count);

        _vm.Activate(new Container(DesignSection.RepeaterHeader, repeater));
        _vm.AddElement("text");
        Assert.Equal(4, repeater.Header.Elements.Count);
    }

    [Fact]
    public void Delete_duplicate_and_reorder_work_inside_bands_and_data_bands()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        _vm.AddElement("text");
        _vm.AddElement("line");
        var band = _vm.Design.PageHeader!;
        var text = band.Elements[0];

        _vm.Select(text);
        _vm.BringToFrontCommand.Execute(null);
        Assert.Same(text, band.Elements[^1]);
        _vm.SendToBackCommand.Execute(null);
        Assert.Same(text, band.Elements[0]);

        _vm.DuplicateSelected();
        Assert.Equal(3, band.Elements.Count);
        Assert.Empty(_vm.Design.Elements);

        _vm.DeleteSelected();
        Assert.Equal(2, band.Elements.Count);

        _vm.AddElement("repeater");
        var repeater = (RepeaterElement)_vm.SelectedElement!;
        var cell = repeater.Row.Elements[0];
        _vm.Select(cell);
        _vm.DeleteSelected();
        Assert.Equal(2, repeater.Row.Elements.Count);
        Assert.Contains(repeater, _vm.Design.Elements);
    }

    [Fact]
    public void Page_coordinates_are_converted_to_band_and_cell_coordinates()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        _vm.AddElement("rectangle");
        var inBand = _vm.SelectedElement!;
        _vm.BeginEdit();
        _vm.ApplyPageGeometry(inBand, 30, 14, 20, 8);           // the header band starts at (10, 10)
        _vm.EndEdit();
        Assert.Equal((20.0, 4.0, 20.0, 8.0), (inBand.X, inBand.Y, inBand.Width, inBand.Height));

        _vm.AddElement("repeater");
        var repeater = (RepeaterElement)_vm.SelectedElement!;
        var cell = repeater.Row.Elements[0];
        _vm.BeginEdit();
        _vm.ApplyPageGeometry(cell, repeater.X + 5, repeater.Y + repeater.Header.HeightMm + 1, 50, 7);
        _vm.EndEdit();
        Assert.Equal((5.0, 1.0), (cell.X, cell.Y));

        double height = repeater.Height;
        _vm.BeginEdit();
        _vm.ApplyPageGeometry(repeater, 40, 90, 150, 999);      // a data band cannot be resized in height directly
        _vm.EndEdit();
        Assert.Equal((40.0, 90.0, 150.0, height), (repeater.X, repeater.Y, repeater.Width, repeater.Height));
    }

    [Fact]
    public void Undo_keeps_the_selection_even_for_band_elements()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        _vm.AddElement("text");
        var id = _vm.SelectedElement!.Id;
        _vm.Nudge(3, 0);
        _vm.Undo();
        Assert.Equal(id, _vm.SelectedElement!.Id);
        Assert.Equal(DesignSection.PageHeader, _vm.ActiveContainer.Section);
    }

    [Fact]
    public void Sections_survive_saving_and_opening()
    {
        Row(DesignSection.PageHeader).IsEnabled = true;
        _vm.AddElement("text");
        Row(DesignSection.ReportFooter).IsEnabled = true;
        _shell.SaveAnswers.Enqueue(_shell.Path_("s.art"));
        _vm.SaveAsync(false).GetAwaiter().GetResult();

        var other = new DesignerViewModel(_shell);
        other.OpenFile(_shell.Path_("s.art"));
        Assert.Single(other.Design.PageHeader!.Elements);
        Assert.NotNull(other.Design.ReportFooter);
        Assert.True(other.Bands.Single(b => b.Section == DesignSection.PageHeader).IsEnabled);
        Assert.Equal(DesignSection.Body, other.ActiveContainer.Section);
    }
}

public class DesignerDictionaryAndImportTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public DesignerDictionaryAndImportTests() => _vm = new DesignerViewModel(_shell);

    public void Dispose() => _shell.Dispose();

    private static ReportDictionary Dictionary()
    {
        var d = new ReportDictionary();
        d.Variables.Add(new VariableDefinition { Name = "Company" });
        d.DataSources.Add(new DataSourceDefinition
        {
            Name = "Items",
            Fields = [new DataFieldDefinition { Name = "Name" }, new DataFieldDefinition { Name = "Amount", Type = VariableType.Number }],
        });
        return d;
    }

    [Fact]
    public void Editing_the_dictionary_is_one_undoable_step_and_fills_the_placeholder_list()
    {
        _shell.DictionaryEditor = _ => Dictionary();
        _vm.EditDictionaryCommand.Execute(null);

        Assert.True(_vm.IsDirty);
        Assert.Equal("Dictionary updated", _vm.Status);
        var items = _vm.DictionaryItems.Select(i => (i.Group, i.Display, i.Placeholder)).ToList();
        Assert.Contains(("Variables", "Company", "{Company}"), items);
        Assert.Contains(("Items", "Name", "{Items.Name}"), items);
        Assert.Contains(("Totals", "Sum(Items.Amount)", "{Sum(Items.Amount):N2}"), items);
        Assert.Contains(("Totals", "Count(Items)", "{Count(Items)}"), items);
        Assert.DoesNotContain(items, i => i.Display == "Sum(Items.Name)");          // only numeric fields get totals
        Assert.Contains(("System", "Page number", "{PageNumber}"), items);

        _vm.Undo();
        Assert.Empty(_vm.Design.Dictionary.Variables);
        Assert.DoesNotContain(_vm.DictionaryItems, i => i.Group == "Variables");
        Assert.Contains(_vm.DictionaryItems, i => i.Group == "System");           // built-ins are always there
    }

    [Fact]
    public void Cancelling_the_dictionary_dialog_changes_nothing()
    {
        _vm.EditDictionaryCommand.Execute(null);
        Assert.False(_vm.IsDirty);
    }

    [Fact]
    public void Placeholders_are_inserted_into_the_selected_text_or_barcode()
    {
        _vm.AddElement("text");
        Assert.True(_vm.InsertPlaceholder("{Company}"));
        Assert.Equal("{Company}", ((TextElement)_vm.SelectedElement!).Text);       // replaces the default "Text"
        _vm.InsertPlaceholder(" {PageNumber}");
        Assert.Equal("{Company} {PageNumber}", ((TextElement)_vm.SelectedElement!).Text);

        _vm.AddElement("barcode-qr");
        _vm.InsertPlaceholder("{Invoice}");
        Assert.Equal("{Invoice}", ((BarcodeElement)_vm.SelectedElement!).Content);

        _vm.Undo();
        Assert.Equal("{Code}", ((BarcodeElement)_vm.SelectedElement!).Content);
    }

    [Fact]
    public void Inserting_with_nothing_suitable_selected_explains_itself()
    {
        _vm.AddElement("rectangle");
        Assert.False(_vm.InsertPlaceholder("{X}"));
        Assert.Equal("Select a text or barcode element first.", _vm.Status);
    }

    private const string Mrt = """
        <?xml version="1.0" encoding="utf-8" standalone="yes"?>
        <StiSerializer version="1.02"><ReportName>Delivery</ReportName><ReportUnit>Inches</ReportUnit>
          <Pages isList="true" count="1"><Page1 Ref="2" type="Page" isKey="true">
            <Components isList="true" count="2">
              <PageHeaderBand1 Ref="3" type="PageHeaderBand" isKey="true"><ClientRectangle>0,0,7.49,0.5</ClientRectangle><Name>PageHeaderBand1</Name>
                <Components isList="true" count="1"><Text1 Ref="4" type="Text" isKey="true"><ClientRectangle>0,0,2,0.4</ClientRectangle><Name>Text1</Name><Text>Hi {PageNumber}</Text></Text1></Components></PageHeaderBand1>
              <Chart1 Ref="5" type="Chart" isKey="true"><ClientRectangle>0,1,2,2</ClientRectangle><Name>Chart1</Name></Chart1>
            </Components>
            <Margins>0.39,0.39,0.39,0.39</Margins><Name>Page1</Name><PageHeight>11.69</PageHeight><PageWidth>8.27</PageWidth>
          </Page1></Pages></StiSerializer>
        """;

    [Fact]
    public void Importing_a_stimulsoft_report_loads_it_as_an_unsaved_design_and_shows_the_report()
    {
        var path = _shell.Path_("Delivery.mrt");
        File.WriteAllText(path, Mrt);
        _shell.OpenAnswers.Enqueue(path);

        _vm.ImportStimulsoftCommand.Execute(null);

        Assert.Equal("Delivery", _vm.Design.Name);
        Assert.Null(_vm.FilePath);                              // saving asks for a new .art file
        Assert.True(_vm.IsDirty);
        Assert.Equal("Hi {PageNumber}", Assert.IsType<TextElement>(Assert.Single(_vm.Design.PageHeader!.Elements)).Text);
        Assert.True(_vm.Bands.Single(b => b.Section == DesignSection.PageHeader).IsEnabled);

        var report = Assert.Single(_shell.ImportReports);
        Assert.Contains(report.Messages, m => m.Text.Contains("Chart1"));
        Assert.Same(report, _vm.LastImport);
        Assert.Contains("1 warning", _vm.Status);
        Assert.False(_vm.UndoCommand.CanExecute(null));          // history starts fresh
    }

    [Fact]
    public void Import_problems_are_reported_as_errors()
    {
        var bad = _shell.Path_("bad.mrt");
        File.WriteAllText(bad, "<html/>");
        _vm.ImportFile(bad);
        Assert.StartsWith("Error: cannot import", Assert.Single(_shell.Errors).Title);

        _vm.ImportFile(_shell.Path_("missing.mrt"));
        Assert.Equal(2, _shell.Errors.Count);
        Assert.Empty(_shell.ImportReports);
    }

    [Fact]
    public void Importing_respects_unsaved_changes_and_a_cancelled_picker()
    {
        _vm.AddElement("text");
        _shell.ConfirmDiscardAnswer = false;
        _shell.OpenAnswers.Enqueue(_shell.Path_("x.mrt"));
        _vm.ImportStimulsoftCommand.Execute(null);
        Assert.Single(_shell.OpenAnswers);                      // the picker was never shown

        _shell.ConfirmDiscardAnswer = true;
        _shell.OpenAnswers.Clear();
        _shell.OpenAnswers.Enqueue(null);
        _vm.ImportStimulsoftCommand.Execute(null);
        Assert.Single(_vm.Design.Elements);
    }
}

public class DesignerFormatBarTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public DesignerFormatBarTests() => _vm = new DesignerViewModel(_shell, null, () => ["Helvetica", "Tahoma", "IRANSans"]);

    public void Dispose() => _shell.Dispose();

    private TextElement Text()
    {
        _vm.AddElement("text");
        return (TextElement)_vm.SelectedElement!;
    }

    [Fact]
    public void The_bar_is_only_active_for_text()
    {
        Assert.False(_vm.HasTextSelection);
        Assert.False(_vm.SetAlignmentCommand.CanExecute("Left"));
        Text();
        Assert.True(_vm.HasTextSelection);
        Assert.True(_vm.SetAlignmentCommand.CanExecute("Left"));
        _vm.AddElement("rectangle");
        Assert.False(_vm.HasTextSelection);
        Assert.Equal("", _vm.FontFamilyText);
    }

    [Fact]
    public void Font_family_size_bold_and_italic_write_through_and_are_undoable()
    {
        var text = Text();
        _vm.FontFamilyText = "IRANSans";
        _vm.FontSizeText = "14.5";
        _vm.IsBold = true;
        _vm.IsItalic = true;

        Assert.Equal(("IRANSans", 14.5, true, true), (text.FontFamily, text.FontSize, text.Bold, text.Italic));
        Assert.Equal(("IRANSans", "14.5", true, true), (_vm.FontFamilyText, _vm.FontSizeText, _vm.IsBold, _vm.IsItalic));
        _vm.Undo();
        Assert.False(((TextElement)_vm.SelectedElement!).Italic);
        Assert.Equal(new[] { "Helvetica", "Tahoma", "IRANSans" }, _vm.FontFamilies);
    }

    [Fact]
    public void Invalid_sizes_and_empty_families_are_ignored()
    {
        var text = Text();
        _vm.FontSizeText = "abc";
        _vm.FontSizeText = "-4";
        _vm.FontSizeText = "9999";
        _vm.FontFamilyText = "  ";
        Assert.Equal((10.0, "Helvetica"), (text.FontSize, text.FontFamily));
    }

    [Fact]
    public void Right_to_left_switches_the_direction_and_flips_a_left_alignment()
    {
        var text = Text();
        _vm.IsRtl = true;
        Assert.Equal((TextDirection.RightToLeft, HAlign.Right), (text.Direction, text.HorizontalAlignment));
        Assert.True(_vm.IsRtl);

        _vm.IsRtl = false;
        Assert.Equal((TextDirection.Auto, HAlign.Left), (text.Direction, text.HorizontalAlignment));

        _vm.SetAlignment("center");
        _vm.IsRtl = true;
        Assert.Equal(HAlign.Center, text.HorizontalAlignment);                   // only left alignment is flipped
        _vm.SetAlignmentCommand.Execute("Right");
        Assert.Equal(HAlign.Right, text.HorizontalAlignment);
        Assert.Equal(HAlign.Right, _vm.Alignment);
    }

    [Fact]
    public void Changes_made_in_the_properties_panel_reach_the_bar()
    {
        Text();
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _vm.Properties.Single(r => r.Name == "Bold").IsChecked = true;
        Assert.True(_vm.IsBold);
        Assert.Contains("IsBold", changed);
    }

    [Fact]
    public void The_font_row_offers_the_installed_families_and_text_properties_get_extra_rows()
    {
        Text();
        var font = _vm.Properties.Single(r => r.Name == "FontFamily");
        Assert.Equal(RowKind.Font, font.Kind);
        Assert.True(font.IsFont);
        Assert.Equal(new[] { "Helvetica", "Tahoma", "IRANSans" }, font.Choices);
        font.Text = "Tahoma";
        Assert.Equal("Tahoma", _vm.FontFamilyText);
    }
}

public class DesignerPropertyRowV2Tests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerViewModel _vm;

    public DesignerPropertyRowV2Tests() => _vm = new DesignerViewModel(_shell);

    public void Dispose() => _shell.Dispose();

    [Fact]
    public void Border_sides_are_edited_as_a_list_of_names()
    {
        _vm.AddElement("text");
        var row = _vm.Properties.Single(r => r.Name == "Borders");
        Assert.Equal(RowKind.Text, row.Kind);

        row.Text = "Left, Bottom";
        Assert.Equal(BorderSides.Left | BorderSides.Bottom, ((TextElement)_vm.SelectedElement!).Borders);
        Assert.False(row.HasError);

        row.Text = "all";
        Assert.Equal(BorderSides.All, ((TextElement)_vm.SelectedElement).Borders);

        row.Text = "Diagonal";
        Assert.True(row.HasError);
        Assert.Equal("Use None, All, or a list such as Left, Bottom.", row.Error);
        Assert.Equal(BorderSides.All, ((TextElement)_vm.SelectedElement).Borders);

        row.Text = "None";
        Assert.Equal(BorderSides.None, ((TextElement)_vm.SelectedElement).Borders);
    }

    [Fact]
    public void New_text_properties_have_the_right_editors()
    {
        _vm.AddElement("text");
        Assert.Equal(RowKind.Choice, _vm.Properties.Single(r => r.Name == "Direction").Kind);
        Assert.Equal(new[] { "Auto", "LeftToRight", "RightToLeft" }, _vm.Properties.Single(r => r.Name == "Direction").Choices);
        Assert.Equal(RowKind.Choice, _vm.Properties.Single(r => r.Name == "Digits").Kind);
        Assert.Equal(RowKind.Number, _vm.Properties.Single(r => r.Name == "Rotation").Kind);
        Assert.Equal(RowKind.Color, _vm.Properties.Single(r => r.Name == "FillColor").Kind);
        Assert.Equal(RowKind.Toggle, _vm.Properties.Single(r => r.Name == "CanGrow").Kind);
    }

    [Fact]
    public void Data_bands_do_not_list_their_sections_as_properties_and_barcodes_and_shapes_do_show_theirs()
    {
        _vm.AddElement("repeater");
        var names = _vm.Properties.Select(r => r.Name).ToList();
        Assert.DoesNotContain("Header", names);
        Assert.DoesNotContain("Row", names);
        Assert.DoesNotContain("Footer", names);
        Assert.Contains("DataSource", names);
        Assert.Contains("ZebraColor", names);

        _vm.AddElement("barcode-qr");
        Assert.Contains(_vm.Properties, r => r.Name == "ErrorCorrection");
        Assert.Contains(_vm.Properties, r => r.Name == "QuietZoneModules");

        _vm.AddElement("shape-star");
        Assert.Equal(RowKind.Choice, _vm.Properties.Single(r => r.Name == "Shape").Kind);
        _vm.Properties.Single(r => r.Name == "Shape").SelectedChoice = "Hexagon";
        Assert.Equal(ShapeKind.Hexagon, ((ShapeElement)_vm.SelectedElement!).Shape);
    }

    [Fact]
    public void Colour_presets_are_valid_colours()
    {
        Assert.True(PropertyRow.ColorPresets.Count >= 12);
        Assert.All(PropertyRow.ColorPresets, c => Assert.True(RgbColor.TryParse(c, out _), c));
    }
}

public class ElementFactoryV2Tests
{
    [Fact]
    public void Creates_every_kind_it_advertises()
    {
        foreach (var kind in ElementFactory.Kinds) Assert.NotNull(ElementFactory.Create(kind, 1, 2));
        Assert.Contains("shape-ellipse", ElementFactory.Kinds);
        Assert.Contains("barcode-code128", ElementFactory.Kinds);
        Assert.Equal(Enum.GetValues<ShapeKind>().Length, ElementFactory.Kinds.Count(k => k.StartsWith("shape-")));
    }

    [Fact]
    public void Shapes_and_barcodes_get_sensible_defaults()
    {
        var star = Assert.IsType<ShapeElement>(ElementFactory.Create("shape-star", 5, 6));
        Assert.Equal((ShapeKind.Star, 5.0, 6.0, null), (star.Shape, star.X, star.Y, star.FillColor));
        Assert.Equal(BarcodeSymbology.DataMatrix, ((BarcodeElement)ElementFactory.Create("barcode-datamatrix", 0, 0)).Symbology);
        var code128 = (BarcodeElement)ElementFactory.Create("barcode-code128", 0, 0);
        Assert.True(code128.Width > code128.Height);
        Assert.Throws<ArgumentOutOfRangeException>(() => ElementFactory.Create("shape-blob", 0, 0));
    }

    [Fact]
    public void A_new_data_band_is_valid_and_renders()
    {
        var design = new ReportDesign { Elements = [ElementFactory.Create("repeater", 10, 50)] };
        Assert.Empty(new DesignValidator().Validate(design));
        var result = ReportServiceFactory.Create().GenerateAsync(design, AReport.Data.SampleData.CreateFor(design)).GetAwaiter().GetResult();
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Body_only_kinds_are_recognised()
    {
        Assert.True(ElementFactory.IsBodyOnly("table"));
        Assert.True(ElementFactory.IsBodyOnly("repeater"));
        Assert.False(ElementFactory.IsBodyOnly("text"));
    }
}

public class DesignerZoomFitTests : IDisposable
{
    private readonly FakeShell _shell = new();

    public void Dispose() => _shell.Dispose();

    [Fact]
    public void Zoom_to_fit_shows_the_whole_page()
    {
        var vm = new DesignerViewModel(_shell);
        vm.ZoomFit(1000, 800);
        double mmToDip = 96.0 / 25.4;
        Assert.True(vm.Zoom * 297 * mmToDip <= 800 - 48 + 0.5);        // the page height is the limit in this viewport
        Assert.True(vm.Zoom * 210 * mmToDip <= 1000 - 48 + 0.5);
        Assert.InRange(vm.Zoom, DesignerViewModel.MinZoom, DesignerViewModel.MaxZoom);

        vm.ZoomFit(0, 0);                                               // a collapsed viewport must not break the zoom
        Assert.InRange(vm.Zoom, DesignerViewModel.MinZoom, DesignerViewModel.MaxZoom);
    }
}
