using System.Text.Json;
using Cade.Adapters.ClaudeCode.Answers.Verdict;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Domain;

public sealed class EnumNamesTests
{
    [Fact]
    public void Every_value_has_its_snake_case_name_and_reads_back()
    {
        var tables = new[] { typeof(TaskState).Assembly, typeof(OutboxActionType).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Name.EndsWith("Names", StringComparison.Ordinal) && type.GetMethod("Parse") is not null)
            .ToList();

        Assert.NotEmpty(tables);
        foreach (var table in tables)
        {
            var parse = table.GetMethod("Parse")!;
            var name = table.GetMethod("Name", [parse.ReturnType])!;
            foreach (var value in Enum.GetValues(parse.ReturnType))
            {
                var text = Assert.IsType<string>(name.Invoke(null, [value]));

                Assert.Equal((table, SnakeCase($"{value}")), (table, text));
                Assert.Equal(value, parse.Invoke(null, [text]));
            }
        }
    }

    [Fact]
    public void Verdict_schema_names_match_the_tables()
    {
        using var schema = JsonDocument.Parse(ReviewVerdictSchema.Json);
        var properties = schema.RootElement.GetProperty("properties");

        Assert.Equal(Enum.GetValues<ReviewApproval>().Select(ReviewApprovalNames.Name), SchemaNames(properties, "decision"));
        Assert.Equal(
            Enum.GetValues<MergeRecommendation>().Select(MergeRecommendationNames.Name),
            SchemaNames(properties, "recommendation"));
    }

    [Fact]
    public void Unknown_name_throws()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => TaskStateNames.Parse("bogus"));

        Assert.Contains("bogus", ex.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => TaskKindNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => TaskSourceNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => OwnerCommandKindNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PullRequestStateNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => OutboxActionTypeNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => MergeRecommendationNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReviewApprovalNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunKindNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunOutcomeNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingSourceNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingVerdictNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobOutcomeNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobProgressNames.Parse("bogus"));
    }

    [Fact]
    public void Unknown_name_is_not_parsed()
    {
        Assert.False(TaskStateNames.TryParse("bogus", out _));
        Assert.False(TaskKindNames.TryParse("bogus", out _));
        Assert.False(TaskSourceNames.TryParse("bogus", out _));
        Assert.False(OwnerCommandKindNames.TryParse("bogus", out _));
        Assert.False(PullRequestStateNames.TryParse("bogus", out _));
        Assert.False(OutboxActionTypeNames.TryParse("bogus", out _));
        Assert.False(MergeRecommendationNames.TryParse("bogus", out _));
        Assert.False(ReviewApprovalNames.TryParse("bogus", out _));
        Assert.False(RunKindNames.TryParse("bogus", out _));
        Assert.False(RunOutcomeNames.TryParse("bogus", out _));
        Assert.False(FindingSourceNames.TryParse("bogus", out _));
        Assert.False(FindingVerdictNames.TryParse("bogus", out _));
        Assert.False(JobOutcomeNames.TryParse("bogus", out _));
        Assert.False(JobProgressNames.TryParse("bogus", out _));
    }

    private static string SnakeCase(string word) =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(word.Replace("GitHub", "Github", StringComparison.Ordinal));

    private static IEnumerable<string?> SchemaNames(JsonElement properties, string field) =>
        properties.GetProperty(field).GetProperty("enum").EnumerateArray().Select(name => name.GetString());
}
