using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Domain.Repositories;

namespace Cade.Adapters.Local.Harness;

internal sealed class HarnessAutonomyPolicy : IAutonomyPolicy
{
    public AutonomyLevel LevelFor(RepositoryId repository, AutonomyAction action, string category) => AutonomyLevel.Ask;
}
