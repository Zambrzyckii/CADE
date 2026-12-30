using System.Globalization;
using System.Runtime.Versioning;
using Cade.Adapters.GitHub;
using Cade.Application;
using Cade.Application.Intake;
using Cade.Application.Night;
using Cade.Application.Ports.Repositories;
using Cade.Worker.Hosting;
using Cade.Worker.Hosting.Loops;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Support.Journeys;

/// <summary>
/// One worker with its real loops, a database of its own and a stand-in for GitHub with one repository.
/// The options of GitHub, the intake and the night skip their validators, which demand https and slower polls.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class JourneyFixture : IAsyncDisposable
{
    private const string SweepSkill = "Sample sweep rules.\n";

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private readonly GitHubStandIn _gitHub;
    private readonly CapturingLoggerProvider _log;
    private RunningWorker? _worker;
    private bool _reported;

    private JourneyFixture(GitHubStandIn gitHub, PipelineFixture pipeline, ShiftedClock clock, CapturingLoggerProvider log)
    {
        _gitHub = gitHub;
        _log = log;
        Pipeline = pipeline;
        Clock = clock;
    }

    public StandInRepository GitHub => _gitHub.Repository;

    public ShiftedClock Clock { get; }

    public PipelineFixture Pipeline { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Without a night of its own a journey gets one that starts in twelve hours, so none runs.
    public static async Task<JourneyFixture> StartAsync(
        ScriptedSandboxRuntime agent, NightOptions? night = null, string? policy = null)
    {
        var scenario = RunScenario.InProcess()
            .WithRuntime(agent)
            .WithHarnessFile("projects/sample/sweep-skill.md", SweepSkill);
        if (policy is not null)
        {
            scenario.WithHarnessFile("projects/sample/policy.json", policy);
        }

        var (clock, log) = (new ShiftedClock(), new CapturingLoggerProvider());
        var gitHub = await GitHubStandIn.StartAsync(scenario.Remote, Ct);
        var gitHubOptions = new GitHubOptions
        {
            ApiBaseUrl = gitHub.BaseAddress.ToString(),
            CloneUrlTemplate = scenario.Remote.Path,
        };
        var configure = (IServiceCollection services) =>
        {
            AddWorker(services);
            services.AddLogging(logging => logging.AddProvider(log));
            services.AddSingleton<TimeProvider>(clock);
            services.AddSingleton(Options.Create(gitHubOptions));
            services.AddSingleton(Options.Create(night ?? NightIn(TimeSpan.FromHours(12))));
            services.AddSingleton<IRepositoryHost, GitHubRepositoryHost>();
        };
        PipelineFixture pipeline;
        try
        {
            pipeline = await PipelineFixture.CreateAsync(scenario, configure);
        }
        catch
        {
            await gitHub.DisposeAsync();
            throw;
        }

        var journey = new JourneyFixture(gitHub, pipeline, clock, log);
        try
        {
            journey._worker = await RunningWorker.StartAsync(scenario.Services);
            return journey;
        }
        catch
        {
            await journey.DisposeAsync();
            throw;
        }
    }

    // A night of four hours that starts after the given time, or already started when it is negative.
    public static NightOptions NightIn(TimeSpan delay)
    {
        var start = DateTimeOffset.UtcNow + delay;
        return new NightOptions { WindowStart = TimeOf(start), WindowEnd = TimeOf(start.AddHours(4)), PollSeconds = 1 };
    }

    // The id of a run holds the second of its start, so the attempt that the comment starts needs a later second.
    public void OwnerComments(int number, string text)
    {
        Clock.Advance(TimeSpan.FromSeconds(2));
        GitHub.Comment(number, text);
    }

    public Task WaitForStateAsync(int issue, string state) =>
        WaitUntilAsync(async () => await StateOfAsync(issue) == state, $"The state {state} of issue {issue}");

    public Task WaitForCommentAsync(int number, string text) =>
        WaitForItemAsync(item => item.Number == number && HasComment(item, text), $"The comment '{text}' on item {number}");

    public Task WaitForLabelAsync(int number, string label) =>
        WaitForItemAsync(item => item.Number == number && item.Labels.Contains(label), $"The label {label} on item {number}");

    public Task<StandInItem> WaitForPullRequestAsync(int issue) =>
        WaitForItemAsync(item => item.Branches?.Head == $"agent/{SlugOf(issue)}", $"The pull request of issue {issue}");

    public async Task<StandInItem> WaitForItemAsync(Func<StandInItem, bool> condition, string what)
    {
        StandInItem? found = null;
        var find = () =>
        {
            found = GitHub.Items.FirstOrDefault(condition);
            return Task.FromResult(found is not null);
        };
        await WaitUntilAsync(find, what);
        return found!;
    }

    // Ends at once when the stand-in could not answer a request or the worker stopped itself.
    public async Task WaitUntilAsync(Func<Task<bool>> condition, string what)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(Deadline);
        var failure = Pipeline.Scenario.Services.GetRequiredService<WorkerFailure>();
        while (_gitHub.Problems.Count > 0 || !await condition())
        {
            failure.ThrowIfRecorded();
            if (deadline.IsCancellationRequested || _gitHub.Problems.Count > 0)
            {
                _reported = true;
                Assert.Fail($"{what} did not come.\n{await ReportAsync()}");
            }

            await Task.Delay(100, Ct);
        }
    }

    public Task<string?> StateOfAsync(int issue) =>
        Pipeline.Scalar<string>("select status from tasks where slug = @slug", new { slug = SlugOf(issue) });

    public Task<string?> ReasonOfAsync(int issue) =>
        Pipeline.Scalar<string>("select status_reason from tasks where slug = @slug", new { slug = SlugOf(issue) });

    public static string SlugOf(int issue) => string.Create(CultureInfo.InvariantCulture, $"sample-issue-{issue}");

    // A request that the stand-in could not answer after the last wait fails the journey here.
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_worker is not null)
            {
                await _worker.DisposeAsync();
            }
        }
        finally
        {
            await _gitHub.DisposeAsync();
            await Pipeline.DisposeAsync();
        }

        if (!_reported)
        {
            Assert.True(_gitHub.Problems.Count == 0, string.Join('\n', _gitHub.Problems));
        }
    }

    private static bool HasComment(StandInItem item, string text) =>
        item.Comments.Exists(comment => comment.Body.Contains(text, StringComparison.Ordinal));

    private static string TimeOf(DateTimeOffset time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static void AddWorker(IServiceCollection services)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Queue:Concurrency"] = "1",
                ["Cade:Queue:PollSeconds"] = "1",
                ["Cade:Queue:MergePollSeconds"] = "1",
                ["Cade:Delivery:ExternalReviewWindowMinutes"] = "1",
                ["Cade:Intake:PollSeconds"] = "1",
                ["Cade:Intake:Repositories:0:Repository"] = StandInRepository.FullName,
            })
            .Build();
        services.AddCadeQueue(configuration).AddCadeIntake(configuration).AddWorkerLoops(configuration).AddMirrorLock();
        services.AddSingleton(Options.Create(IntakeOf(configuration)));
    }

    private static IntakeOptions IntakeOf(IConfiguration configuration) =>
        configuration.GetRequiredSection(IntakeOptions.SectionName).Get<IntakeOptions>()
            ?? throw new InvalidOperationException("The settings of the journey list no repository.");

    private async Task<string> ReportAsync()
    {
        var states = await Pipeline.Strings("select concat_ws(' ', slug, status, status_reason) from tasks order by id");
        var nights = await Pipeline.Strings("select concat_ws(' ', 'night', outcome, reason) from jobs order by id");
        var warnings = _log.Entries
            .Where(entry => entry.Level >= LogLevel.Warning)
            .Select(entry => $"{entry.Message} {entry.Exception?.Message}");
        return string.Join('\n', [.. _gitHub.Problems, .. states, .. nights, .. warnings.TakeLast(10)]);
    }
}
