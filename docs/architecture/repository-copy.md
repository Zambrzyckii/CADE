# Repository copy

## Purpose

The repository copy holds the issues, pull requests and labels of a repository in CADE's own database. The port
`IRepositoryCopyStore` in `src/Cade.Application/Ports/Repositories/IRepositoryCopyStore.cs` writes it. `AddPostgres`
registers the port, and nothing calls it yet. `IItemHost` reads the items from the repository host, see
[Items of a repository](git-delivery.md#items-of-a-repository).

## How it works

### Tables

`0012_repository_copy.sql` makes three tables. Their columns are listed in [Database](database.md#repository_copies).

| Table | One row |
|---|---|
| `repository_copies` | a repository, with the times of its readings and its last failure |
| `repository_labels` | a label of a repository |
| `repository_items` | an issue or a pull request of a repository |

The labels and the items of a repository are removed with its row in `repository_copies`.

### Store

`PostgresRepositoryCopyStore` in `src/Cade.Adapters.Postgres/RepositoryCopy/` implements the port. The statements of the
readings are in `CopyReadingSql` and those of the checks are in `CopyChecksSql`. The words of a kind, a state and a
status go to the statements as parameters from their name tables.

The records of the port are in `src/Cade.Application/RepositoryCopy/`.

| Type | What it holds |
|---|---|
| `WatchedRepository` | the `RepositoryId`, the base branch and the owner as a `HostUser` |
| `RepositoryReading` | the `WatchedRepository`, when the reading started and the snapshots of its items |
| `CopyState` | when the repository was last read and last read in full, each null when it never was |
| `ChecksDue` | an item and the head commit whose checks are to be read |
| `CopyIntervals` | `FullEvery` of one hour, `Overlap` of two minutes, `ClosedFor` of thirty days and `ChecksEvery` of ten minutes |

The store uses `ChecksEvery`. Nothing reads the other three intervals yet.

### The contract of the port

A repository is matched without regard to case, because `repo` holds it in lower case.

`FindStateAsync(repository, ct)`

- It gives the `CopyState` of the repository, or null when the repository has no copy.
- A copy that only ever failed has a state with both times null.

`RecordReadingAsync(reading, ct)`

- It writes the repository and the items of the reading in one transaction.
- It makes the row of the repository, or updates its spelling, base branch and owner.
- It sets `read_at` to the start of the reading and clears `failed_at` and `failure`.
- It leaves `full_read_at`, the labels and the items that the reading does not hold.

`RecordFullReadingAsync(reading, labels, ct)`

- It does what `RecordReadingAsync` does and sets `full_read_at` to the start of the reading.
- It removes every item of the repository whose `read_at` is older than the start of the reading.
- It replaces the labels of the repository.
- All of it is one transaction.

`RecordItemAsync(repository, item, readAt, ct)`

- It writes one item with the time it was read.
- It does nothing when the repository has no copy.

`RemoveItemAsync(item, ct)`

- It removes one item, and does nothing when the copy has no such row.

`ListChecksDueAsync(repository, now, ct)`

- It gives the pull requests whose checks are due at `now`, the lowest number first, see
  [Which checks are due](#which-checks-are-due).

`RecordChecksAsync(item, head, status, readAt, ct)`

- It stores the status, the commit it was read for and the time of the reading.
- A null status says that the checks could not be read.
- It does nothing when the copy has no such row.

`RecordFailureAsync(watched, failure, at, ct)`

- It makes the row of the repository, or updates its spelling, base branch and owner.
- It sets `failed_at` and `failure`.
- It leaves the times of the readings, the labels and the items.

`RemoveUnwatchedAsync(watched, ct)`

- It removes the copy of every repository that is not in the list, with its items and labels.
- An empty list removes every copy.

### How a row of an item is written

1. A snapshot replaces the row only when its `ChangedAt` is not older than `changed_at` of the row.
2. An older snapshot moves `read_at` forward and changes nothing else.
3. A snapshot without the detail of a pull request leaves `head_sha`, `head_branch`, `base_branch` and `draft` as they
   are. So a pull request that was closed keeps what its last reading with the detail said.
4. A NUL character is removed from the title and from the text, because a `text` column takes none.
5. No snapshot changes `checks`, `checks_sha` or `checks_read_at`. So `checks` speaks of the head only while
   `checks_sha` equals `head_sha`.

### Which checks are due

Checks are due only for an open pull request with a `head_sha` whose author is the owner of the copy. One of these must
hold too.

- `checks_read_at` is null.
- `checks_sha` is another commit than `head_sha`.
- `checks` is `running`.
- `changed_at` is less than `ChecksEvery` behind `now`.
- `checks_read_at` is at least `ChecksEvery` behind `now`.

## Failure modes

| Situation | What happens |
|---|---|
| The database cannot be reached | The store throws `TransientException`, see [Database](database.md#failure-modes) |
| A stored `head_sha` of a due pull request is no commit id | `ListChecksDueAsync` throws `StoredDataException` with the table `repository_items` and the key `<owner>/<name>#<number>` |

## Tests

`PostgresRepositoryCopyStoreTests` in `tests/Cade.Tests/Adapters/Postgres/RepositoryCopy/` runs against `cade-postgres`
and carries the Postgres trait.

| Test | What it proves |
|---|---|
| `An_older_snapshot_changes_only_the_read_time` | the title stays and `read_at` moves |
| `A_snapshot_without_detail_keeps_the_branches` | a closed pull request keeps its head, both branches and the draft flag |
| `A_full_reading_removes_what_it_did_not_see` | an unseen item goes, the labels are the new list and `full_read_at` is set |
| `A_reading_clears_the_failure_and_a_failure_keeps_the_items` | a failure keeps the items and the next reading clears it |
| `A_failure_of_a_repository_without_a_copy_makes_its_row` | the row holds the failure and no `read_at` |
| `A_nul_character_is_removed_from_title_and_text` | the item is stored without it |
| `A_copy_that_is_no_longer_watched_is_removed` | the other copy goes with its items and labels |
| `An_item_of_a_repository_without_a_copy_is_not_recorded` | no row and no exception |
| `Checks_are_due_while_they_can_change` | each of the five conditions makes a pull request due, and one that meets none is not |
| `Checks_of_another_account_or_a_closed_pull_request_are_never_due` | those and a pull request without a head are never due |
| `A_check_reading_without_a_status_is_stored_as_not_read` | `checks` is null while the commit and the time are stored |
