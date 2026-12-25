using System.Data;
using Cade.Domain.Repositories;
using Dapper;
using static Cade.Adapters.Postgres.Identities.IdentityTypeHandlers;

namespace Cade.Adapters.Postgres.Identities;

internal sealed class CommentIdHandler : SqlMapper.TypeHandler<CommentId>
{
    public override void SetValue(IDbDataParameter parameter, CommentId value) => SetBigint(parameter, value.Value);

    public override CommentId Parse(object value) => new((long)value);
}
