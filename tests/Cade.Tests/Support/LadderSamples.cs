using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Tasks;

namespace Cade.Tests.Support;

internal static class LadderSamples
{
    public static FileChange Change(
        string path, ChangeKind kind = ChangeKind.Modified, string[]? added = null, string[]? removed = null,
        string? oldPath = null, bool binary = false) =>
        new(path, oldPath, kind, binary, added ?? [], removed ?? [], string.Empty);

    public static CheckResult Check(
        string name, CheckStatus status = CheckStatus.Passed, long? exit = 0, string output = "", CheckRung rung = CheckRung.Verifiers) =>
        new(name, rung, status, exit, output);

    public static LadderEvidence Evidence(
        ProjectVerification? project = null, IEnumerable<FileChange>? changes = null, IEnumerable<CheckResult>? checks = null,
        TaskSpec? task = null, string? pendingAtBase = null, string? pendingAtHead = null, IEnumerable<FileChange>? agentChanges = null) =>
        new(
            task ?? SampleRun.Task(), project ?? SampleRun.Verification(), new ChangeSet([.. changes ?? []]), [.. checks ?? []],
            pendingAtBase, pendingAtHead)
        {
            AgentChanges = agentChanges is null ? null : new ChangeSet([.. agentChanges]),
        };
}
