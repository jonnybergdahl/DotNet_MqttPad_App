using System.Buffers.Binary;

namespace Bergdahl.MqttPad.Core.Payloads;

/// <summary>The image formats the message view can show.</summary>
public enum ImageFormat
{
    Png,
    Jpeg,
    Gif,
    Bmp,
    WebP
}

/// <summary>
/// An image payload: its format, recognized from the file signature, and its size in pixels,
/// read from the header. Width and height are 0 when the header is cut off before the size.
/// </summary>
public sealed record ImageInfo(ImageFormat Format, int Width, int Height)
{
    /// <summary>The format's usual name: PNG, JPEG, GIF, BMP or WebP.</summary>
    public string FormatName => Format switch
    {
        ImageFormat.Png => "PNG",
        ImageFormat.Jpeg => "JPEG",
        ImageFormat.Gif => "GIF",
        ImageFormat.Bmp => "BMP",
        _ => "WebP"
    };

    public bool HasSize => Width > 0 && Height > 0;

    /// <summary>"JPEG image, 640 × 480", or "JPEG image" when the size isn't known.</summary>
    public string Description => HasSize ? $"{FormatName} image, {Width:N0} × {Height:N0}" : $"{FormatName} image";

    /// <summary>Recognizes PNG, JPEG, GIF, BMP and WebP from their signatures. Returns null for anything else.</summary>
    public static ImageInfo? Detect(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            // The IHDR chunk comes first: length, "IHDR", then width and height, big-endian.
            return data.Length >= 24
                ? Sized(ImageFormat.Png, BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]))
                : new ImageInfo(ImageFormat.Png, 0, 0);
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return JpegSize(data);
        }

        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8))
        {
            return data.Length >= 10
                ? Sized(ImageFormat.Gif, BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), BinaryPrimitives.ReadUInt16LittleEndian(data[8..]))
                : new ImageInfo(ImageFormat.Gif, 0, 0);
        }

        if (data.Length >= 26 && data.StartsWith("BM"u8))
        {
            return BmpSize(data);
        }

        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8))
        {
            return WebPSize(data);
        }

        return null;
    }

    private static ImageInfo Sized(ImageFormat format, int width, int height)
        => width > 0 && height > 0 ? new ImageInfo(format, width, height) : new ImageInfo(format, 0, 0);

    // A JPEG is a series of segments, each a 0xFF marker and (for most) a big-endian length.
    // The size is in the start-of-frame segment (SOF0 to SOF15, except DHT, JPG and DAC).
    private static ImageInfo JpegSize(ReadOnlySpan<byte> data)
    {
        var position = 2;
        while (position + 4 <= data.Length)
        {
            if (data[position] != 0xFF)
            {
                break;
            }

            var marker = data[position + 1];
            if (marker == 0xFF)
            {
                position++; // Fill byte.
                continue;
            }

            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                position += 2; // Markers without a length.
                continue;
            }

            if (marker == 0xD9 || marker == 0xDA)
            {
                break; // End of image, or start of the compressed data.
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                // Length, precision, then height and width.
                return position + 9 <= data.Length
                    ? Sized(ImageFormat.Jpeg, BinaryPrimitives.ReadUInt16BigEndian(data[(position + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(data[(position + 5)..]))
                    : new ImageInfo(ImageFormat.Jpeg, 0, 0);
            }

            position += 2 + length;
        }

        return new ImageInfo(ImageFormat.Jpeg, 0, 0);
    }

    private static ImageInfo? BmpSize(ReadOnlySpan<byte> data)
    {
        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(data[14..]);
        if (headerSize == 12)
        {
            // The old OS/2 header: 16-bit width and height.
            return Sized(ImageFormat.Bmp, BinaryPrimitives.ReadUInt16LittleEndian(data[18..]), BinaryPrimitives.ReadUInt16LittleEndian(data[20..]));
        }

        if (headerSize is < 40 or > 256)
        {
            return null; // "BM" alone is too common a start to call it a bitmap.
        }

        // A negative height means the rows are stored top-down.
        var height = BinaryPrimitives.ReadInt32LittleEndian(data[22..]);
        return Sized(ImageFormat.Bmp, BinaryPrimitives.ReadInt32LittleEndian(data[18..]), height == int.MinValue ? 0 : Math.Abs(height));
    }

    private static ImageInfo WebPSize(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 30 && data[12..].StartsWith("VP8 "u8))
        {
            // Lossy: 14-bit width and height after the frame tag and start code.
            return Sized(ImageFormat.WebP, BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF);
        }

        if (data.Length >= 25 && data[12..].StartsWith("VP8L"u8))
        {
            // Lossless: a signature byte, then 14 bits of width - 1 and 14 bits of height - 1.
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
            return Sized(ImageFormat.WebP, (int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        if (data.Length >= 30 && data[12..].StartsWith("VP8X"u8))
        {
            // Extended: 24-bit canvas width - 1 and height - 1.
            return Sized(ImageFormat.WebP, ReadUInt24(data[24..]) + 1, ReadUInt24(data[27..]) + 1);
        }

        return new ImageInfo(ImageFormat.WebP, 0, 0);
    }

    private static int ReadUInt24(ReadOnlySpan<byte> data) => data[0] | data[1] << 8 | data[2] << 16;
}
