using System.Text;
using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.Core.Tests.Payloads;

public class ImageInfoTests
{
    // 5 × 3 pixel images made with ImageMagick.
    private static byte[] Sample(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Payloads", "Images", name));

    [Theory]
    [InlineData("sample.png", ImageFormat.Png)]
    [InlineData("sample.jpg", ImageFormat.Jpeg)]
    [InlineData("sample-progressive.jpg", ImageFormat.Jpeg)]
    [InlineData("sample.gif", ImageFormat.Gif)]
    [InlineData("sample.bmp", ImageFormat.Bmp)]
    [InlineData("sample-lossy.webp", ImageFormat.WebP)]
    [InlineData("sample-lossless.webp", ImageFormat.WebP)]
    [InlineData("sample-alpha.webp", ImageFormat.WebP)]
    public void Recognizes_The_Format_And_Size(string file, ImageFormat format)
    {
        var image = ImageInfo.Detect(Sample(file));

        Assert.Equal(new ImageInfo(format, 5, 3), image);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("""{"a":1}""")]
    [InlineData("BMW is a car")]
    [InlineData("RIFF....WAVEfmt ")]
    public void Text_Is_Not_An_Image(string text)
    {
        Assert.Null(ImageInfo.Detect(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void Random_Binary_Is_Not_An_Image()
    {
        Assert.Null(ImageInfo.Detect(new byte[] { 0x00, 0xFF, 0xD8, 0x10, 0x20 }));
    }

    [Theory]
    [InlineData("sample.png", 12)]
    [InlineData("sample.jpg", 3)]
    [InlineData("sample.gif", 7)]
    [InlineData("sample-lossy.webp", 16)]
    public void A_Cut_Off_Header_Is_Still_Recognized_Without_A_Size(string file, int length)
    {
        var image = ImageInfo.Detect(Sample(file).AsSpan(0, length));

        Assert.NotNull(image);
        Assert.False(image.HasSize);
        Assert.EndsWith("image", image.Description);
    }

    [Fact]
    public void Describes_The_Format_And_Size()
    {
        Assert.Equal("JPEG image, 1,920 × 1,080", new ImageInfo(ImageFormat.Jpeg, 1920, 1080).Description.Replace(' ', ','));
        Assert.Equal("WebP image", new ImageInfo(ImageFormat.WebP, 0, 0).Description);
    }

    [Fact]
    public void A_Top_Down_Bitmap_Has_A_Positive_Height()
    {
        var bmp = Sample("sample.bmp");
        BitConverter.TryWriteBytes(bmp.AsSpan(22), -3);

        Assert.Equal(new ImageInfo(ImageFormat.Bmp, 5, 3), ImageInfo.Detect(bmp));
    }
}
