using System.IO;
using System.IO.Compression;

namespace PursuitTimer.UITests;

/// <summary>
/// Reads one pixel from a PNG screenshot. Handles the 8-bit RGB and RGBA images
/// that Android screenshots use, so the tests need no imaging library.
/// </summary>
public sealed class Png
{
    private readonly byte[] _pixels;
    private readonly int _bytesPerPixel;

    public int Width { get; }
    public int Height { get; }

    private Png(int width, int height, int bytesPerPixel, byte[] pixels)
    {
        Width = width;
        Height = height;
        _bytesPerPixel = bytesPerPixel;
        _pixels = pixels;
    }

    public (byte R, byte G, byte B) Pixel(int x, int y)
    {
        int offset = (y * Width + x) * _bytesPerPixel;
        return (_pixels[offset], _pixels[offset + 1], _pixels[offset + 2]);
    }

    public static Png Read(byte[] data)
    {
        int position = 8; // signature
        int width = 0, height = 0, bytesPerPixel = 0;
        using MemoryStream compressed = new();

        while (position < data.Length)
        {
            int length = ReadInt(data, position);
            string type = System.Text.Encoding.ASCII.GetString(data, position + 4, 4);
            int start = position + 8;

            if (type == "IHDR")
            {
                width = ReadInt(data, start);
                height = ReadInt(data, start + 4);
                byte bitDepth = data[start + 8];
                byte colorType = data[start + 9];
                byte interlace = data[start + 12];

                if (bitDepth != 8 || interlace != 0 || (colorType != 2 && colorType != 6))
                {
                    throw new NotSupportedException($"PNG with bit depth {bitDepth}, color type {colorType}, interlace {interlace}");
                }

                bytesPerPixel = colorType == 6 ? 4 : 3;
            }
            else if (type == "IDAT")
            {
                compressed.Write(data, start, length);
            }
            else if (type == "IEND")
            {
                break;
            }

            position = start + length + 4; // data and CRC
        }

        compressed.Position = 0;
        using ZLibStream zlib = new(compressed, CompressionMode.Decompress);
        using MemoryStream raw = new();
        zlib.CopyTo(raw);

        return new Png(width, height, bytesPerPixel, Unfilter(raw.ToArray(), width, height, bytesPerPixel));
    }

    private static byte[] Unfilter(byte[] raw, int width, int height, int bpp)
    {
        int stride = width * bpp;
        byte[] pixels = new byte[stride * height];

        for (int y = 0; y < height; y++)
        {
            byte filter = raw[y * (stride + 1)];
            int source = y * (stride + 1) + 1;
            int row = y * stride;

            for (int x = 0; x < stride; x++)
            {
                int a = x >= bpp ? pixels[row + x - bpp] : 0;
                int b = y > 0 ? pixels[row - stride + x] : 0;
                int c = x >= bpp && y > 0 ? pixels[row - stride + x - bpp] : 0;

                int value = raw[source + x] + filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new NotSupportedException($"PNG filter {filter}"),
                };

                pixels[row + x] = (byte)value;
            }
        }

        return pixels;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static int ReadInt(byte[] data, int offset) =>
        data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 | data[offset + 3];
}
