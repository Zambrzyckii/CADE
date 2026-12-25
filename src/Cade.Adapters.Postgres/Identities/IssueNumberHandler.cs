using System.Data;
using Cade.Domain.Repositories;
using Dapper;
using static Cade.Adapters.Postgres.Identities.IdentityTypeHandlers;

namespace Cade.Adapters.Postgres.Identities;

internal sealed class IssueNumberHandler : SqlMapper.TypeHandler<IssueNumber>
{
    public override void SetValue(IDbDataParameter parameter, IssueNumber value) => SetInteger(parameter, value.Value);

    public override IssueNumber Parse(object value) => new((int)value);
}
