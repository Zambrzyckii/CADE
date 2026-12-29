# Role settings

## Purpose

Every run of an agent has five values, which are a model, an effort level, a number of turns, a budget and a time limit.
They belong to the role of the run, and the file of the worker gives them for each of the five roles, see
[Configuration](../operations/configuration.md#validation). CADE can also store them in its database through the port
`IRoleSettingsStore` in `src/Cade.Application/Ports/Runs/IRoleSettingsStore.cs`. No part of the worker or of the panel
calls the port yet, so every run takes its values from the file.

## How it works

### The roles

`AgentRole` in `src/Cade.Application/Agents/AgentRole.cs` names the five roles. `AgentRoleNames` gives the word that a
role is stored under, and `AgentRoles` gives the role of a run kind and the section of a role.

| Role | Stored word | Section | Run kinds |
|---|---|---|---|
| `Writer` | `writer` | `Cade:Agent` | `Implement` and `Fix` |
| `Reviewer` | `reviewer` | `Cade:Review` | `Review` |
| `Planner` | `planner` | `Cade:Plan` | `Plan` |
| `Sweep` | `sweep` | `Cade:Sweep` | `Sweep` |
| `Triage` | `triage` | `Cade:Triage` | `Triage` |

### The rule

`RoleValues` holds the five values of a role. `RoleValueChecks` in
`src/Cade.Application/Agents/RoleSettings/RoleValueChecks.cs` checks them and gives each broken value as a
`BrokenValue`, which is the name of a member of `AgentProfileOptions` and a clause. `BrokenBy` is the rule of the file,
and `AgentProfileOptionsValidator` calls it. `BrokenByRow` is the rule of a stored row, which also takes the model that
the file gives the role.

| Key | What breaks the rule | Clause | Holds for |
|---|---|---|---|
| `Model` | empty or only white space | `must not be empty` | the file and a row |
| `Model` | not in `OfferedModels` and not the model of the file | `must be one of the offered models` | a row |
| `Effort` | not in `EffortLevels` | `must be one of low, medium, high, xhigh, max` | the file and a row |
| `MaxTurns` | below 1 | `must be at least 1` | the file and a row |
| `MaxBudgetUsd` | not above 0 | `must be above 0` | the file and a row |
| `MaxBudgetUsd` | above `BudgetCeilingUsd` | `must be at most 1000` | the file and a row |
| `MaxBudgetUsd` | more than `BudgetDecimals` decimals | `must have at most 6 decimals` | a row |
| `TimeoutSeconds` | below 1 | `must be at least 1` | the file and a row |
| `TimeoutSeconds` | above `TimeLimitCeilingSeconds` | `must be at most 86400` | the file and a row |

`OfferedModels` holds `claude-fable-5-2`, `claude-opus-5-6`, `claude-sonnet-5-6` and `claude-haiku-5-5`. Words are
compared letter for letter.

### The two tables

The migration `0014_role_settings.sql` creates `role_settings` and `role_defaults`, whose columns are listed in
[Database](database.md#role_settings). `role_settings` holds one row for each change of a role, and each row has all five
values. The row of a role with the highest `id` is its newest. No statement updates or deletes a row of `role_settings`.
`role_defaults` holds at most one row for a role, for the values that the role has without a change. Neither table nor
the store checks a value against the rule.

### The store

`PostgresRoleSettingsStore` in `src/Cade.Adapters.Postgres/RoleSettings/` implements the port, and its statements are in
`RoleSettingsSql`. `AddCadeApplication` registers `NoRoleSettingsStore`, which stores nothing, when nothing else is
registered. `AddPostgres` replaces it with the Postgres store, in either order of the two calls. `NoRoleSettingsStore`
finds no row, lists nothing, answers `RecordAsync` with `Written` of 0 and forgets the defaults.

### The contract of the port

A stored row is a `StoredRoleValues`, which holds its id, its role, its values and the time of the change. A change to
store is a `NewRoleValues`, which holds a role, a basis and the values. The basis is the id of the newest row that the
sender read, or null when the role had none.

- `FindNewestAsync` returns the newest row of the role.
- It returns null when the role has no row.
- `ListNewestAsync` returns the newest row of each role that has one, in no promised order.
- `ListChangesAsync` returns at most `take` rows of all roles, the newest first.
- `RecordAsync` stores all of its changes or none.
- It takes the changes in the order of the list.
- A change whose five values are those of the newest row of its role counts as stored and writes nothing, whatever its
  basis says.
- Two budgets with the same number are the same value, so 2 and 2.000000 do not differ.
- Any other change is outdated when the id of the newest row of its role is not its basis.
- No row and a null basis are equal.
- An outdated change ends the call with `Outdated` and its role, and the call stores nothing.
- Every other change becomes a new row.
- A call that stores all of its changes returns `Written` with the number of rows that it inserted.
- Two calls of `RecordAsync` run one after the other.
- A read does not wait for a call of `RecordAsync`.
- Every row of one call has the same time of change, which is the time of the database.
- `ListDefaultsAsync` returns the defaults of each role that has them.
- `RecordDefaultsAsync` stores the defaults of each role of its dictionary and replaces those that exist.
- It leaves the defaults of every other role as they are.
- It stores all of its roles or none, and each row takes the time of the database anew.
- A budget is read back without trailing zeros, so a stored 1.500000 reads as 1.5.

`RecordAsync` works in one transaction. Its first statement is
`lock table role_settings in share row exclusive mode`, which makes a second call and any other insert into the table
wait, and lets a plain read pass.

## Failure modes

| Situation | What happens |
|---|---|
| No connection to the database can be opened | The store throws `TransientException`, see [Database](database.md#failure-modes) |
| A stored row holds a word that `AgentRoleNames` does not know, which the `check` constraints of the two tables refuse | The read throws `StoredDataException` with the table and the key of the row |

## Tests

`PostgresRoleSettingsStoreTests` in `tests/Cade.Tests/Adapters/Postgres/RoleSettings/` runs against `cade-postgres` and
carries the Postgres trait.

| Test | What it proves |
|---|---|
| `The_newest_row_of_a_role_is_the_one_stored_last` | each role gives its last row, a role without a change gives none and the list of changes is newest first |
| `A_change_with_an_old_basis_stores_nothing_at_all` | the change before the outdated one is not stored either |
| `The_same_values_twice_store_one_row` | the second save writes nothing, although its budget is written with more decimals |
| `A_save_waits_for_a_write_that_is_not_committed` | the save waits for the open transaction and then finds its basis outdated |
| `A_stored_budget_reads_back_without_trailing_zeros` | a budget of a row and of the defaults prints as it was given |
| `Every_row_of_one_save_has_one_time` | the rows of three roles share their time |
| `Defaults_are_replaced_and_never_doubled` | a second record of five roles gives five roles with the second values |

The other tests of this page need no service.

| Test | What it proves |
|---|---|
| `AgentRolesTests.Every_run_kind_has_a_role_and_every_role_a_section` | the role of each run kind and the section of each role |
| `EnumNamesTests.Agent_role_names_round_trip` | every stored word reads back as its role |
| `EnumNamesTests.Agent_role_names_are_lowercase` | the five words as they are stored |
| `RoleValueChecksTests.Values_of_today_break_nothing` | the values of the five sections of the worker pass both rules |
| `RoleValueChecksTests.The_file_rule_names_each_broken_value` | each broken value of the file rule with its key and its clause |
| `RoleValueChecksTests.Values_at_the_ceilings_pass` | a budget of 1000 and a time limit of 86400 seconds pass |
| `RoleValueChecksTests.A_row_takes_an_offered_model_or_the_model_of_the_file` | a row refuses any other model, which the file rule accepts |
| `RoleValueChecksTests.A_row_takes_at_most_six_decimals` | a row refuses a seventh decimal, which the file rule accepts |
| `AgentProfileOptionsTests.A_value_above_its_ceiling_fails_validation` | the two messages of the file for a value above its ceiling |
| `SharedValuesTests.Every_model_of_the_worker_file_is_offered` | every model of the worker file is in `OfferedModels` |
