using System.Data;
using Cade.Domain.Tasks;
using Dapper;
using static Cade.Adapters.Postgres.Identities.IdentityTypeHandlers;

namespace Cade.Adapters.Postgres.Identities;

internal sealed class IssueKeyHandler : SqlMapper.TypeHandler<IssueKey>
{
    public override void SetValue(IDbDataParameter parameter, IssueKey value) => SetBigint(parameter, value.Value);

    public override IssueKey Parse(object value) => new((long)value);
}
