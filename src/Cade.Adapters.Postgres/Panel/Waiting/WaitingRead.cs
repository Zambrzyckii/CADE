using Cade.Adapters.Postgres.Panel.Tasks;

namespace Cade.Adapters.Postgres.Panel.Waiting;

internal sealed record WaitingRead(
    IReadOnlyList<TaskSelectRow> Tasks,
    Dictionary<long, QuestionSelectRow> Questions,
    Dictionary<long, MergeSelectRow> Merges,
    Dictionary<long, SplitSelectRow> Splits,
    IReadOnlyList<WaitingFindingSelectRow> Findings);
