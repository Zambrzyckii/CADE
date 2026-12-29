namespace Cade.Application.Agents.RoleSettings;

public static class RoleValueChecks
{
    public const decimal BudgetCeilingUsd = 1000;

    public const int BudgetDecimals = 6;

    public const int TimeLimitCeilingSeconds = 86_400;

    private const int FewestTurns = 1;

    private const int ShortestTimeLimitSeconds = 1;

    // Claude Code ignores a level it does not know, so a typing error would stay unseen without this list.
    public static IReadOnlyList<string> EffortLevels { get; } = ["low", "medium", "high", "xhigh", "max"];

    public static IReadOnlyList<string> OfferedModels { get; } =
        ["claude-fable-5-2", "claude-opus-5-6", "claude-sonnet-5-6", "claude-haiku-5-5"];

    public static IReadOnlyList<BrokenValue> BrokenBy(RoleValues values) => Broken(values, rowFileModel: null);

    public static IReadOnlyList<BrokenValue> BrokenByRow(RoleValues values, string fileModel) => Broken(values, fileModel);

    private static List<BrokenValue> Broken(RoleValues values, string? rowFileModel)
    {
        var broken = new List<BrokenValue>();

        if (string.IsNullOrWhiteSpace(values.Model))
        {
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.Model), Rule: "must not be empty"));
        }
        else if (rowFileModel is not null && !IsOffered(values.Model, rowFileModel))
        {
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.Model), Rule: "must be one of the offered models"));
        }

        if (!EffortLevels.Contains(values.Effort, StringComparer.Ordinal))
        {
            var rule = $"must be one of {string.Join(", ", EffortLevels)}";
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.Effort), Rule: rule));
        }

        if (values.MaxTurns < FewestTurns)
        {
            var rule = $"must be at least {FewestTurns}";
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.MaxTurns), Rule: rule));
        }

        if (values.MaxBudgetUsd is not > 0)
        {
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.MaxBudgetUsd), Rule: "must be above 0"));
        }

        if (values.MaxBudgetUsd > BudgetCeilingUsd)
        {
            var rule = $"must be at most {BudgetCeilingUsd}";
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.MaxBudgetUsd), Rule: rule));
        }

        if (rowFileModel is not null && decimal.Round(values.MaxBudgetUsd, BudgetDecimals) != values.MaxBudgetUsd)
        {
            var rule = $"must have at most {BudgetDecimals} decimals";
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.MaxBudgetUsd), Rule: rule));
        }

        if (values.TimeoutSeconds < ShortestTimeLimitSeconds)
        {
            var rule = $"must be at least {ShortestTimeLimitSeconds}";
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.TimeoutSeconds), Rule: rule));
        }

        if (values.TimeoutSeconds > TimeLimitCeilingSeconds)
        {
            var rule = $"must be at most {TimeLimitCeilingSeconds}";
            broken.Add(new BrokenValue(Key: nameof(AgentProfileOptions.TimeoutSeconds), Rule: rule));
        }

        return broken;
    }

    private static bool IsOffered(string model, string fileModel) =>
        OfferedModels.Contains(model, StringComparer.Ordinal) || string.Equals(model, fileModel, StringComparison.Ordinal);
}
