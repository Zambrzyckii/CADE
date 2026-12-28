namespace Cade.Domain.Runs.AgentDocuments;

public static class PictureFormats
{
    public const int HeadLength = 12;

    private const int WebPKindOffset = 8;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> OldGifSignature => "GIF87a"u8;

    private static ReadOnlySpan<byte> GifSignature => "GIF89a"u8;

    private static ReadOnlySpan<byte> RiffSignature => "RIFF"u8;

    private static ReadOnlySpan<byte> WebPKind => "WEBP"u8;

    public static PictureFormat? FindFormat(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith(PngSignature))
        {
            return PictureFormat.Png;
        }

        if (head.StartsWith(JpegSignature))
        {
            return PictureFormat.Jpeg;
        }

        if (head.StartsWith(OldGifSignature) || head.StartsWith(GifSignature))
        {
            return PictureFormat.Gif;
        }

        return IsWebP(head) ? PictureFormat.WebP : null;
    }

    public static string ContentType(PictureFormat format) => format switch
    {
        PictureFormat.Png => "image/png",
        PictureFormat.Jpeg => "image/jpeg",
        PictureFormat.Gif => "image/gif",
        PictureFormat.WebP => "image/webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown picture format."),
    };

    private static bool IsWebP(ReadOnlySpan<byte> head)
    {
        if (head.Length < HeadLength || !head.StartsWith(RiffSignature))
        {
            return false;
        }

        return head[WebPKindOffset..HeadLength].SequenceEqual(WebPKind);
    }
}
