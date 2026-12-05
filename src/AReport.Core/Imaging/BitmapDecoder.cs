using System.Buffers.Binary;

namespace AReport.Imaging;

/// <summary>Decodes uncompressed Windows BMP files (1, 4, 8, 16, 24 and 32 bits per pixel) to RGB. Transparency is composed on white.</summary>
internal static class BitmapDecoder
{
    private const int MaxPixels = 50_000_000;

    public static bool IsBmp(ReadOnlySpan<byte> data) => data.Length >= 2 && data[0] == (byte)'B' && data[1] == (byte)'M';

    public static bool TryDecode(byte[] data, out int width, out int height, out byte[] rgb, out string error)
    {
        width = height = 0;
        rgb = [];
        error = "";

        if (data.Length < 26)
        {
            error = "The BMP file is truncated.";
            return false;
        }

        uint pixelOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(10, 4));
        int headerSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(14, 4));
        int bitsPerPixel, compression = 0, colorsUsed = 0;
        bool topDown = false;
        int w, h;

        if (headerSize == 12)   // OS/2 BITMAPCOREHEADER
        {
            w = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(18, 2));
            h = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(20, 2));
            bitsPerPixel = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(24, 2));
        }
        else if (headerSize >= 40)
        {
            if (data.Length < 14 + 40)
            {
                error = "The BMP file is truncated.";
                return false;
            }
            w = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(18, 4));
            h = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(22, 4));
            bitsPerPixel = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(28, 2));
            compression = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(30, 4));
            colorsUsed = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(46, 4));
            if (h < 0) { topDown = true; h = -h; }
        }
        else
        {
            error = "The BMP header is not supported.";
            return false;
        }

        if (w <= 0 || h <= 0 || (long)w * h > MaxPixels)
        {
            error = "The BMP file has invalid dimensions.";
            return false;
        }
        if (compression is not (0 or 3))
        {
            error = "Compressed BMP files (RLE) are not supported. Save the image as an uncompressed BMP, PNG or JPEG.";
            return false;
        }
        if (bitsPerPixel is not (1 or 4 or 8 or 16 or 24 or 32))
        {
            error = $"Unsupported BMP bit depth {bitsPerPixel}.";
            return false;
        }

        // Palette (up to 8 bits per pixel) sits between the header and the pixels.
        int paletteEntrySize = headerSize == 12 ? 3 : 4;
        int paletteStart = 14 + headerSize;
        byte[] palette = [];
        if (bitsPerPixel <= 8)
        {
            int entries = colorsUsed > 0 ? colorsUsed : 1 << bitsPerPixel;
            entries = Math.Min(entries, 1 << bitsPerPixel);
            if (paletteStart + (long)entries * paletteEntrySize > data.Length)
            {
                error = "The BMP palette is truncated.";
                return false;
            }
            palette = new byte[entries * 3];
            for (int i = 0; i < entries; i++)
            {
                int p = paletteStart + i * paletteEntrySize;
                palette[i * 3] = data[p + 2];
                palette[i * 3 + 1] = data[p + 1];
                palette[i * 3 + 2] = data[p];
            }
        }

        // Channel masks for 16 and 32 bit images (BI_BITFIELDS in the header, or the usual defaults).
        uint redMask = 0, greenMask = 0, blueMask = 0, alphaMask = 0;
        if (bitsPerPixel == 16)
        {
            (redMask, greenMask, blueMask) = (0x7C00, 0x03E0, 0x001F);
            if (compression == 3 && headerSize >= 40 && data.Length >= 14 + 52)
                (redMask, greenMask, blueMask) = (U32(data, 54), U32(data, 58), U32(data, 62));
        }
        else if (bitsPerPixel == 32)
        {
            (redMask, greenMask, blueMask) = (0x00FF0000, 0x0000FF00, 0x000000FF);
            if (compression == 3 && headerSize >= 40 && data.Length >= 14 + 52)
            {
                (redMask, greenMask, blueMask) = (U32(data, 54), U32(data, 58), U32(data, 62));
                if (headerSize >= 56 && data.Length >= 14 + 56) alphaMask = U32(data, 66);
            }
        }

        long stride = ((long)w * bitsPerPixel + 31) / 32 * 4;
        if (pixelOffset + stride * h > data.Length)
        {
            error = "The BMP pixel data is truncated.";
            return false;
        }

        var output = new byte[w * h * 3];
        for (int row = 0; row < h; row++)
        {
            int sourceRow = topDown ? row : h - 1 - row;
            long rowStart = pixelOffset + stride * sourceRow;
            for (int x = 0; x < w; x++)
            {
                byte r, g, b;
                switch (bitsPerPixel)
                {
                    case 1:
                    case 4:
                    case 8:
                    {
                        int bit = x * bitsPerPixel;
                        int value = (data[rowStart + bit / 8] >> (8 - bitsPerPixel - bit % 8)) & ((1 << bitsPerPixel) - 1);
                        int index = Math.Min(value, palette.Length / 3 - 1) * 3;
                        (r, g, b) = (palette[index], palette[index + 1], palette[index + 2]);
                        break;
                    }
                    case 16:
                    {
                        uint pixel = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)(rowStart + x * 2), 2));
                        (r, g, b) = (Channel(pixel, redMask), Channel(pixel, greenMask), Channel(pixel, blueMask));
                        break;
                    }
                    case 24:
                    {
                        long p = rowStart + x * 3;
                        (r, g, b) = (data[p + 2], data[p + 1], data[p]);
                        break;
                    }
                    default:
                    {
                        uint pixel = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)(rowStart + x * 4), 4));
                        (r, g, b) = (Channel(pixel, redMask), Channel(pixel, greenMask), Channel(pixel, blueMask));
                        if (alphaMask != 0)
                        {
                            int a = Channel(pixel, alphaMask);
                            r = (byte)((r * a + 255 * (255 - a)) / 255);
                            g = (byte)((g * a + 255 * (255 - a)) / 255);
                            b = (byte)((b * a + 255 * (255 - a)) / 255);
                        }
                        break;
                    }
                }
                int target = (row * w + x) * 3;
                output[target] = r;
                output[target + 1] = g;
                output[target + 2] = b;
            }
        }

        width = w;
        height = h;
        rgb = output;
        return true;
    }

    private static uint U32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));

    /// <summary>Extracts the bits under <paramref name="mask"/> and scales them to 0-255.</summary>
    private static byte Channel(uint pixel, uint mask)
    {
        if (mask == 0) return 0;
        int shift = System.Numerics.BitOperations.TrailingZeroCount(mask);
        uint max = mask >> shift;
        uint value = (pixel & mask) >> shift;
        return (byte)(value * 255 / max);
    }
}
