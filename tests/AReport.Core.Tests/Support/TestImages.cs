using System.IO.Compression;

namespace AReport.Core.Tests.Support;

/// <summary>Builds tiny valid PNG files and header-only JPEG files for tests.</summary>
internal static class TestImages
{
    /// <summary>
    /// Builds an 8-bit PNG. <paramref name="pixel"/> returns the raw bytes of one pixel
    /// (1 for gray/palette, 3 for RGB, 4 for RGBA). <paramref name="filter"/> is 0 (None), 1 (Sub) or 2 (Up).
    /// </summary>
    public static byte[] Png(int width, int height, int colorType, Func<int, int, byte[]> pixel, int filter = 0, byte[]? palette = null)
    {
        int bpp = colorType switch { 0 => 1, 2 => 3, 3 => 1, 6 => 4, _ => throw new ArgumentOutOfRangeException(nameof(colorType)) };
        int stride = width * bpp;

        var raw = new byte[height * stride];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixel(x, y).CopyTo(raw, y * stride + x * bpp);

        var scan = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            scan.WriteByte((byte)filter);
            for (int i = 0; i < stride; i++)
            {
                int cur = raw[y * stride + i];
                int left = i >= bpp ? raw[y * stride + i - bpp] : 0;
                int up = y > 0 ? raw[(y - 1) * stride + i] : 0;
                int sub = filter switch { 1 => left, 2 => up, _ => 0 };
                scan.WriteByte((byte)(cur - sub));
            }
        }

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        WriteInt(ihdr, 0, width);
        WriteInt(ihdr, 4, height);
        ihdr[8] = 8;
        ihdr[9] = (byte)colorType;
        Chunk(png, "IHDR", ihdr);
        if (palette is not null) Chunk(png, "PLTE", palette);

        var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            zlib.Write(scan.ToArray());
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A JPEG with only the markers the reader needs (not decodable, which is fine for structure tests).</summary>
    public static byte[] Jpeg(int width, int height, int components = 3)
    {
        var ms = new MemoryStream();
        ms.Write([0xFF, 0xD8]);
        ms.Write([0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        int length = 8 + 3 * components;
        ms.Write([0xFF, 0xC0, (byte)(length >> 8), (byte)length, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)components]);
        for (int c = 1; c <= components; c++) ms.Write([(byte)c, 0x11, 0]);
        ms.Write([0xFF, 0xD9]);
        return ms.ToArray();
    }

    private static void Chunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        WriteInt(length, 0, data.Length);
        stream.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        var crcInput = typeBytes.Concat(data).ToArray();
        var crc = new byte[4];
        WriteInt(crc, 0, (int)Crc32(crcInput));
        stream.Write(crc);
    }

    private static void WriteInt(byte[] target, int offset, int value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>
    /// An uncompressed BMP. <paramref name="bitsPerPixel"/> is 1, 4, 8, 24 or 32; palette-based images take an RGB palette and
    /// <paramref name="pixel"/> returns the palette index, 24/32-bit images return (r, g, b). Rows are written bottom-up unless
    /// <paramref name="topDown"/> is set (negative height).
    /// </summary>
    public static byte[] Bmp(int width, int height, int bitsPerPixel, Func<int, int, byte[]> pixel, byte[]? palette = null, bool topDown = false)
    {
        int paletteEntries = bitsPerPixel <= 8 ? 1 << bitsPerPixel : 0;
        int stride = (width * bitsPerPixel + 31) / 32 * 4;
        int pixelOffset = 14 + 40 + paletteEntries * 4;
        var data = new byte[pixelOffset + stride * height];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BitConverter.GetBytes(data.Length).CopyTo(data, 2);
        BitConverter.GetBytes(pixelOffset).CopyTo(data, 10);
        BitConverter.GetBytes(40).CopyTo(data, 14);
        BitConverter.GetBytes(width).CopyTo(data, 18);
        BitConverter.GetBytes(topDown ? -height : height).CopyTo(data, 22);
        BitConverter.GetBytes((short)1).CopyTo(data, 26);
        BitConverter.GetBytes((short)bitsPerPixel).CopyTo(data, 28);

        for (int i = 0; i < paletteEntries && palette is not null && i * 3 + 2 < palette.Length; i++)
        {
            data[54 + i * 4] = palette[i * 3 + 2];     // BMP palettes are BGR + one unused byte
            data[54 + i * 4 + 1] = palette[i * 3 + 1];
            data[54 + i * 4 + 2] = palette[i * 3];
        }

        for (int y = 0; y < height; y++)
        {
            int row = pixelOffset + stride * (topDown ? y : height - 1 - y);
            for (int x = 0; x < width; x++)
            {
                var value = pixel(x, y);
                if (bitsPerPixel <= 8)
                {
                    int bit = x * bitsPerPixel;
                    data[row + bit / 8] |= (byte)(value[0] << (8 - bitsPerPixel - bit % 8));
                }
                else
                {
                    int p = row + x * (bitsPerPixel / 8);
                    data[p] = value[2];
                    data[p + 1] = value[1];
                    data[p + 2] = value[0];
                    if (bitsPerPixel == 32) data[p + 3] = 0;   // unused alpha byte, as written by most tools
                }
            }
        }
        return data;
    }

    /// <summary>
    /// A single-frame GIF with a palette of up to 256 colours. <paramref name="index"/> returns the palette index of a pixel.
    /// The pixels are LZW compressed, so images with enough pixels cross the code-size boundaries.
    /// </summary>
    public static byte[] Gif(int width, int height, byte[] palette, Func<int, int, int> index, int transparentIndex = -1, bool interlaced = false)
    {
        int colors = palette.Length / 3;
        int sizeBits = 1;
        while ((1 << sizeBits) < colors) sizeBits++;
        int tableSize = 1 << sizeBits;
        int minCodeSize = Math.Max(2, sizeBits);

        var gif = new MemoryStream();
        gif.Write("GIF89a"u8);
        gif.Write(BitConverter.GetBytes((short)width));
        gif.Write(BitConverter.GetBytes((short)height));
        gif.WriteByte((byte)(0x80 | ((sizeBits - 1) << 4) | (sizeBits - 1)));
        gif.WriteByte(0);
        gif.WriteByte(0);
        var table = new byte[tableSize * 3];
        palette.CopyTo(table, 0);
        gif.Write(table);

        if (transparentIndex >= 0)
            gif.Write([0x21, 0xF9, 0x04, 0x01, 0x00, 0x00, (byte)transparentIndex, 0x00]);

        gif.WriteByte(0x2C);
        gif.Write(BitConverter.GetBytes((short)0));
        gif.Write(BitConverter.GetBytes((short)0));
        gif.Write(BitConverter.GetBytes((short)width));
        gif.Write(BitConverter.GetBytes((short)height));
        gif.WriteByte((byte)(interlaced ? 0x40 : 0));
        gif.WriteByte((byte)minCodeSize);

        // Rows are stored in file order; interlaced files store every 8th row from 0, then 4, then every 4th from 2, then every 2nd from 1.
        var rows = new List<int>();
        if (interlaced)
            foreach (var (start, step) in new[] { (0, 8), (4, 8), (2, 4), (1, 2) })
                for (int y = start; y < height; y += step) rows.Add(y);
        else
            for (int y = 0; y < height; y++) rows.Add(y);

        var pixels = new List<byte>();
        foreach (int y in rows)
            for (int x = 0; x < width; x++) pixels.Add((byte)index(x, y));

        var compressed = GifLzw(pixels, minCodeSize);
        for (int offset = 0; offset < compressed.Length; offset += 255)
        {
            int length = Math.Min(255, compressed.Length - offset);
            gif.WriteByte((byte)length);
            gif.Write(compressed, offset, length);
        }
        gif.WriteByte(0);
        gif.WriteByte(0x3B);
        return gif.ToArray();
    }

    private static byte[] GifLzw(List<byte> pixels, int minCodeSize)
    {
        int clear = 1 << minCodeSize, end = clear + 1;
        var output = new List<byte>();
        int bits = 0, bitCount = 0;
        void Write(int code, int size)
        {
            bits |= code << bitCount;
            bitCount += size;
            while (bitCount >= 8)
            {
                output.Add((byte)bits);
                bits >>= 8;
                bitCount -= 8;
            }
        }

        var dictionary = new Dictionary<(int, byte), int>();
        int codeSize = minCodeSize + 1, next = end + 1;
        Write(clear, codeSize);

        int prefix = pixels[0];
        for (int i = 1; i < pixels.Count; i++)
        {
            byte c = pixels[i];
            if (dictionary.TryGetValue((prefix, c), out int known))
            {
                prefix = known;
                continue;
            }

            Write(prefix, codeSize);
            if (next < 4096)
            {
                dictionary[(prefix, c)] = next;
                if (next == (1 << codeSize) && codeSize < 12) codeSize++;
                next++;
            }
            else
            {
                Write(clear, codeSize);
                dictionary.Clear();
                codeSize = minCodeSize + 1;
                next = end + 1;
            }
            prefix = c;
        }
        Write(prefix, codeSize);
        Write(end, codeSize);
        if (bitCount > 0) output.Add((byte)bits);
        return output.ToArray();
    }

    /// <summary>The RGB bytes of a PNG made by this library (8-bit, filter type 0 on every row), for checking decoded pixels.</summary>
    public static byte[] DecodeRgb(AReport.Imaging.ReportImage image)
    {
        Assert.Equal(2, image.PngColorType);
        using var inflated = new System.IO.Compression.ZLibStream(new MemoryStream(image.PngIdat!), System.IO.Compression.CompressionMode.Decompress);
        var raw = new MemoryStream();
        inflated.CopyTo(raw);
        var scan = raw.ToArray();

        int stride = image.WidthPx * 3;
        var rgb = new byte[stride * image.HeightPx];
        for (int y = 0; y < image.HeightPx; y++)
        {
            Assert.Equal(0, scan[y * (stride + 1)]);   // filter type none
            Buffer.BlockCopy(scan, y * (stride + 1) + 1, rgb, y * stride, stride);
        }
        return rgb;
    }
}
