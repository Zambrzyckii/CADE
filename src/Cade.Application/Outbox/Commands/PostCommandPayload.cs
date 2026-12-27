using Cade.Application.Intake.Commands;
using Cade.Domain.Repositories;

namespace Cade.Application.Outbox.Commands;

// Number is the issue or the pull request the comment goes to. The handler posts Text alone, Kind is for the page.
public sealed record PostCommandPayload(RepositoryId Repository, IssueNumber Number, OwnerCommandKind Kind, string Text);
