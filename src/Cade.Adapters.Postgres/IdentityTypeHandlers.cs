using System.Data;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Adapters.Postgres;

/// <summary>
/// Lets a Dapper parameter take an identity type and writes it as its number, while the row classes keep long and int.
/// A handler reaches neither the elements of an array nor a null nullable, which Dapper sends untyped.
/// Such values go as numbers.
/// </summary>
internal static class IdentityTypeHandlers
{
    private static readonly Lazy<bool> Registration = new(RegisterAll);

    public static void Register() => _ = Registration.Value;

    private static bool RegisterAll()
    {
        SqlMapper.AddTypeHandler(new TaskKeyHandler());
        SqlMapper.AddTypeHandler(new IssueKeyHandler());
        SqlMapper.AddTypeHandler(new IssueNumberHandler());
        SqlMapper.AddTypeHandler(new PullRequestNumberHandler());
        SqlMapper.AddTypeHandler(new CommentIdHandler());
        return true;
    }

    private static void SetBigint(IDbDataParameter parameter, long value)
    {
        parameter.DbType = DbType.Int64;
        parameter.Value = value;
    }

    private static void SetInteger(IDbDataParameter parameter, int value)
    {
        parameter.DbType = DbType.Int32;
        parameter.Value = value;
    }

    private sealed class TaskKeyHandler : SqlMapper.TypeHandler<TaskKey>
    {
        public override void SetValue(IDbDataParameter parameter, TaskKey value) => SetBigint(parameter, value.Value);

        public override TaskKey Parse(object value) => new((long)value);
    }

    private sealed class IssueKeyHandler : SqlMapper.TypeHandler<IssueKey>
    {
        public override void SetValue(IDbDataParameter parameter, IssueKey value) => SetBigint(parameter, value.Value);

        public override IssueKey Parse(object value) => new((long)value);
    }

    private sealed class IssueNumberHandler : SqlMapper.TypeHandler<IssueNumber>
    {
        public override void SetValue(IDbDataParameter parameter, IssueNumber value) => SetInteger(parameter, value.Value);

        public override IssueNumber Parse(object value) => new((int)value);
    }

    private sealed class PullRequestNumberHandler : SqlMapper.TypeHandler<PullRequestNumber>
    {
        public override void SetValue(IDbDataParameter parameter, PullRequestNumber value) => SetInteger(parameter, value.Value);

        public override PullRequestNumber Parse(object value) => new((int)value);
    }

    private sealed class CommentIdHandler : SqlMapper.TypeHandler<CommentId>
    {
        public override void SetValue(IDbDataParameter parameter, CommentId value) => SetBigint(parameter, value.Value);

        public override CommentId Parse(object value) => new((long)value);
    }
}
