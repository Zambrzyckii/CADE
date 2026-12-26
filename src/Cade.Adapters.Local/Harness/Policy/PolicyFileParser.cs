using Cade.Application.Policy;
using Cade.Domain;
using Cade.Domain.Tasks;
using static Cade.Adapters.Local.Harness.ProjectFiles;

namespace Cade.Adapters.Local.Harness.Policy;

internal static class PolicyFileParser
{
    public static ProjectPolicy Parse(string path, string json)
    {
        var document = Deserialize<PolicyDocument>(path, json);
        var neverAlone = NeverAloneRules(path, document.NeverAlone);
        var routine = RoutineCategories(path, document.Routine);

        var fallback = document.DefaultCategory;
        if (!Slug.TryParse(fallback, out _) || NeverAloneCategory.All.Contains(fallback))
        {
            throw Invalid(path, $"defaultCategory '{fallback}' must be lowercase words joined by '-' and not a never-alone name");
        }

        return new ProjectPolicy(
            neverAlone, routine, fallback, ExternalReviewers(path, document.ExternalReviewers),
            SelfStart(path, document.SelfStart));
    }

    private static List<NeverAloneRule> NeverAloneRules(string path, List<NeverAloneDocument> documents)
    {
        var categories = new HashSet<string>(StringComparer.Ordinal);
        var rules = new List<NeverAloneRule>();
        foreach (var rule in documents)
        {
            if (!NeverAloneCategory.Configurable.Contains(rule.Category))
            {
                throw Invalid(path,
                    $"category '{rule.Category}' does not take paths, the categories that do are "
                    + $"{string.Join(", ", NeverAloneCategory.Configurable)}");
            }

            if (!categories.Add(rule.Category))
            {
                throw Invalid(path, $"category '{rule.Category}' is listed twice");
            }

            if (rule.Paths.Count == 0)
            {
                throw Invalid(path, $"category '{rule.Category}' needs at least one path");
            }

            rules.Add(new NeverAloneRule(rule.Category, Globs(path, rule.Paths)));
        }

        return rules;
    }

    private static List<RoutineCategory> RoutineCategories(string path, List<RoutineDocument> documents)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var categories = new List<RoutineCategory>();
        foreach (var category in documents)
        {
            var name = category.Name;
            if (!Slug.TryParse(name, out _))
            {
                throw Invalid(path, $"routine category '{name}' must be lowercase words joined by '-'");
            }

            if (NeverAloneCategory.All.Contains(name))
            {
                throw Invalid(path, $"routine category '{name}' uses a never-alone name");
            }

            if (!names.Add(name))
            {
                throw Invalid(path, $"routine category '{name}' is listed twice");
            }

            var kinds = category.Kinds.Select(kind => RoutineKind(path: path, name: name, kind: kind)).ToList();
            if (category.MaxLines < 1)
            {
                throw Invalid(path, $"routine category '{name}' maxLines must be at least 1");
            }

            if (category.Labels.Any(string.IsNullOrWhiteSpace))
            {
                throw Invalid(path, $"routine category '{name}' has an empty label");
            }

            if (category.OnlyPaths.Count == 0 && kinds.Count == 0 && category.Labels.Count == 0 && category.MaxLines is null)
            {
                throw Invalid(path, $"routine category '{name}' needs at least one condition");
            }

            categories.Add(new RoutineCategory(name, Globs(path, category.OnlyPaths), kinds, category.Labels, category.MaxLines));
        }

        return categories;
    }

    private static List<long> ExternalReviewers(string path, List<long> ids)
    {
        var listed = new HashSet<long>();
        foreach (var id in ids)
        {
            if (id < 1)
            {
                throw Invalid(path, $"externalReviewers id {id} must be at least 1");
            }

            if (!listed.Add(id))
            {
                throw Invalid(path, $"externalReviewers id {id} is listed twice");
            }
        }

        return ids;
    }

    private static SelfStartGate SelfStart(string path, SelfStartDocument? document) => document switch
    {
        null => SelfStartGate.Default,
        SelfStartDocument.Open => new SelfStartGate.Open(),
        SelfStartDocument.Thresholds thresholds => SelfStartThresholds(path, thresholds),
        _ => throw new ArgumentOutOfRangeException(nameof(document), document, "Unknown self-start document."),
    };

    private static SelfStartGate.Thresholds SelfStartThresholds(string path, SelfStartDocument.Thresholds document)
    {
        if (document.MinimumPullRequests < 1)
        {
            throw Invalid(path, "selfStart minimumPullRequests must be at least 1");
        }

        if (document.MinimumMergedAsIsPercent is < 1 or > 100)
        {
            throw Invalid(path, "selfStart minimumMergedAsIsPercent must be between 1 and 100");
        }

        return new SelfStartGate.Thresholds(
            MinimumPullRequests: document.MinimumPullRequests,
            MinimumMergedAsIsPercent: document.MinimumMergedAsIsPercent);
    }

    private static TaskKind RoutineKind(string path, string name, string kind) =>
        TaskKindNames.TryParse(kind, out var parsed) && parsed != TaskKind.Epic
            ? parsed
            : throw Invalid(path, $"routine category '{name}' kind '{kind}' must be one of spec, feature, fix, chore");
}
