using System.Runtime.Versioning;
using System.Text;
using Cade.Adapters.Local.Runs;
using Cade.Adapters.Local.Runs.AgentDocuments;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Local.Runs.AgentDocuments;

[SupportedOSPlatform("linux")]
public sealed class FileAgentDocumentStoreTests : IDisposable
{
    private const string Secret = "made-up-secret-value";
    private const string Text = "# Paging\n\nThe list shows 20 rows.\n";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private static readonly byte[] Gif = [.. "GIF89a"u8, 1, 2, 3, 4];

    private readonly TempDir _runs = new();
    private readonly TempDir _outside = new();
    private readonly CapturingLogger<FileAgentDocumentStore> _logger = new();
    private readonly RunId _run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    public FileAgentDocumentStoreTests() => Directory.CreateDirectory(Handoff);

    public void Dispose()
    {
        _runs.Dispose();
        _outside.Dispose();
    }

    private FileAgentDocumentStore Store => new(new RunDirectoryLayout(_runs.Path), _logger);

    private string RunFolder => Path.Combine(_runs.Path, _run.Value);

    private string Handoff => Path.Combine(RunFolder, "handoff");

    private string TextFile => Path.Combine(Handoff, "document.md");

    private string Pictures => Path.Combine(Handoff, "pictures");

    private string CopyFolder => Path.Combine(RunFolder, "document");

    private string RecordPath => Path.Combine(RunFolder, "record.json");

    [Fact]
    public void A_run_without_a_document_keeps_nothing()
    {
        Assert.Null(Keep());
        Assert.False(Directory.Exists(CopyFolder));

        File.WriteAllText(TextFile, "");
        Assert.Null(Keep());
        Assert.False(Directory.Exists(CopyFolder));

        File.Delete(TextFile);
        WritePicture("paging.png", Png);
        Assert.Null(Keep());
        Assert.False(Directory.Exists(CopyFolder));
    }

    [Fact]
    public void A_document_with_a_picture_is_kept()
    {
        File.WriteAllText(TextFile, Text);
        WritePicture("paging.png", Png);

        Assert.Equal(AgentDocumentOutcome.Kept, Keep());
        Assert.Equal(Text, File.ReadAllText(Path.Combine(CopyFolder, "document.md")));
        Assert.Equal(Png, File.ReadAllBytes(Path.Combine(CopyFolder, "pictures", "paging.png")));
    }

    [Fact]
    public void The_copy_holds_no_secret()
    {
        File.WriteAllText(TextFile, $"The token is {Secret}.");

        Assert.Equal(AgentDocumentOutcome.Kept, Keep());
        var copy = File.ReadAllText(Path.Combine(CopyFolder, "document.md"));
        Assert.Contains("[REDACTED]", copy, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, copy, StringComparison.Ordinal);
    }

    [Fact]
    public void A_byte_order_mark_is_not_kept()
    {
        File.WriteAllBytes(TextFile, [.. Encoding.UTF8.Preamble]);
        Assert.Null(Keep());
        Assert.False(Directory.Exists(CopyFolder));

        File.WriteAllBytes(TextFile, [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(Text)]);
        Assert.Equal(AgentDocumentOutcome.Kept, Keep());
        Assert.Equal(Encoding.UTF8.GetBytes(Text), File.ReadAllBytes(Path.Combine(CopyFolder, "document.md")));
    }

    [Fact]
    public void A_picture_that_holds_a_secret_is_refused()
    {
        File.WriteAllText(TextFile, Text);
        WritePicture("paging.png", [.. Png, .. Encoding.Latin1.GetBytes(Secret)]);

        Assert.Equal(AgentDocumentOutcome.PictureHoldsSecret, Keep());
        Assert.False(Directory.Exists(CopyFolder));

        File.Delete(Path.Combine(Pictures, "paging.png"));
        WritePicture($"{Secret}.png", Png);

        Assert.Equal(AgentDocumentOutcome.PictureHoldsSecret, Keep());
        Assert.False(Directory.Exists(CopyFolder));
    }

    [Fact]
    public void A_folder_that_cannot_be_listed_ends_as_not_stored()
    {
        File.WriteAllText(TextFile, Text);
        WritePicture("paging.png", Png);
        File.SetUnixFileMode(Pictures, UnixFileMode.None);

        try
        {
            Assert.Equal(AgentDocumentOutcome.NotStored, Keep());
            Assert.False(Directory.Exists(CopyFolder));
        }
        finally
        {
            File.SetUnixFileMode(Pictures, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Theory]
    [InlineData("a link as the text", AgentDocumentOutcome.Linked)]
    [InlineData("a folder as the text", AgentDocumentOutcome.NotText)]
    [InlineData("a text over the limit", AgentDocumentOutcome.TextTooLarge)]
    [InlineData("bytes that are no UTF-8", AgentDocumentOutcome.NotText)]
    [InlineData("a text with a null character", AgentDocumentOutcome.NotText)]
    [InlineData("a link as the pictures folder", AgentDocumentOutcome.Linked)]
    [InlineData("a file as the pictures folder", AgentDocumentOutcome.NotAPicture)]
    [InlineData("one picture too many", AgentDocumentOutcome.TooManyPictures)]
    [InlineData("a link as a picture", AgentDocumentOutcome.Linked)]
    [InlineData("a folder among the pictures", AgentDocumentOutcome.NotAPicture)]
    [InlineData("a picture without a byte", AgentDocumentOutcome.NotAPicture)]
    [InlineData("a name in upper case", AgentDocumentOutcome.NotAPicture)]
    [InlineData("a name that ends in svg", AgentDocumentOutcome.NotAPicture)]
    [InlineData("a picture over the limit", AgentDocumentOutcome.PictureTooLarge)]
    [InlineData("a text file named as a picture", AgentDocumentOutcome.NotAPicture)]
    [InlineData("a JPEG named as a PNG", AgentDocumentOutcome.NotAPicture)]
    public void A_refused_document_leaves_no_copy(string flaw, AgentDocumentOutcome outcome)
    {
        File.WriteAllText(TextFile, Text);
        Flaws[flaw]();

        Assert.Equal(outcome, Keep());
        Assert.False(Directory.Exists(CopyFolder));
    }

    [Fact]
    public void A_copy_is_read_through_the_record_path()
    {
        KeepADocumentWith(("b.png", Png), ("a.gif", Gif));

        var copy = Store.FindCopy(RecordPath);
        var picture = Store.FindPicture(RecordPath, PictureName.Parse("b.png"));

        Assert.NotNull(copy);
        Assert.Equal(Text, copy.Text);
        Assert.Equal([PictureName.Parse("a.gif"), PictureName.Parse("b.png")], copy.Pictures);
        Assert.NotNull(picture);
        Assert.Equal(Png, picture.Content.ToArray());
        Assert.Equal(PictureFormat.Png, picture.Format);
    }

    [Fact]
    public void Only_an_unchanged_copy_is_served()
    {
        KeepADocumentWith(("b.png", Png));
        var name = PictureName.Parse("b.png");
        var copied = Path.Combine(CopyFolder, "pictures", "b.png");

        Assert.NotNull(Store.FindPicture(RecordPath, name));
        Assert.Null(Store.FindPicture(RecordPath, PictureName.Parse("c.png")));
        Assert.Null(Store.FindPicture("record.json", name));
        Assert.Null(Store.FindCopy("record.json"));

        File.WriteAllText(copied, "not a picture");
        Assert.Null(Store.FindPicture(RecordPath, name));

        File.Delete(copied);
        File.CreateSymbolicLink(copied, Outside("real.png", Png));
        Assert.Null(Store.FindPicture(RecordPath, name));

        File.Delete(copied);
        File.WriteAllBytes(copied, PictureOverTheLimit());
        Assert.Null(Store.FindPicture(RecordPath, name));

        File.Delete(Path.Combine(CopyFolder, "document.md"));
        Assert.Null(Store.FindCopy(RecordPath));

        Directory.Delete(CopyFolder, recursive: true);
        Assert.Null(Store.FindCopy(RecordPath));
        Assert.Null(Store.FindPicture(RecordPath, name));
    }

    private Dictionary<string, Action> Flaws => new()
    {
        ["a link as the text"] = () => File.CreateSymbolicLink(FreedTextFile(), Outside("real.md", "# Outside"u8.ToArray())),
        ["a folder as the text"] = () => Directory.CreateDirectory(FreedTextFile()),
        ["a text over the limit"] = () => File.WriteAllText(TextFile, new string('a', AgentDocumentLimits.MaxTextBytes + 1)),
        ["bytes that are no UTF-8"] = () => File.WriteAllBytes(TextFile, [0xFF, 0xFE, 0xFF]),
        ["a text with a null character"] = () => File.WriteAllText(TextFile, "a\0b"),
        ["a link as the pictures folder"] = () => Directory.CreateSymbolicLink(Pictures, FolderWithAPictureOutside()),
        ["a file as the pictures folder"] = () => File.WriteAllBytes(Pictures, Png),
        ["one picture too many"] = () => WritePictures(AgentDocumentLimits.MaxPictures + 1),
        ["a link as a picture"] = () => File.CreateSymbolicLink(PicturePath("a.png"), Outside("real.png", Png)),
        ["a folder among the pictures"] = () => Directory.CreateDirectory(PicturePath("a.png")),
        ["a picture without a byte"] = () => WritePicture("a.png", []),
        ["a name in upper case"] = () => WritePicture("Shot.PNG", Png),
        ["a name that ends in svg"] = () => WritePicture("a.svg", Png),
        ["a picture over the limit"] = () => WritePicture("a.png", PictureOverTheLimit()),
        ["a text file named as a picture"] = () => WritePicture("a.png", "not a picture"u8.ToArray()),
        ["a JPEG named as a PNG"] = () => WritePicture("a.png", Jpeg),
    };

    private void KeepADocumentWith(params (string Name, byte[] Content)[] pictures)
    {
        File.WriteAllText(TextFile, Text);
        foreach (var (name, content) in pictures)
        {
            WritePicture(name, content);
        }

        Assert.Equal(AgentDocumentOutcome.Kept, Keep());
    }

    private AgentDocumentOutcome? Keep() => Store.Keep(_run, Redact);

    private static string Redact(string text) => text.Replace(Secret, "[REDACTED]", StringComparison.Ordinal);

    private string PicturePath(string name)
    {
        Directory.CreateDirectory(Pictures);
        return Path.Combine(Pictures, name);
    }

    private void WritePicture(string name, byte[] content) => File.WriteAllBytes(PicturePath(name), content);

    private void WritePictures(int count)
    {
        for (var index = 0; index < count; index++)
        {
            WritePicture($"a{index}.png", Png);
        }
    }

    private static byte[] PictureOverTheLimit()
    {
        var content = new byte[AgentDocumentLimits.MaxPictureBytes + 1];
        Png.CopyTo(content, 0);
        return content;
    }

    private string FreedTextFile()
    {
        File.Delete(TextFile);
        return TextFile;
    }

    private string Outside(string name, byte[] content)
    {
        var path = Path.Combine(_outside.Path, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private string FolderWithAPictureOutside()
    {
        Outside("a.png", Png);
        return _outside.Path;
    }
}
