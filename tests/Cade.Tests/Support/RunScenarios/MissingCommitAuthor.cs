using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;

namespace Cade.Tests.Support.RunScenarios;

internal sealed class MissingCommitAuthor(string message) : ICommitAuthorSource
{
    public CommitAuthor Read() => throw new InvalidInputException(message);
}
