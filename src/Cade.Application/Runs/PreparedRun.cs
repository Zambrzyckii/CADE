using Cade.Application.Sandbox;
using Cade.Application.Verification;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Runs;

public sealed record PreparedRun(
    SecretSet Secrets,
    string Prompt,
    HarnessVersion HarnessVersion,
    HarnessLocation Harness,
    SandboxImage Image,
    CommitAuthor Author,
    ProjectVerification Verification,
    IReadOnlyList<SidecarDefinition> Sidecars);
