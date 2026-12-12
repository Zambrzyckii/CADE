using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local;
using Cade.Application;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Worker;

public sealed class CompositionTests
{
    [Fact]
    public void Every_port_resolves_from_the_module_extensions()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Agent:Model"] = "claude-sonnet-5-5",
                ["Cade:Agent:MaxTurns"] = "30",
                ["Cade:Agent:MaxBudgetUsd"] = "2",
                ["Cade:Agent:TimeoutSeconds"] = "60",
                ["Cade:Sandbox:Image"] = TestImages.FakeClaude,
                ["Cade:Sandbox:MemoryBytes"] = "536870912",
                ["Cade:Sandbox:Cpus"] = "1",
                ["Cade:Docker:Network"] = DockerTestEnvironment.SandboxNetwork,
                ["Cade:Docker:ProxyUrl"] = "http://cade-proxy:3128",
                ["Cade:Storage:DataRoot"] = "/tmp/cade-composition",
                ["Cade:Storage:SecretsFile"] = "/tmp/cade-composition/secrets.env",
                ["Cade:Harness:Path"] = "harness",
                ["Cade:GitHub:CloneUrlTemplate"] = "https://github.com/{0}.git",
                ["Cade:GitHub:ApiBaseUrl"] = "https://api.github.com/",
            })
            .Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddCadeApplication(configuration)
            .AddClaudeCodeAgent()
            .AddDockerSandbox(configuration)
            .AddFileStorage(configuration)
            .AddGitWorkspaces()
            .AddGitHarness(configuration)
            .AddGitHubDelivery(configuration);
        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.NotNull(provider.GetRequiredService<IAgentCli>());
        Assert.NotNull(provider.GetRequiredService<ICommitAuthorSource>());
        Assert.NotNull(provider.GetRequiredService<IHarness>());
        Assert.NotNull(provider.GetRequiredService<IRepositoryHost>());
        Assert.NotNull(provider.GetRequiredService<IRunOutputStore>());
        Assert.NotNull(provider.GetRequiredService<IRunRecordStore>());
        Assert.NotNull(provider.GetRequiredService<ISandboxRuntime>());
        Assert.NotNull(provider.GetRequiredService<ISecretStore>());
        Assert.NotNull(provider.GetRequiredService<IWorkspaceGit>());
        Assert.NotNull(provider.GetRequiredService<IWorkspaceStore>());
        Assert.NotNull(provider.GetRequiredService<RunService>());
    }

    [Fact]
    public void Git_workspaces_without_file_storage_fail_at_composition()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddGitWorkspaces());

        Assert.Contains("AddFileStorage", exception.Message);
    }
}
