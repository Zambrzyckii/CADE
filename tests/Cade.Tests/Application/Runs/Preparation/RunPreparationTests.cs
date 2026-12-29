using System.Runtime.Versioning;
using Cade.Application.Prompts;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds.Fix;
using Cade.Application.Runs.Kinds.Implement;
using Cade.Application.Runs.Kinds.Review;
using Cade.Application.Runs.Preparation;
using Cade.Application.Tasks;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Application.Runs.Preparation;

[SupportedOSPlatform("linux")]
public sealed class RunPreparationTests
{
    private static readonly string SizeLimit = SizeLimitText.For(SampleRun.Verification());

    private readonly SpyRuntime _runtime = new();

    [Fact]
    public async Task Invalid_secrets_fail_before_any_container_starts()
    {
        await using var scenario = RunScenario.InProcess()
            .WithRuntime(_runtime)
            .WithSecrets("CLAUDE_CODE_OAUTH_TOKEN=test-claude-token\n");

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains("CADE_GITHUB_TOKEN", error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Missing_project_harness_fails_before_any_container_starts()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime).ForRepository("test/other");

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains(Path.Combine("projects", "other", "CLAUDE.md"), error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Missing_git_identity_fails_before_any_container_starts()
    {
        await using var scenario = RunScenario.InProcess()
            .WithRuntime(_runtime)
            .GitIdentityIsMissing("git user.name and user.email must be set");

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains("user.name", error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Invalid_verifiers_file_fails_before_the_run_exists()
    {
        await using var scenario = RunScenario.InProcess()
            .WithRuntime(_runtime)
            .WithHarnessFile(Path.Combine("projects", "sample", "verifiers.json"), "{ \"verifierz\": [] }");

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains(Path.Combine("projects", "sample", "verifiers.json"), error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Fix_failure_holding_a_secret_is_redacted_in_the_prompt()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);
        var token = "ghp_" + new string('Z', 30);

        var prepared = await Prepare(scenario, FixRequest($"build failed with {RunScenario.GitHubToken} and {token}", null));

        Assert.Contains("FIX build failed with *** and *** HANDOFF", prepared.Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(RunScenario.GitHubToken, prepared.Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(token, prepared.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_request_without_a_handoff_says_so()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);

        var prepared = await Prepare(scenario, FixRequest("backend-tests failed", null));

        Assert.EndsWith("HANDOFF " + EarlierHandoff.None, prepared.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Review_request_renders_the_review_template_with_the_review_skill()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);
        var request = ReviewRequest("+added line", "I changed the readme.");

        var prepared = await Prepare(scenario, request);

        Assert.Equal(
            $"REVIEW {SampleRun.ReviewSkill} SIZE {SizeLimit} TASK {request.Spec.Body} "
            + "HANDOFF I changed the readme. DIFF +added line",
            prepared.Prompt);
    }

    [Fact]
    public async Task Implement_request_renders_the_task_template()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);
        var request = Request();

        var prepared = await Prepare(scenario, request);

        Assert.Equal($"test/sample agent/{RunScenario.TaskName} Sample.\n {SizeLimit} {request.Spec.Body}", prepared.Prompt);
    }

    [Fact]
    public async Task Broken_template_fails_before_the_run_exists()
    {
        await using var scenario = RunScenario.InProcess()
            .WithRuntime(_runtime)
            .WithHarnessFile(Path.Combine("prompts", "task.md"), "{{repo}} {{unknown}}");

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains("unknown", error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Prompt_over_the_argument_limit_fails_before_the_run_exists()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);

        var oversized = await Oversized(scenario, FixRequest(new string('x', 130_000), null));

        Assert.StartsWith("The rendered fix prompt has ", oversized.Problem, StringComparison.Ordinal);
        Assert.EndsWith(" bytes, over the limit of 120000.", oversized.Problem, StringComparison.Ordinal);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Prompt_limit_counts_utf8_bytes_not_characters()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);

        var oversized = await Oversized(scenario, FixRequest(new string('\u0142', 70_000), null));

        Assert.Contains("bytes, over the limit of 120000.", oversized.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prompt_at_the_limit_is_accepted()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);
        var request = FixRequest("", null);
        var overhead = System.Text.Encoding.UTF8.GetByteCount((await Prepare(scenario, request)).Prompt);

        var prepared = await Prepare(scenario, FixRequest(new string('x', PromptTemplate.MaxPromptBytes - overhead), null));

        Assert.Equal(PromptTemplate.MaxPromptBytes, System.Text.Encoding.UTF8.GetByteCount(prepared.Prompt));
    }

    private static ContinueRequest ContinueRequest(string? request)
    {
        var (spec, repository, baseBranch, lease) = Request();
        return new ContinueRequest(
            Spec: spec,
            Repository: repository,
            BaseBranch: baseBranch,
            Lease: lease,
            Continue: new ContinueInput(Commit(), FixBriefs.ForOwnerRequest(request)),
            Round: 1);
    }

    [Fact]
    public async Task Continuation_request_holding_a_secret_is_redacted_in_the_prompt()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime);

        var prepared = await Prepare(scenario, ContinueRequest($"Use {RunScenario.GitHubToken} here."));

        Assert.Contains("> Use *** here.", prepared.Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(RunScenario.GitHubToken, prepared.Prompt, StringComparison.Ordinal);
    }

    private static CommitId Commit() => CommitId.Parse(SampleRun.BaseCommit);

    private static ImplementRequest Request() => new(
        TaskSpec.Parse(TaskId.Parse(RunScenario.TaskName), RunScenario.ValidTask, "scenario task"),
        RepositoryId.Parse("test/sample"),
        BranchName.Parse("main"),
        SampleRun.Lease());

    private static FixRequest FixRequest(string failure, string? handoff)
    {
        var (spec, repository, baseBranch, lease) = Request();
        return new FixRequest(
            Spec: spec,
            Repository: repository,
            BaseBranch: baseBranch,
            Lease: lease,
            Fix: new FixInput(Source: SampleRun.Workspace(), Commit: Commit(), Failure: failure, Handoff: handoff),
            Round: 1);
    }

    private static ReviewRequest ReviewRequest(string diff, string? handoff)
    {
        var (spec, repository, baseBranch, lease) = Request();
        return new ReviewRequest(
            Spec: spec,
            Repository: repository,
            BaseBranch: baseBranch,
            Lease: lease,
            Review: new ReviewInput(Commit: Commit(), Diff: diff, Handoff: handoff),
            Round: 1);
    }

    private static async Task<PreparedRun> Prepare(RunScenario scenario, RunRequest request) =>
        Assert.IsType<RunPreparationResult.Prepared>(await PrepareAsync(scenario, request)).Run;

    private static async Task<RunPreparationResult.OversizedPrompt> Oversized(RunScenario scenario, RunRequest request) =>
        Assert.IsType<RunPreparationResult.OversizedPrompt>(await PrepareAsync(scenario, request));

    private static Task<RunPreparationResult> PrepareAsync(RunScenario scenario, RunRequest request) =>
        scenario.Services.GetRequiredService<RunPreparation>().PrepareAsync(request, TestContext.Current.CancellationToken);
}
