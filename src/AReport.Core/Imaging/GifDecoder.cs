using System.Buffers.Binary;

namespace AReport.Imaging;

/// <summary>Decodes the first frame of a GIF to RGB. Transparent pixels are composed on white.</summary>
internal static class GifDecoder
{
    private const int MaxPixels = 50_000_000;

    public static bool IsGif(ReadOnlySpan<byte> data) =>
        data.Length >= 6 && data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'8' && (data[4] is (byte)'7' or (byte)'9') && data[5] == (byte)'a';

    public static bool TryDecode(byte[] data, out int width, out int height, out byte[] rgb, out string error)
    {
        width = height = 0;
        rgb = [];
        error = "";
        const string Truncated = "The GIF file is truncated or damaged.";

        if (data.Length < 13)
        {
            error = Truncated;
            return false;
        }

        int w = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6, 2));
        int h = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8, 2));
        byte flags = data[10];
        if (w <= 0 || h <= 0 || (long)w * h > MaxPixels)
        {
            error = "The GIF file has invalid dimensions.";
            return false;
        }

        int pos = 13;
        byte[]? globalPalette = null;
        if ((flags & 0x80) != 0)
        {
            int size = 3 * (1 << ((flags & 7) + 1));
            if (pos + size > data.Length) { error = Truncated; return false; }
            globalPalette = data.AsSpan(pos, size).ToArray();
            pos += size;
        }

        int transparent = -1;
        while (pos < data.Length)
        {
            byte block = data[pos++];
            if (block == 0x3B) break;   // trailer before any picture

            if (block == 0x21)          // extension
            {
                if (pos >= data.Length) { error = Truncated; return false; }
                byte label = data[pos++];
                if (label == 0xF9 && pos + 5 < data.Length && data[pos] >= 4)
                    transparent = (data[pos + 1] & 1) != 0 ? data[pos + 4] : -1;
                if (!SkipSubBlocks(data, ref pos)) { error = Truncated; return false; }
                continue;
            }

            if (block != 0x2C) { error = "The GIF file has an unexpected block."; return false; }

            // image descriptor
            if (pos + 9 > data.Length) { error = Truncated; return false; }
            int left = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos, 2));
            int top = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 2, 2));
            int fw = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 4, 2));
            int fh = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 6, 2));
            byte frameFlags = data[pos + 8];
            pos += 9;

            var palette = globalPalette;
            if ((frameFlags & 0x80) != 0)
            {
                int size = 3 * (1 << ((frameFlags & 7) + 1));
                if (pos + size > data.Length) { error = Truncated; return false; }
                palette = data.AsSpan(pos, size).ToArray();
                pos += size;
            }
            if (palette is null) { error = "The GIF file has no colour table."; return false; }
            if (pos >= data.Length) { error = Truncated; return false; }

            int minCodeSize = data[pos++];
            if (minCodeSize is < 2 or > 11) { error = "The GIF file has an invalid code size."; return false; }

            var compressed = new MemoryStream();
            while (true)
            {
                if (pos >= data.Length) { error = Truncated; return false; }
                int length = data[pos++];
                if (length == 0) break;
                if (pos + length > data.Length) { error = Truncated; return false; }
                compressed.Write(data, pos, length);
                pos += length;
            }

            if (fw <= 0 || fh <= 0 || (long)fw * fh > MaxPixels) { error = "The GIF frame has invalid dimensions."; return false; }
            var indices = DecodeLzw(compressed.ToArray(), minCodeSize, fw * fh);
            if (indices is null) { error = Truncated; return false; }

            var canvas = new byte[w * h * 3];
            Array.Fill(canvas, (byte)255);   // white behind transparent pixels

            bool interlaced = (frameFlags & 0x40) != 0;
            int[] rowOrder = RowOrder(fh, interlaced);
            for (int i = 0; i < fh; i++)
            {
                int y = top + rowOrder[i];
                if (y < 0 || y >= h) continue;
                for (int x = 0; x < fw; x++)
                {
                    int cx = left + x;
                    if (cx < 0 || cx >= w) continue;
                    int index = indices[i * fw + x];
                    if (index == transparent) continue;
                    int p = Math.Min(index, palette.Length / 3 - 1) * 3;
                    int t = (y * w + cx) * 3;
                    canvas[t] = palette[p];
                    canvas[t + 1] = palette[p + 1];
                    canvas[t + 2] = palette[p + 2];
                }
            }

            width = w;
            height = h;
            rgb = canvas;
            return true;
        }

        error = "The GIF file contains no picture.";
        return false;
    }

    private static bool SkipSubBlocks(byte[] data, ref int pos)
    {
        while (pos < data.Length)
        {
            int length = data[pos++];
            if (length == 0) return true;
            pos += length;
        }
        return false;
    }

    /// <summary>The destination row of each decoded row (GIF interlacing: every 8th from 0, every 8th from 4, every 4th from 2, every 2nd from 1).</summary>
    private static int[] RowOrder(int height, bool interlaced)
    {
        var order = new int[height];
        if (!interlaced)
        {
            for (int i = 0; i < height; i++) order[i] = i;
            return order;
        }

        int k = 0;
        foreach (var (start, step) in new[] { (0, 8), (4, 8), (2, 4), (1, 2) })
            for (int row = start; row < height; row += step) order[k++] = row;
        return order;
    }

    private static byte[]? DecodeLzw(byte[] input, int minCodeSize, int pixelCount)
    {
        int clear = 1 << minCodeSize, end = clear + 1;
        var prefix = new int[4096];
        var suffix = new byte[4096];
        var stack = new byte[4097];
        var output = new byte[pixelCount];

        int codeSize = minCodeSize + 1, codeMask = (1 << codeSize) - 1;
        int available = clear + 2, previous = -1;
        int bits = 0, bitCount = 0, inputPos = 0, written = 0;
        byte first = 0;

        for (int i = 0; i < clear; i++) suffix[i] = (byte)i;

        while (written < pixelCount)
        {
            while (bitCount < codeSize)
            {
                if (inputPos >= input.Length) return written > 0 ? Pad(output, written) : null;
                bits |= input[inputPos++] << bitCount;
                bitCount += 8;
            }

            int code = bits & codeMask;
            bits >>= codeSize;
            bitCount -= codeSize;

            if (code == clear)
            {
                codeSize = minCodeSize + 1;
                codeMask = (1 << codeSize) - 1;
                available = clear + 2;
                previous = -1;
                continue;
            }
            if (code == end) break;

            if (previous == -1)
            {
                if (code >= clear) return null;
                output[written++] = suffix[code];
                previous = code;
                first = suffix[code];
                continue;
            }

            int current = code;
            int top = 0;
            if (code >= available)
            {
                if (code > available) return null;
                stack[top++] = first;
                code = previous;
            }
            while (code >= clear)
            {
                if (top >= stack.Length - 1) return null;
                stack[top++] = suffix[code];
                code = prefix[code];
            }
            first = suffix[code];
            stack[top++] = first;

            while (top > 0 && written < pixelCount) output[written++] = stack[--top];

            if (available < 4096)
            {
                prefix[available] = previous;
                suffix[available] = first;
                available++;
                if ((available & codeMask) == 0 && available < 4096)
                {
                    codeSize++;
                    codeMask = (1 << codeSize) - 1;
                }
            }
            previous = current;
        }

        return written == pixelCount ? output : Pad(output, written);
    }

    // A frame cut short by a damaged file still shows what was decoded; the rest stays index 0.
    private static byte[] Pad(byte[] output, int written) => output;
}
