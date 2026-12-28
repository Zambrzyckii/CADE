using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Tests.Domain.Runs.AgentDocuments;

public sealed class PictureFormatsTests
{
    [Fact]
    public void The_four_formats_are_known_by_their_first_bytes()
    {
        Assert.Equal(PictureFormat.Png, PictureFormats.FindFormat([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.Equal(PictureFormat.Jpeg, PictureFormats.FindFormat([0xFF, 0xD8, 0xFF]));
        Assert.Equal(PictureFormat.Gif, PictureFormats.FindFormat("GIF87a"u8));
        Assert.Equal(PictureFormat.Gif, PictureFormats.FindFormat("GIF89a"u8));
        Assert.Equal(PictureFormat.WebP, PictureFormats.FindFormat([.. "RIFF"u8, 0x24, 0x80, 0x00, 0xFF, .. "WEBP"u8]));
    }

    [Fact]
    public void Other_bytes_are_no_picture()
    {
        Assert.Null(PictureFormats.FindFormat([]));
        Assert.Null(PictureFormats.FindFormat([0xFF, 0xD8]));
        Assert.Null(PictureFormats.FindFormat("<svg xmlns"u8));
        Assert.Null(PictureFormats.FindFormat("%PDF-1.7"u8));
        Assert.Null(PictureFormats.FindFormat([.. "RIFF"u8, 0x24, 0x80, 0x00, 0xFF, .. "WAVE"u8]));
        Assert.Null(PictureFormats.FindFormat("Just some words."u8));
    }
}
