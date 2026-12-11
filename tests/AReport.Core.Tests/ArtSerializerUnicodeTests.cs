using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AReport.Model;
using AReport.Serialization;

namespace AReport.Core.Tests;

/// <summary>Text in a .art file is written as it is, so Persian (and any other script) stays readable instead of becoming \uXXXX.</summary>
public class ArtSerializerUnicodeTests : IDisposable
{
    private const string Persian = "تاریخ و ساعت تولید گزارش";        // "date and time the report was produced"

    private readonly ArtSerializer _serializer = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "areport-unicode-" + Guid.NewGuid().ToString("N"));

    public ArtSerializerUnicodeTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static ReportDesign PersianDesign() => new()
    {
        Name = "گزارش ثبت",
        Page = PageSettings.A4Landscape(),
        PageHeader = new Band { HeightMm = 10, Elements = [new TextElement { Name = "عنوان", Text = Persian, Direction = TextDirection.RightToLeft, X = 1, Y = 1, Width = 80, Height = 6 }] },
        Elements =
        [
            new TextElement { Name = "متن", Text = "نام: {Customer.Name} — شماره ۱۲۳", X = 10, Y = 20, Width = 80, Height = 8 },
            new BarcodeElement { Name = "کد", Symbology = BarcodeSymbology.Code128, Content = "{کد_محصول}", X = 10, Y = 40, Width = 60, Height = 15 },
            new RepeaterElement
            {
                Name = "ردیف‌ها", DataSource = "محصولات", X = 10, Y = 60, Width = 100,
                Row = new Band { HeightMm = 6, Elements = [new TextElement { Text = "{محصولات.نام}", Width = 50, Height = 6 }] },
                SortBy = [new SortField { Field = "نام", Descending = true }],
                Groups = [new GroupDefinition { Name = "گروه", Field = "دسته", Header = new Band { HeightMm = 6 } }],
            },
        ],
        Dictionary = new ReportDictionary
        {
            Variables = [new VariableDefinition { Name = "شماره_تماس", DefaultValue = "۰۹۱۲", Description = "شماره‌ی تماس گیرنده" }],
            DataSources = [new DataSourceDefinition { Name = "محصولات", Description = "فهرست محصولات", Fields = [new DataFieldDefinition { Name = "نام" }, new DataFieldDefinition { Name = "دسته" }] }],
        },
    };

    private static string Escaped(string json) => Regex.Replace(json, @"[^\x00-\x7F]", m => $"\\u{(int)m.Value[0]:x4}");

    [Fact]
    public void Persian_text_is_written_as_it_is_not_as_escapes()
    {
        var json = _serializer.Serialize(TestDesign(new TextElement { Name = "عنوان", Text = Persian }));

        Assert.Contains(Persian, json);
        Assert.Contains("\"عنوان\"", json);
        Assert.DoesNotContain("\\u06", json);
    }

    private static ReportDesign TestDesign(params ReportElement[] elements) => new() { Name = "Test", Elements = [.. elements] };

    [Fact]
    public void A_design_written_in_persian_has_no_escapes_anywhere_and_round_trips()
    {
        var design = PersianDesign();

        var json = _serializer.Serialize(design);

        Assert.DoesNotContain("\\u", json);                              // names, texts, bands, variables, sources, groups, sort keys: all readable
        foreach (var text in new[] { "گزارش ثبت", Persian, "ردیف‌ها", "شماره‌ی تماس گیرنده", "فهرست محصولات", "{کد_محصول}", "۰۹۱۲" })
            Assert.Contains(text, json);

        var loaded = _serializer.Deserialize(json);
        Assert.Equal(json, _serializer.Serialize(loaded));
        var repeater = Assert.IsType<RepeaterElement>(loaded.Elements[2]);
        Assert.Equal(("ردیف‌ها", "محصولات", "نام"), (repeater.Name, repeater.DataSource, repeater.SortBy![0].Field));
        Assert.Equal("دسته", repeater.Groups![0].Field);
        Assert.Equal(TextDirection.RightToLeft, Assert.IsType<TextElement>(loaded.PageHeader!.Elements[0]).Direction);
    }

    [Fact]
    public async Task Files_are_utf8_without_a_byte_order_mark_and_read_back_exactly()
    {
        var path = Path.Combine(_folder, "persian.art");
        var design = PersianDesign();

        await _serializer.SaveToFileAsync(design, path);

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "no byte order mark");
        var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);      // strictly valid UTF-8
        Assert.Contains(Persian, text);
        Assert.DoesNotContain("\\u06", text);
        Assert.True(bytes.Length < Encoding.ASCII.GetByteCount(Escaped(text)), "the readable file is also shorter than the escaped one");

        var loaded = await _serializer.LoadFromFileAsync(path);
        Assert.Equal(_serializer.Serialize(design), _serializer.Serialize(loaded));
    }

    [Fact]
    public async Task Saving_to_a_stream_and_to_a_string_give_the_same_text()
    {
        var design = PersianDesign();
        using var stream = new MemoryStream();

        await _serializer.SaveAsync(design, stream);

        Assert.Equal(_serializer.Serialize(design), Encoding.UTF8.GetString(stream.ToArray()));
        stream.Position = 0;
        Assert.Equal(Persian, Assert.IsType<TextElement>((await _serializer.LoadAsync(stream)).PageHeader!.Elements[0]).Text);
    }

    [Fact]
    public async Task Files_with_unicode_escapes_from_earlier_versions_still_load_and_are_saved_readable()
    {
        var readable = _serializer.Serialize(PersianDesign());
        var legacy = Escaped(readable);                                   // exactly what the old writer produced
        Assert.Contains("\\u062a", legacy);
        Assert.DoesNotContain(Persian, legacy);

        var fromLegacy = _serializer.Deserialize(legacy);
        Assert.Equal(Persian, Assert.IsType<TextElement>(fromLegacy.PageHeader!.Elements[0]).Text);
        Assert.Equal(readable, _serializer.Serialize(fromLegacy));       // saving it again converts it to the readable form

        var path = Path.Combine(_folder, "legacy.art");
        await File.WriteAllTextAsync(path, legacy, new UTF8Encoding(false));
        var loaded = await _serializer.LoadFromFileAsync(path);
        Assert.Equal(readable, _serializer.Serialize(loaded));
    }

    [Fact]
    public void Upper_and_lower_case_hex_digits_and_a_byte_order_mark_are_accepted_in_old_files()
    {
        var json = _serializer.Serialize(TestDesign(new TextElement { Text = "ا" }));         // U+0627
        foreach (var escape in new[] { "\\u0627", "\\u0627".ToUpperInvariant().Replace("\\U", "\\u") })
        {
            var legacy = "\uFEFF" + json.Replace("ا", escape);
            Assert.Equal("ا", Assert.IsType<TextElement>(Assert.Single(_serializer.Deserialize(legacy).Elements)).Text);
        }
    }

    public static TheoryData<string> TrickyTexts => new()
    {
        "He said \"hi\" and left C:\\temp\\file",
        "line one\nline two\r\n\ttabbed",
        "control \u0001 \u001F char",
        "<b>bold & 'quoted'</b> </script> <!-- -->",
        "emoji 😀 👍🏽 and a flag 🇮🇷",
        "می‌خواهم و نمی‌دانم",                          // zero-width non-joiner (U+200C) is part of Persian spelling
        "right-to-left mark \u200F and left-to-right mark \u200E",
        "digits ۱۲۳۴۵۶۷۸۹۰ ٤٥٦ 123",
        "non-breaking\u00A0space and line separator \u2028 end",
        "accents é ñ ü ß, Cyrillic Привет, Chinese 你好, Hebrew שלום",
        "",
    };

    [Theory]
    [MemberData(nameof(TrickyTexts))]
    public void Any_text_survives_a_round_trip_and_the_file_is_still_valid_json(string text)
    {
        var design = TestDesign(new TextElement { Name = text.Length == 0 ? "empty" : "tricky", Text = text });

        var json = _serializer.Serialize(design);

        using (JsonDocument.Parse(json)) { }                                                      // valid JSON
        Assert.DoesNotContain('\u0001', json);                                                    // control characters are escaped, not written raw
        Assert.Equal(text, Assert.IsType<TextElement>(Assert.Single(_serializer.Deserialize(json).Elements)).Text);
        Assert.Equal(text, Assert.IsType<TextElement>(Assert.Single(_serializer.Deserialize(Escaped(json)).Elements)).Text);   // and through the old escaped form
    }

    [Fact]
    public void Characters_that_json_requires_escaping_still_are()
    {
        var json = _serializer.Serialize(TestDesign(new TextElement { Text = "a\"b\\c\nd\te" }));

        Assert.Contains("a\\\"b\\\\c\\nd\\te", json);
        Assert.DoesNotContain("a\"b", json);
    }

    [Fact]
    public void English_only_designs_are_written_exactly_as_before()
    {
        var json = _serializer.Serialize(TestDesign(new TextElement { Name = "t", Text = "Hello {Name}, total: {Sum(Items.Price):N2}" }));
        Assert.Contains("\"text\": \"Hello {Name}, total: {Sum(Items.Price):N2}\"", json);
    }
}
