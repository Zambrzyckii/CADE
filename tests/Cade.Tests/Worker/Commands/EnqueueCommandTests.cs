using Cade.Application.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Tests.Worker.Commands;

public sealed class EnqueueCommandTests : IDisposable
{
    private readonly CommandLineFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Enqueue_with_a_broken_harness_fails_before_the_database()
    {
        _fixture.WriteHarnessFile(
            relativePath: Path.Combine("projects", "sample", "policy.json"), content: """{ "defaultCategory": "Code" }""");
        var migrator = new RecordingMigrator();

        var result = await _fixture.RunAsync(
            _fixture.ValidArguments, services => services.RemoveAll<ISchemaMigrator>().AddSingleton<ISchemaMigrator>(migrator));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains(Path.Combine("projects", "sample", "policy.json"), result.Error);
        Assert.Single(result.Error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("", result.Out);
        Assert.False(migrator.Ran);
    }

    private sealed class RecordingMigrator : ISchemaMigrator
    {
        public bool Ran { get; private set; }

        public Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct)
        {
            Ran = true;
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }
}
