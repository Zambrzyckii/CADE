using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs;

public sealed record RunReport(
    RunOutcome Outcome, RunRecord Record, SaveResult Save, Workspace? Workspace, CommitId? Commit,
    ArchiveResult? ArchiveResult);
