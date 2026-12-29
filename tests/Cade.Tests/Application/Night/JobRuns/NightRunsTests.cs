using System.Runtime.Versioning;
using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Night.JobRuns;
using Cade.Application.Ports.Night;
using Cade.Application.Ports.Runs;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Tests.Application.Night.JobRuns;

[SupportedOSPlatform("linux")]
public sealed class NightRunsTests
{
    [Fact]
    public async Task A_night_reserves_the_budget_that_its_run_gets()
    {
        var store = new FakeRoleSettingsStore();
        var reviewer = new RoleValues(
            Model: "claude-sonnet-5-5", Effort: "high", MaxTurns: 15, MaxBudgetUsd: 9m, TimeoutSeconds: 600);
        store.Add(AgentRole.Reviewer, reviewer);
        var ledger = new RecordingJobLedger(() => store.Add(AgentRole.Reviewer, reviewer with { MaxBudgetUsd = 1m }));
        await using var scenario = RunScenario.InProcess().ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IRoleSettingsStore>(store));
            services.Replace(ServiceDescriptor.Singleton<IJobLedger>(ledger));
        });
        var request = scenario.ReviewRequest(CommitId.Parse(SampleRun.BaseCommit), "the diff", null);

        await scenario.Services.GetRequiredService<NightRuns>()
            .RunAsync(new JobKey(1), request, TestContext.Current.CancellationToken);

        Assert.Equal([9m], ledger.StartedBudgets);
        var arguments = Assert.Single(scenario.Sandbox!.StartedSpecs).Command.Arguments.ToList();
        Assert.Equal("9", arguments[arguments.IndexOf("--max-budget-usd") + 1]);
        Assert.Equal(9m, Assert.Single(ledger.Costs).BudgetUsd);
    }
}
