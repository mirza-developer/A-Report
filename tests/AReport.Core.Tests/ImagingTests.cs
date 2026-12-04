using AReport.Core.Tests.Support;
using AReport.Imaging;

namespace AReport.Core.Tests;

public class ImageReaderTests
{
    private static ReportImage Read(byte[] data)
    {
        Assert.True(ImageReader.TryRead(data, out var image, out var error), error);
        return image!;
    }

    private static string Fail(byte[]? data)
    {
        Assert.False(ImageReader.TryRead(data, out var image, out var error));
        Assert.Null(image);
        return error;
    }

    [Fact]
    public void Reads_rgb_png()
    {
        var image = Read(TestImages.Png(3, 2, 2, (_, _) => [1, 2, 3]));
        Assert.Equal(ImageFormat.Png, image.Format);
        Assert.Equal(3, image.WidthPx);
        Assert.Equal(2, image.HeightPx);
        Assert.Equal(2, image.PngColorType);
        Assert.NotEmpty(image.PngIdat!);
    }

    [Fact]
    public void Reads_gray_and_rgba_png()
    {
        Assert.Equal(0, Read(TestImages.Png(2, 2, 0, (_, _) => [5])).PngColorType);
        Assert.Equal(6, Read(TestImages.Png(2, 2, 6, (_, _) => [1, 2, 3, 4])).PngColorType);
    }

    [Fact]
    public void Reads_palette_png_with_its_palette()
    {
        var image = Read(TestImages.Png(2, 1, 3, (x, _) => [(byte)x], palette: [255, 0, 0, 0, 255, 0]));
        Assert.Equal(3, image.PngColorType);
        Assert.Equal(6, image.PngPalette!.Length);
    }

    [Fact]
    public void Palette_png_without_a_palette_is_rejected() =>
        Assert.Contains("palette", Fail(TestImages.Png(1, 1, 3, (_, _) => [0])));

    [Fact]
    public void Reads_jpeg_dimensions_and_components()
    {
        var rgb = Read(TestImages.Jpeg(640, 480));
        Assert.Equal(ImageFormat.Jpeg, rgb.Format);
        Assert.Equal(640, rgb.WidthPx);
        Assert.Equal(480, rgb.HeightPx);
        Assert.Equal(3, rgb.Components);
        Assert.Equal(1, Read(TestImages.Jpeg(10, 10, 1)).Components);
    }

    [Fact]
    public void Cmyk_jpeg_is_rejected() => Assert.Contains("CMYK", Fail(TestImages.Jpeg(10, 10, 4)));

    [Fact]
    public void Unknown_formats_are_rejected()
    {
        Assert.Contains("Unsupported image format", Fail("RIFF....WEBPVP8 "u8.ToArray()));
        Assert.Contains("Unsupported image format", Fail("II*\0abcdefgh"u8.ToArray()));
        Assert.Contains("empty", Fail([]));
        Assert.Contains("empty", Fail(null));
    }

    private static readonly byte[] Palette = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255];   // red, green, blue, white

    private static void AssertPixels(ReportImage image, int width, int height, Func<int, int, byte[]> expected)
    {
        Assert.Equal(ImageFormat.Png, image.Format);
        Assert.Equal((width, height), (image.WidthPx, image.HeightPx));
        var rgb = TestImages.DecodeRgb(image);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                Assert.Equal(expected(x, y), rgb.AsSpan((y * width + x) * 3, 3).ToArray());
    }

    [Fact]
    public void Reads_a_24_bit_bmp_bottom_up_and_top_down()
    {
        byte[] Colour(int x, int y) => [(byte)(x * 40), (byte)(y * 50), (byte)(x + y)];
        AssertPixels(Read(TestImages.Bmp(5, 3, 24, Colour)), 5, 3, Colour);        // 5 px rows need 1 byte of padding
        AssertPixels(Read(TestImages.Bmp(5, 3, 24, Colour, topDown: true)), 5, 3, Colour);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    public void Reads_palette_bmps(int bitsPerPixel)
    {
        int colours = Math.Min(4, 1 << bitsPerPixel);
        var palette = Palette.Take(colours * 3).ToArray();
        byte[] Index(int x, int y) => [(byte)((x + y) % colours)];
        AssertPixels(Read(TestImages.Bmp(9, 4, bitsPerPixel, Index, palette)), 9, 4, (x, y) => palette.AsSpan(((x + y) % colours) * 3, 3).ToArray());
    }

    [Fact]
    public void A_32_bit_bmp_ignores_the_unused_alpha_byte()
    {
        byte[] Colour(int x, int y) => [200, (byte)(x * 10), (byte)(y * 10)];
        AssertPixels(Read(TestImages.Bmp(3, 3, 32, Colour)), 3, 3, Colour);
    }

    [Fact]
    public void Damaged_or_compressed_bmps_are_rejected_with_a_reason()
    {
        var valid = TestImages.Bmp(4, 4, 24, (_, _) => [1, 2, 3]);
        Assert.Contains("truncated", Fail(valid[..30]));
        Assert.Contains("truncated", Fail(valid[..(valid.Length - 10)]));

        var rle = (byte[])valid.Clone();
        rle[30] = 1;   // BI_RLE8
        Assert.Contains("Compressed", Fail(rle));

        var huge = (byte[])valid.Clone();
        BitConverter.GetBytes(100_000).CopyTo(huge, 18);
        BitConverter.GetBytes(100_000).CopyTo(huge, 22);
        Assert.Contains("dimensions", Fail(huge));
    }

    [Fact]
    public void Reads_a_gif_and_crosses_the_lzw_code_size_boundaries()
    {
        // 64 x 64 with a pattern that does not compress to nothing, so the dictionary grows past 8, 16, ... 512 entries.
        int Index(int x, int y) => (x * 7 + y * 13 + x * y) % 4;
        var image = Read(TestImages.Gif(64, 64, Palette, Index));
        AssertPixels(image, 64, 64, (x, y) => Palette.AsSpan(Index(x, y) * 3, 3).ToArray());
    }

    [Fact]
    public void A_large_gif_that_overflows_the_lzw_dictionary_is_read_correctly()
    {
        int Index(int x, int y) => (int)(((uint)(x * 2654435761u) ^ (uint)(y * 40503u)) >> 7) % 4;
        var image = Read(TestImages.Gif(160, 120, Palette, Index));
        AssertPixels(image, 160, 120, (x, y) => Palette.AsSpan(Index(x, y) * 3, 3).ToArray());
    }

    [Fact]
    public void Interlaced_gif_rows_come_back_in_page_order()
    {
        int Index(int x, int y) => (y * 3 + x) % 4;
        var image = Read(TestImages.Gif(5, 19, Palette, Index, interlaced: true));
        AssertPixels(image, 5, 19, (x, y) => Palette.AsSpan(Index(x, y) * 3, 3).ToArray());
    }

    [Fact]
    public void Transparent_gif_pixels_become_white()
    {
        var image = Read(TestImages.Gif(4, 2, Palette, (x, _) => x, transparentIndex: 1));
        AssertPixels(image, 4, 2, (x, _) => x == 1 ? [255, 255, 255] : Palette.AsSpan(x * 3, 3).ToArray());
    }

    [Fact]
    public void Damaged_gifs_are_rejected_with_a_reason()
    {
        var valid = TestImages.Gif(8, 8, Palette, (x, y) => (x + y) % 4);
        Assert.Contains("truncated", Fail(valid[..10]));
        Assert.Contains("truncated", Fail(valid[..(valid.Length - 12)]));
        Assert.Contains("GIF", Fail("GIF89a......"u8.ToArray()));
    }

    [Fact]
    public void Gif_and_bmp_images_reach_the_pdf_as_png_data()
    {
        var bmp = Read(TestImages.Bmp(2, 2, 24, (_, _) => [9, 9, 9]));
        var gif = Read(TestImages.Gif(2, 2, Palette, (_, _) => 0));
        foreach (var image in new[] { bmp, gif })
        {
            Assert.Equal(2, image.PngColorType);
            Assert.NotEmpty(image.PngIdat!);
            Assert.True(ImageReader.TryRead(image.Data, out _, out _), "the transcoded data is itself a readable PNG");
        }
    }

    [Fact]
    public void Sixteen_bit_png_is_rejected()
    {
        var png = TestImages.Png(1, 1, 2, (_, _) => [1, 2, 3]);
        png[24] = 16; // bit depth byte inside IHDR
        Assert.Contains("bit depth", Fail(png));
    }

    [Fact]
    public void Interlaced_png_is_rejected()
    {
        var png = TestImages.Png(1, 1, 2, (_, _) => [1, 2, 3]);
        png[28] = 1; // interlace byte inside IHDR
        Assert.Contains("Interlaced", Fail(png));
    }

    [Fact]
    public void Truncated_png_is_rejected()
    {
        var png = TestImages.Png(4, 4, 2, (_, _) => [1, 2, 3]);
        Assert.Contains("truncated", Fail(png[..45]));
    }

    [Fact]
    public void Jpeg_without_a_frame_header_is_rejected() =>
        Assert.Contains("frame header", Fail([0xFF, 0xD8, 0xFF, 0xD9, 0x00, 0x00]));
}

public class PngPixelConverterTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Splits_rgba_into_color_and_alpha_for_every_supported_filter(int filter)
    {
        byte[] Pixel(int x, int y) => [(byte)(x * 10 + y), (byte)(x * 20 + 3), (byte)(200 - x - y), (byte)(255 - x * 40 - y * 5)];
        var png = TestImages.Png(4, 3, 6, Pixel, filter);
        Assert.True(ImageReader.TryRead(png, out var image, out var error), error);

        var (rgb, alpha) = PngPixelConverter.SplitRgba(image!);

        Assert.Equal(4 * 3 * 3, rgb.Length);
        Assert.Equal(4 * 3, alpha.Length);
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                var expected = Pixel(x, y);
                int i = y * 4 + x;
                Assert.Equal(expected[0], rgb[i * 3]);
                Assert.Equal(expected[1], rgb[i * 3 + 1]);
                Assert.Equal(expected[2], rgb[i * 3 + 2]);
                Assert.Equal(expected[3], alpha[i]);
            }
        }
    }

    [Fact]
    public void Rejects_non_rgba_images()
    {
        Assert.True(ImageReader.TryRead(TestImages.Png(1, 1, 2, (_, _) => [1, 2, 3]), out var image, out _));
        Assert.Throws<ArgumentException>(() => PngPixelConverter.SplitRgba(image!));
    }
}

public class GifAndBmpInPdfTests
{
    private static readonly byte[] Palette = [255, 0, 0, 0, 0, 255, 255, 255, 255, 0, 0, 0];

    private static string PdfWith(byte[] image, out IReadOnlyList<string> warnings)
    {
        var design = AReport.Core.Tests.Support.TestKit.Design(new AReport.Model.ImageElement
        {
            Name = "Pic", X = 10, Y = 10, Width = 40, Height = 30, EmbeddedImageBase64 = Convert.ToBase64String(image),
        });
        var result = AReport.Core.Tests.Support.TestKit.Service().GenerateAsync(design, new AReport.Data.ReportData()).GetAwaiter().GetResult();
        warnings = result.Warnings;
        return System.Text.Encoding.Latin1.GetString(result.Content);
    }

    [Fact]
    public void A_gif_is_drawn_as_an_image_in_the_pdf_without_warnings()
    {
        var pdf = PdfWith(AReport.Core.Tests.Support.TestImages.Gif(16, 12, Palette, (x, y) => (x + y) % 4), out var warnings);

        Assert.Empty(warnings);
        Assert.Contains("/Subtype /Image", pdf);
        Assert.Contains("/Width 16", pdf);
        Assert.Contains("/Height 12", pdf);
    }

    [Fact]
    public void A_bmp_is_drawn_as_an_image_in_the_pdf_without_warnings()
    {
        var pdf = PdfWith(AReport.Core.Tests.Support.TestImages.Bmp(10, 6, 24, (x, y) => [(byte)(x * 20), (byte)(y * 30), 128]), out var warnings);

        Assert.Empty(warnings);
        Assert.Contains("/Subtype /Image", pdf);
        Assert.Contains("/Width 10", pdf);
        Assert.Contains("/Height 6", pdf);
    }

    [Fact]
    public void A_damaged_gif_is_reported_by_the_checker_on_its_element()
    {
        var valid = AReport.Core.Tests.Support.TestImages.Gif(8, 8, Palette, (x, y) => (x + y) % 4);
        var image = new AReport.Model.ImageElement { Name = "Pic", X = 10, Y = 10, Width = 40, Height = 30, EmbeddedImageBase64 = Convert.ToBase64String(valid[..20]) };

        var result = AReport.Services.ReportServiceFactory.CreateChecker().Check(AReport.Core.Tests.Support.TestKit.Design(image), new AReport.Data.ReportData());

        Assert.Contains(result.Issues, i => i.ElementId == image.Id && i.Message.Contains("GIF"));
    }
}

