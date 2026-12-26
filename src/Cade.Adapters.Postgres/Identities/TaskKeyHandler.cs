using System.Data;
using Cade.Domain.Tasks;
using Dapper;
using static Cade.Adapters.Postgres.Identities.IdentityTypeHandlers;

namespace Cade.Adapters.Postgres.Identities;

internal sealed class TaskKeyHandler : SqlMapper.TypeHandler<TaskKey>
{
    public override void SetValue(IDbDataParameter parameter, TaskKey value) => SetBigint(parameter, value.Value);

    public override TaskKey Parse(object value) => new((long)value);
}
