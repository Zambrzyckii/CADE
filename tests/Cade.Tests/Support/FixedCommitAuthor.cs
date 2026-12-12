using Cade.Application.Ports;
using Cade.Domain.Repositories;

namespace Cade.Tests.Support;

public sealed class FixedCommitAuthor(CommitAuthor author) : ICommitAuthorSource
{
    public CommitAuthor Read() => author;
}
