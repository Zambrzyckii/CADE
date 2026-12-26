using System.Data;
using Dapper;

namespace Cade.Adapters.Postgres.Identities;

/// <summary>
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

    internal static void SetBigint(IDbDataParameter parameter, long value)
    {
        parameter.DbType = DbType.Int64;
        parameter.Value = value;
    }

    internal static void SetInteger(IDbDataParameter parameter, int value)
    {
        parameter.DbType = DbType.Int32;
        parameter.Value = value;
    }
}
