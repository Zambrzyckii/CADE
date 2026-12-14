using Cade.Application.Policy;
using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IAutonomyPolicy
{
    AutonomyLevel LevelFor(RepositoryId repository, AutonomyAction action, string category);
}
