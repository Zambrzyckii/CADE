using Cade.Domain.Errors;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Domain.Workspaces;

public sealed class WorkspaceLocationTests
{
    [Fact]
    public void Valid_path_parses()
    {
        var location = WorkspaceLocation.Parse("/data/workspaces/t1");

        Assert.Equal("/data/workspaces/t1", location.Value);
        Assert.Equal("/data/workspaces/t1", location.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Empty_path_is_rejected(string value)
    {
        var error = Assert.Throws<InvalidInputException>(() => WorkspaceLocation.Parse(value));

        Assert.Contains("Workspace location", error.Message);
    }

    [Fact]
    public void WorkspaceLocation_rejects_an_empty_path()
    {
        var error = Assert.Throws<InvalidInputException>(() => WorkspaceLocation.Parse(""));

        Assert.Equal("Workspace location '' is invalid, it must not be empty or whitespace.", error.Message);
    }
}
