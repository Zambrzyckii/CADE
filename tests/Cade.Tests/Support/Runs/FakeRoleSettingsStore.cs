using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Ports.Runs;

namespace Cade.Tests.Support.Runs;

internal sealed class FakeRoleSettingsStore : IRoleSettingsStore
{
    private const decimal OneThatDropsTrailingZeros = 1.0000000000000000000000000000m;

    private readonly Lock _gate = new();
    private readonly List<StoredRoleValues> _rows = [];
    private readonly Dictionary<AgentRole, RoleValues> _defaults = [];

    public void Add(AgentRole role, RoleValues values)
    {
        lock (_gate)
        {
            _rows.Add(Row(_rows.Count + 1, role, values, DateTimeOffset.UtcNow));
        }
    }

    public Task<StoredRoleValues?> FindNewestAsync(AgentRole role, CancellationToken ct)
    {
        lock (_gate)
        {
            return Task.FromResult(NewestOf(role, _rows));
        }
    }

    public Task<IReadOnlyList<StoredRoleValues>> ListNewestAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            IReadOnlyList<StoredRoleValues> newest = [.. _rows.GroupBy(row => row.Role).Select(rows => rows.Last())];
            return Task.FromResult(newest);
        }
    }

    public Task<IReadOnlyList<StoredRoleValues>> ListChangesAsync(int take, CancellationToken ct)
    {
        lock (_gate)
        {
            IReadOnlyList<StoredRoleValues> changes = [.. Enumerable.Reverse(_rows).Take(take)];
            return Task.FromResult(changes);
        }
    }

    public Task<SettingsWriteResult> RecordAsync(IReadOnlyList<NewRoleValues> changes, CancellationToken ct)
    {
        lock (_gate)
        {
            return Task.FromResult(Record(changes));
        }
    }

    public Task<IReadOnlyDictionary<AgentRole, RoleValues>> ListDefaultsAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            IReadOnlyDictionary<AgentRole, RoleValues> defaults = new Dictionary<AgentRole, RoleValues>(_defaults);
            return Task.FromResult(defaults);
        }
    }

    public Task RecordDefaultsAsync(IReadOnlyDictionary<AgentRole, RoleValues> defaults, CancellationToken ct)
    {
        lock (_gate)
        {
            foreach (var (role, values) in defaults)
            {
                _defaults[role] = AsStored(values);
            }
        }

        return Task.CompletedTask;
    }

    private static StoredRoleValues Row(int id, AgentRole role, RoleValues values, DateTimeOffset changedAt) =>
        new(Id: id, Role: role, Values: AsStored(values), ChangedAt: changedAt);

    private static StoredRoleValues? NewestOf(AgentRole role, IEnumerable<StoredRoleValues> rows) =>
        rows.LastOrDefault(row => row.Role == role);

    private static RoleValues AsStored(RoleValues values) =>
        values with { MaxBudgetUsd = values.MaxBudgetUsd / OneThatDropsTrailingZeros };

    private SettingsWriteResult Record(IReadOnlyList<NewRoleValues> changes)
    {
        var rows = new List<StoredRoleValues>(_rows);
        var changedAt = DateTimeOffset.UtcNow;

        foreach (var change in changes)
        {
            var newest = NewestOf(change.Role, rows);

            if (newest?.Values == change.Values)
            {
                continue;
            }

            if (newest?.Id != change.Basis)
            {
                return new SettingsWriteResult.Outdated(change.Role);
            }

            rows.Add(Row(rows.Count + 1, change.Role, change.Values, changedAt));
        }

        var written = rows.Count - _rows.Count;
        _rows.AddRange(rows.Skip(_rows.Count));

        return new SettingsWriteResult.Written(written);
    }
}
