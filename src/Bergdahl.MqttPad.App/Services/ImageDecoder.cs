using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;

namespace Bergdahl.MqttPad.App.Services;

/// <summary>Decodes image payloads into bitmaps, for the image tab and the clipboard.</summary>
public static class ImageDecoder
{
    /// <summary>Decodes PNG, JPEG, GIF (the first frame), BMP or WebP. Returns null when it can't be decoded.</summary>
    public static Bitmap? TryDecode(ReadOnlyMemory<byte> data)
    {
        if (data.IsEmpty)
        {
            return null;
        }

        var stream = MemoryMarshal.TryGetArray(data, out var segment)
            ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(data.ToArray(), writable: false);
        try
        {
            using (stream)
            {
                return new Bitmap(stream);
            }
        }
        catch (Exception)
        {
            // A broken or cut-off image, or one Skia can't read.
            return null;
        }
    }
}
