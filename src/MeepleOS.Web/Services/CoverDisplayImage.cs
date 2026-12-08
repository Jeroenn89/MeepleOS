using System.Buffers.Binary;
using System.IO.Compression;
using Microsoft.Extensions.Caching.Memory;
using StbImageSharp;

namespace MeepleOS.Web.Services;

internal sealed class CoverDisplayImage : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 64 * 1024 * 1024 });

    public byte[]? GetCached(string key) => cache.TryGetValue(key, out byte[]? value) ? value : null;

    public byte[]? GetOrCreate(string key, byte[] original, string contentType)
    {
        if (cache.TryGetValue(key, out byte[]? cached)) return cached;
        var image = CropTransparentMargins(original, contentType);
        cache.Set(key, image, new MemoryCacheEntryOptions
        {
            Size = image?.Length ?? 1,
            SlidingExpiration = TimeSpan.FromHours(1)
        });
        return image;
    }

    public void Dispose() => cache.Dispose();

    internal static byte[]? CropTransparentMargins(byte[] original, string contentType)
    {
        if (contentType != "image/png") return null;
        try
        {
            using var input = new MemoryStream(original, writable: false);
            var info = ImageInfo.FromStream(input);
            if (info is not { } dimensions || dimensions.Width < 2 || dimensions.Height < 2
                || (long)dimensions.Width * dimensions.Height > 8_000_000) return null;
            input.Position = 0;
            var image = ImageResult.FromStream(input, ColorComponents.RedGreenBlueAlpha);
            var pixels = image.Data;
            var width = image.Width;
            var height = image.Height;
            var insetX = Math.Min((int)(width * .02), width - 1);
            var insetY = Math.Min((int)(height * .02), height - 1);
            var corners = new[]
            {
                Alpha(insetX, insetY), Alpha(width - 1 - insetX, insetY),
                Alpha(insetX, height - 1 - insetY), Alpha(width - 1 - insetX, height - 1 - insetY)
            };
            if (corners.Count(alpha => alpha <= 16) < 3) return null;

            var left = width;
            var top = height;
            var right = -1;
            var bottom = -1;
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (Alpha(x, y) <= 8) continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
            if (right < left || bottom < top) return null;
            var cropWidth = right - left + 1;
            var cropHeight = bottom - top + 1;
            if ((long)cropWidth * cropHeight < (long)width * height * .01
                || (cropWidth >= width * .9 && cropHeight >= height * .9)) return null;
            var margin = Math.Max(2, (int)Math.Round(Math.Min(width, height) * .04));
            left = Math.Max(0, left - margin);
            top = Math.Max(0, top - margin);
            right = Math.Min(width - 1, right + margin);
            bottom = Math.Min(height - 1, bottom + margin);
            var outputWidth = right - left + 1;
            var outputHeight = bottom - top + 1;
            var outputPixels = new byte[outputWidth * outputHeight * 4];
            for (var y = 0; y < outputHeight; y++)
                Buffer.BlockCopy(pixels, ((top + y) * width + left) * 4,
                    outputPixels, y * outputWidth * 4, outputWidth * 4);
            return EncodePng(outputPixels, outputWidth, outputHeight);

            byte Alpha(int x, int y) => pixels[(y * width + x) * 4 + 3];
        }
        catch (Exception) { return null; }
    }

    internal static byte[] EncodePng(byte[] pixels, int width, int height)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(output, "IHDR"u8, header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0);
                zlib.Write(pixels, y * width * 4, width * 4);
            }
        }
        WriteChunk(output, "IDAT"u8, compressed.ToArray());
        WriteChunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        output.Write(type);
        output.Write(data);
        uint crc = 0xffffffff;
        foreach (var value in type) crc = UpdateCrc(crc, value);
        foreach (var value in data) crc = UpdateCrc(crc, value);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        output.Write(number);
    }

    private static uint UpdateCrc(uint crc, byte value)
    {
        crc ^= value;
        for (var bit = 0; bit < 8; bit++)
            crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320u : 0u);
        return crc;
    }
}
