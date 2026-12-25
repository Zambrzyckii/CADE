using System.Data;
using Cade.Domain.Repositories.PullRequests;
using Dapper;
using static Cade.Adapters.Postgres.Identities.IdentityTypeHandlers;

namespace Cade.Adapters.Postgres.Identities;

internal sealed class PullRequestNumberHandler : SqlMapper.TypeHandler<PullRequestNumber>
{
    public override void SetValue(IDbDataParameter parameter, PullRequestNumber value) => SetInteger(parameter, value.Value);

    public override PullRequestNumber Parse(object value) => new((int)value);
}
