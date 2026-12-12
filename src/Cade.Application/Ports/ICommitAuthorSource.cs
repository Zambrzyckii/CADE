using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface ICommitAuthorSource
{
    CommitAuthor Read();
}
