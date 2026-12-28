using System.Text;
using System.Text.RegularExpressions;
using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Adapters.Local.Runs.AgentDocuments;

internal sealed class DocumentReader(string handoff, Func<string, string> redact)
{
    private const string TextFile = "document.md";
    private const string PicturesFolder = "pictures";
    private const char ByteOrderMark = '\uFEFF';

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public DocumentReadResult Read()
    {
        var file = RegularFiles.Read(Path.Combine(handoff, TextFile), AgentDocumentLimits.MaxTextBytes);

        return file switch
        {
            FileReadResult.Missing or FileReadResult.Empty => new DocumentReadResult.Missing(),
            FileReadResult.Linked => new DocumentReadResult.Refused(AgentDocumentOutcome.Linked),
            FileReadResult.NotRegular => new DocumentReadResult.Refused(AgentDocumentOutcome.NotText),
            FileReadResult.TooLarge => new DocumentReadResult.Refused(AgentDocumentOutcome.TextTooLarge),
            FileReadResult.Failed => new DocumentReadResult.Refused(AgentDocumentOutcome.NotStored),
            FileReadResult.Content content => ReadWithText(content.Bytes),
            _ => throw new InvalidOperationException($"Unknown file read result {file.GetType().Name}."),
        };
    }

    private DocumentReadResult ReadWithText(ReadOnlyMemory<byte> bytes)
    {
        if (FindPlainText(bytes.Span) is not { } text)
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.NotText);
        }

        if (text.Length == 0)
        {
            return new DocumentReadResult.Missing();
        }

        try
        {
            return ReadWithPictures(text);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.NotStored);
        }
    }

    private static string? FindPlainText(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var decoded = StrictUtf8.GetString(bytes);
            var text = decoded.StartsWith(ByteOrderMark) ? decoded[1..] : decoded;
            return text.Contains('\0', StringComparison.Ordinal) ? null : text;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private DocumentReadResult ReadWithPictures(string text)
    {
        var folder = Path.Combine(handoff, PicturesFolder);
        if (new FileInfo(folder).LinkTarget is not null)
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.Linked);
        }

        if (File.Exists(folder))
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.NotAPicture);
        }

        if (!Directory.Exists(folder))
        {
            return Accept(text, []);
        }

        var paths = Directory.EnumerateFileSystemEntries(folder).Take(AgentDocumentLimits.MaxPictures + 1).ToList();
        if (paths.Count > AgentDocumentLimits.MaxPictures)
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.TooManyPictures);
        }

        var entries = paths
            .Select(path => (Name: Path.GetFileName(path), Result: RegularFiles.Read(path, AgentDocumentLimits.MaxPictureBytes)))
            .ToList();
        return CheckPictures(text, entries);
    }

    private DocumentReadResult Accept(string text, IReadOnlyList<AcceptedPicture> pictures)
    {
        try
        {
            return new DocumentReadResult.Accepted(redact(text), pictures);
        }
        catch (RegexMatchTimeoutException)
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.NotStored);
        }
    }

    private DocumentReadResult CheckPictures(string text, IReadOnlyList<(string Name, FileReadResult Result)> entries)
    {
        if (entries.Any(entry => entry.Result is FileReadResult.Linked))
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.Linked);
        }

        if (entries.Any(entry => IsNoPictureFile(entry.Name, entry.Result)))
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.NotAPicture);
        }

        if (entries.Any(entry => entry.Result is FileReadResult.TooLarge))
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.PictureTooLarge);
        }

        var pictures = entries.SelectMany(entry => PicturesIn(entry.Name, entry.Result)).ToList();
        if (pictures.Any(picture => PictureFormats.FindFormat(picture.Bytes.Span) != picture.Name.Format))
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.NotAPicture);
        }

        if (pictures.Any(HoldsSecret))
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.PictureHoldsSecret);
        }

        if (entries.Any(entry => entry.Result is FileReadResult.Failed))
        {
            return new DocumentReadResult.Refused(AgentDocumentOutcome.NotStored);
        }

        return Accept(text, pictures);
    }

    private static bool IsNoPictureFile(string fileName, FileReadResult result)
    {
        if (result is FileReadResult.NotRegular or FileReadResult.Empty or FileReadResult.Missing)
        {
            return true;
        }

        return !PictureName.TryParse(fileName, out _, out _);
    }

    private static IEnumerable<AcceptedPicture> PicturesIn(string fileName, FileReadResult result)
    {
        if (result is FileReadResult.Content content)
        {
            yield return new AcceptedPicture(PictureName.Parse(fileName), content.Bytes);
        }
    }

    private bool HoldsSecret(AcceptedPicture picture)
    {
        var bytes = Encoding.Latin1.GetString(picture.Bytes.Span);

        try
        {
            return redact(bytes) != bytes || redact(picture.Name.Value) != picture.Name.Value;
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }
}
