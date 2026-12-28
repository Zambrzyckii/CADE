using System.Text;
using Cade.Application.Panel.AgentDocuments;
using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Adapters.Local.Runs.AgentDocuments;

internal sealed class DocumentCopy(string directory)
{
    private const string TextFile = "document.md";
    private const string PicturesFolder = "pictures";

    public static DocumentCopy? FindBeside(string recordPath)
    {
        var runFolder = Path.GetDirectoryName(recordPath);
        return string.IsNullOrEmpty(runFolder)
            ? null
            : new DocumentCopy(Path.Combine(runFolder, RunDirectoryLayout.DocumentFolder));
    }

    public void Write(string text, IReadOnlyList<AcceptedPicture> pictures)
    {
        try
        {
            var pictureFolder = Path.Combine(directory, PicturesFolder);
            Directory.CreateDirectory(pictureFolder);
            File.WriteAllText(Path.Combine(directory, TextFile), text);

            foreach (var picture in pictures)
            {
                File.WriteAllBytes(Path.Combine(pictureFolder, picture.Name.Value), picture.Bytes.Span);
            }
        }
        catch
        {
            Remove();
            throw;
        }
    }

    public string? FindText()
    {
        var file = RegularFiles.Read(Path.Combine(directory, TextFile), AgentDocumentLimits.MaxTextBytes);
        return file is FileReadResult.Content content ? Encoding.UTF8.GetString(content.Bytes.Span) : null;
    }

    public IReadOnlyList<PictureName> ListPictures()
    {
        var names = new List<PictureName>();

        try
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(Path.Combine(directory, PicturesFolder)))
            {
                if (PictureName.TryParse(Path.GetFileName(path), out var name, out _))
                {
                    names.Add(name);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return [.. names.OrderBy(name => name.Value, StringComparer.Ordinal)];
    }

    public AgentPicture? FindPicture(PictureName name)
    {
        var path = Path.Combine(directory, PicturesFolder, name.Value);
        if (RegularFiles.Read(path, AgentDocumentLimits.MaxPictureBytes) is not FileReadResult.Content content)
        {
            return null;
        }

        return PictureFormats.FindFormat(content.Bytes.Span) == name.Format
            ? new AgentPicture(content.Bytes, name.Format)
            : null;
    }

    private void Remove()
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }
    }
}
