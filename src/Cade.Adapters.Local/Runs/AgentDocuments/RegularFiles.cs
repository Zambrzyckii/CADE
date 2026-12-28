namespace Cade.Adapters.Local.Runs.AgentDocuments;

internal static class RegularFiles
{
    public static FileReadResult Read(string path, int maxBytes)
    {
        try
        {
            var entry = new FileInfo(path);
            if (entry.LinkTarget is not null)
            {
                return new FileReadResult.Linked();
            }

            if (Directory.Exists(path))
            {
                return new FileReadResult.NotRegular();
            }

            var length = entry.Length;
            if (length == 0)
            {
                return new FileReadResult.Empty();
            }

            return length > maxBytes ? new FileReadResult.TooLarge() : ReadContent(path, maxBytes);
        }
        catch (FileNotFoundException)
        {
            return new FileReadResult.Missing();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new FileReadResult.Failed(exception.Message);
        }
    }

    private static FileReadResult ReadContent(string path, int maxBytes)
    {
        using var stream = new FileStream(
            path: path,
            mode: FileMode.Open,
            access: FileAccess.Read,
            share: FileShare.ReadWrite,
            bufferSize: 1,
            options: FileOptions.None);
        if (!stream.CanSeek)
        {
            return new FileReadResult.NotRegular();
        }

        var buffer = new byte[maxBytes + 1];
        var length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return length > maxBytes
            ? new FileReadResult.TooLarge()
            : new FileReadResult.Content(buffer.AsMemory(0, length));
    }
}
