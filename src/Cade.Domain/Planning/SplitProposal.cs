using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Cade.Domain.Tasks;

namespace Cade.Domain.Planning;

public sealed record SplitProposal
{
    public const int MinChildren = 2;
    public const int MaxChildren = 12;

    private const string ChildIdPrefix = "split-child-";

    private SplitProposal(IReadOnlyList<SplitChild> children) => Children = children;

    public IReadOnlyList<SplitChild> Children { get; }

    /// <summary>
    /// Each child must read as a task spec of its own, because it becomes an issue that the intake reads like any other.
    /// The cycle check runs only when every dependency names another child, because any other position would read as a cycle.
    /// </summary>
    public static bool TryCreate(
        IReadOnlyList<SplitChild> children,
        [NotNullWhen(true)] out SplitProposal? proposal,
        out IReadOnlyList<string> problems)
    {
        var found = new List<string>();
        if (children.Count is < MinChildren or > MaxChildren)
        {
            found.Add(
                string.Create(CultureInfo.InvariantCulture, $"the split must have {MinChildren} to {MaxChildren} children"));
        }

        for (var position = 1; position <= children.Count; position++)
        {
            var prefix = string.Create(CultureInfo.InvariantCulture, $"child {position}: ");
            found.AddRange(ChildProblems(children, position).Select(problem => prefix + problem));
        }

        if (HasOnlyOtherChildrenAsDependencies(children) && !TryOrder(children, out _))
        {
            found.Add("the dependencies form a cycle");
        }

        problems = found;
        proposal = found.Count == 0 ? new SplitProposal([.. children]) : null;
        return proposal is not null;
    }

    /// <summary>
    /// Returns the 1-based positions in an order where every child comes after its dependencies, the lower position first.
    /// </summary>
    public IReadOnlyList<int> CreationOrder() =>
        TryOrder(Children, out var order)
            ? order
            : throw new InvalidOperationException("A split proposal has no dependency cycle.");

    private static List<string> ChildProblems(IReadOnlyList<SplitChild> children, int position)
    {
        var child = children[position - 1];
        var problems = new List<string>();
        if (child.Body.Kind == TaskKind.Epic)
        {
            problems.Add("a child cannot be an epic");
        }

        var seen = new HashSet<int>();
        foreach (var dependency in child.DependsOn)
        {
            if (DependencyProblem(children, position, dependency, seen) is { } problem)
            {
                problems.Add(problem);
            }
        }

        if (child.Body.Kind == TaskKind.Feature
            && !child.DependsOn.Any(dependency => IsPosition(children, dependency)
                && children[dependency - 1].Body.Kind == TaskKind.Spec))
        {
            problems.Add("a feature needs a spec child among its dependencies");
        }

        var id = TaskId.Parse(string.Create(CultureInfo.InvariantCulture, $"{ChildIdPrefix}{position}"));
        problems.AddRange(TaskSpec.Problems(id, $"# {child.Body.Title}\n\n{child.Body.Render(null, null, [])}"));
        return problems;
    }

    /// <summary>
    /// A repeated position is refused, because the issue would list the dependency twice, which <see cref="TaskSpec"/> refuses.
    /// </summary>
    private static string? DependencyProblem(
        IReadOnlyList<SplitChild> children, int position, int dependency, HashSet<int> seen) =>
        dependency == position ? "a child cannot depend on itself"
        : !IsPosition(children, dependency)
            ? string.Create(CultureInfo.InvariantCulture, $"depends on {dependency}, which is not a child of the split")
        : !seen.Add(dependency) ? string.Create(CultureInfo.InvariantCulture, $"depends on {dependency} twice")
        : null;

    private static bool HasOnlyOtherChildrenAsDependencies(IReadOnlyList<SplitChild> children) =>
        children.Select((child, index) => child.DependsOn.All(dependency =>
            dependency != index + 1 && IsPosition(children, dependency))).All(valid => valid);

    private static bool IsPosition(IReadOnlyList<SplitChild> children, int position) =>
        position >= 1 && position <= children.Count;

    /// <summary>
    /// Kahn's order with the lowest ready position first.
    /// Returns false when a cycle leaves children that never get ready.
    /// </summary>
    private static bool TryOrder(IReadOnlyList<SplitChild> children, out IReadOnlyList<int> order)
    {
        var placed = new List<int>();
        while (placed.Count < children.Count)
        {
            var next = Enumerable.Range(1, children.Count).FirstOrDefault(position =>
                !placed.Contains(position) && children[position - 1].DependsOn.All(placed.Contains));
            if (next == 0)
            {
                order = [];
                return false;
            }

            placed.Add(next);
        }

        order = placed;
        return true;
    }
}
