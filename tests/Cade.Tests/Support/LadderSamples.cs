using Cade.Application.Ports;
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
        new(
            Path: path, Kind: kind, Rename: oldPath is null ? null : new Rename(oldPath), IsBinary: binary,
            AddedLines: added ?? [], RemovedLines: removed ?? [], Patch: string.Empty);

    public static CheckResult Check(
        string name, CheckStatus status = CheckStatus.Passed, long? exit = 0, string output = "",
        CheckRung rung = CheckRung.Checks) =>
        new(name, rung, status, exit, output);

    public static LadderEvidence Evidence(
        VerificationRules? project = null, IEnumerable<FileChange>? changes = null, IEnumerable<CheckResult>? checks = null,
        TaskSpec? task = null, FileAtCommit? pendingAtBase = null, FileAtCommit? pendingAtHead = null,
        IEnumerable<FileChange>? ownChanges = null) =>
        new(
            Spec: task ?? SampleRun.Task(),
            Project: project ?? SampleRun.Verification(),
            Changes: new ChangeSet([.. changes ?? []]),
            OwnChanges: new ChangeSet([.. ownChanges ?? changes ?? []]),
            Checks: [.. checks ?? []],
            PendingAtBase: pendingAtBase,
            PendingAtHead: pendingAtHead);
}
