using Apss.Worker.Tasks;

namespace Apss.Tests.Tasks;

public sealed class TaskFileTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Write(string fileName, string title, string sections = "## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n")
    {
        var path = Path.Combine(_dir.Path, fileName);
        File.WriteAllText(path, $"# {title}\n\n{sections}");
        return path;
    }

    [Fact]
    public void Valid_file_loads_id_title_and_body()
    {
        var path = Write("fix-login-page.md", "Fix the login page");

        var task = TaskFile.Load(path);

        Assert.Equal("fix-login-page", task.Id);
        Assert.Equal("Fix the login page", task.Title);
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

        var ex = Assert.Throws<InvalidOperationException>(() => TaskFile.Load(path));

        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void Invalid_file_name_is_rejected()
    {
        var path = Write("Bad_Name.md", "Fix the login page");

        var ex = Assert.Throws<InvalidOperationException>(() => TaskFile.Load(path));

        Assert.Contains("Bad_Name.md", ex.Message);
    }

    [Fact]
    public void Missing_acceptance_criteria_is_rejected()
    {
        var path = Write("t1.md", "Fix the login page", "## Goal\nDo it.\n");

        var ex = Assert.Throws<InvalidOperationException>(() => TaskFile.Load(path));

        Assert.Contains("## Acceptance criteria", ex.Message);
    }
}
