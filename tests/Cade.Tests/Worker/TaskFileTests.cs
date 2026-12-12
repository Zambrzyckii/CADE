using Cade.Domain.Errors;
using Cade.Worker.CommandLine;

namespace Cade.Tests.Worker;

public sealed class TaskFileTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Write(string fileName, string title, string sections = "## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n")
    {
        var path = Path.Combine(_dir.Path, fileName);
        File.WriteAllText(path, $"# {title}\n\n{sections}");
        return path;
    }

    [Fact]
    public void Valid_file_loads_id_title_and_body()
    {
        var path = Write("fix-login-page.md", "Fix the login page");

        var task = TaskFile.Read(path);

        Assert.Equal("fix-login-page", task.Id.Value);
        Assert.Equal("Fix the login page", task.Title.Value);
        Assert.Equal(File.ReadAllText(path), task.Body);
    }

    [Theory]
    [InlineData("Fix")]
    [InlineData("fix the login page")]
    [InlineData("Fix the login page.")]
    [InlineData("One two three four five six seven eight nine")]
    public void Invalid_titles_are_rejected(string title)
    {
        var path = Write("t1.md", title);

        var ex = Assert.Throws<InvalidInputException>(() => TaskFile.Read(path));

        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void Invalid_file_name_is_rejected()
    {
        var path = Write("Bad_Name.md", "Fix the login page");

        var ex = Assert.Throws<InvalidInputException>(() => TaskFile.Read(path));

        Assert.Contains("Bad_Name.md", ex.Message);
    }
}
