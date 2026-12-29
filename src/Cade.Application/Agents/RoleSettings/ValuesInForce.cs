namespace Cade.Application.Agents.RoleSettings;

public abstract record ValuesInForce(RoleValues Values)
{
    public static ValuesInForce Between(RoleValues file, StoredRoleValues? row)
    {
        if (row is null)
        {
            return new FromFile(file);
        }

        var broken = RoleValueChecks.BrokenByRow(row.Values, file.Model);

        return broken.Count == 0 ? new FromRow(row) : new RowRefused(file, row, broken);
    }

    public sealed record FromFile(RoleValues Values) : ValuesInForce(Values);

    public sealed record FromRow(StoredRoleValues Row) : ValuesInForce(Row.Values);

    public sealed record RowRefused(RoleValues Values, StoredRoleValues Row, IReadOnlyList<BrokenValue> Broken)
        : ValuesInForce(Values);
}
