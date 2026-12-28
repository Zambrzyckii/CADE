# Repository copy

## Purpose

The repository copy holds the issues, pull requests and labels of each watched repository in CADE's own database. The
watched repositories are those of `Cade:Intake:Repositories`. `RepositoryCopier` in
`src/Cade.Application/RepositoryCopy/RepositoryCopier.cs` reads them through `IItemHost`, see
[Items of a repository](git-delivery.md#items-of-a-repository), and writes them through the port `IRepositoryCopyStore`
in `src/Cade.Application/Ports/Repositories/IRepositoryCopyStore.cs`. The worker runs it in a loop once
`Cade:RepositoryCopy:PollSeconds` is above 0. The worker also writes one item of the copy after an outbox action of that
item, see [Actions of an item](outbox.md#actions-of-an-item). The [panel](panel.md) reads the copy through
[the read port](#the-read-port).

## How it works

### The pass

`RepositoryCopier.CopyOnceAsync(ct)` makes one pass and returns a `CopyReport`. It reads the secrets once and asks
`IRepositoryHost.IdentityAsync` for the owner. It removes the copies of repositories that are not watched. Then it takes
the watched repositories one after another, and takes the time once for each.

1. It reads the state of the copy with `FindStateAsync`. The reading is full when the copy was never read in full, or when
   at least `FullEvery` has passed since `full_read_at`.
2. A full reading asks `ListOpenItemsAsync`, `ListChangedItemsAsync` from `ClosedFor` ago, `ListOpenPullRequestsAsync`
   and `ListLabelsAsync`. It keeps every open item and every other item that was closed within `ClosedFor`. An item
   without a close time counts from its last change. It records them with `RecordFullReadingAsync`.
3. Any other reading asks `ListChangedItemsAsync` from `Overlap` before `read_at`, and then `ListOpenPullRequestsAsync`.
   It keeps everything and records it with `RecordReadingAsync`.
4. Where two lists hold the same number, the later list wins. The pull request list is the last, so a pull request is
   stored with its detail.
5. It asks `ListChecksDueAsync`, reads each due check with `ChecksOfAsync` and records it with `RecordChecksAsync`. A read
   that throws `UnavailableException` is recorded as not read and logged.

Any other failure of one repository is recorded with `RecordFailureAsync` and logged, and the next repository is read.
The secrets are redacted from its message. A cancellation ends the pass.

| `CopyReport` | What it counts |
|---|---|
| `Repositories` | the repositories that were read without a failure |
| `Items` | the snapshots that were recorded, also those of a repository whose checks failed afterwards |
| `ChecksRead` | the check readings that answered |
| `Failed` | the repositories that failed |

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

The store uses `ChecksEvery` and the copier uses the other three.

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

`ItemActionRunner` writes a row beside the copier, after an action of the item. It records its reading with
`RecordItemAsync`, so the rules below hold for both writers, and removes the row with `RemoveItemAsync` when GitHub no
longer has the item.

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

### What it costs

| Reading | Requests for one repository |
|---|---|
| A pass between two full readings | 2, or more when a list has more than 100 rows |
| A full reading | 4, or more when a list has more than 100 rows |
| The checks of one pull request | 2, or more when the commit has more than 100 check runs |
| The single reading after an action | 1 for an issue, 2 for a pull request |

With `PollSeconds` at 60 a repository costs about 122 requests an hour for its lists and labels while each list fits in
one page of 100, which is 59 passes of 2 and one full reading of 4. The checks of an open pull request of the owner are read on every pass while one of
them runs and for ten minutes after the pull request changed, which is 120 requests an hour. Otherwise they cost 12 an
hour. The user of the token is asked once for each token in the life of the process.

### The read port

`IRepositoryCopyQueries` in `src/Cade.Application/Ports/Panel/IRepositoryCopyQueries.cs` reads the copy.
`PostgresRepositoryCopyQueries` in `src/Cade.Adapters.Postgres/Panel/Items/` implements it with the statements of
`CopyQuerySql`, and `AddPostgres` registers it. The statements of the actions of an item are in `SentActionSql`, which
reads `outbox_actions`. The port writes nothing. The records of the port are in `src/Cade.Application/Panel/Items/`.

| Type | What it holds |
|---|---|
| `CopiedRepository` | a repository with its base branch and owner, the times of its last reading and failure, the failure and the numbers of its open issues and pull requests |
| `CopiedItem` | an item without its text, with its checks, its task and what is known of its finding |
| `CopiedItemDetail` | a `CopiedItem`, its text and the labels of its repository |
| `SentItemAction` | an outbox action of an item with its type and the last write of its row, as one of `Waiting`, `Done` with the id of a comment and `Failed` with its error |

### The contract of the read port

A repository is matched without regard to case here too.

`ListRepositoriesAsync(ct)`

- It gives every repository that has a copy, in the order of their names.
- A copy that only ever failed is in the answer.

`ListItemsAsync(repository, kind, open, take, ct)`

- It gives at most `take` items of one kind, by number, the highest first.
- With `open` it gives the open items, and without it the closed and the merged ones.
- A repository without a copy gives an empty list.

`ListItemsAmongAsync(items, ct)`

- It gives those of the items that the copy holds.
- They come by repository and then by number, the highest first.

`FindItemAsync(item, ct)`

- It gives the item with its text and the labels of its repository, or null when the copy has no such item.
- The labels include those of CADE.

`LastSentAsync(items, ct)`

- It gives for each of the items the action with the highest `seq`, and no entry for an item without an action.
- A key of the answer is the id that the caller gave, also when its repository is spelled otherwise than in the copy.
- A `skipped` action comes as `Failed`.
- Only a `Done` action of a comment carries the id of a comment, and such an action without one throws `StoredDataException`.
- An empty list gives an empty answer.

`FindSentAsync(item, type, purpose, ct)`

- It gives the action with the key of `OutboxKeys.ForItem`, also when later actions of the item came after it.
- It gives null when no action with that key is stored.

A `CopiedItem` follows these rules.

- `Id.Repository` is spelled as `repository_copies.repository`.
- `ByOwner` is true when `author_id` is the `owner_id` of the copy.
- `PullRequest` is null when the row has no `head_sha`.
- `Checks` is the stored status only while `checks_sha` equals `head_sha`.
- `Task` of an issue is the task of its row in `issues`.
- `Task` of a pull request is the newest task with its number in its repository.
- `IsFinding` is true when a row of `findings` points at the row of the issue in `issues`.
- `HasOpenFinding` is true when the `file_finding` decision of that finding is not made yet.

## Configuration

`RepositoryCopyOptions` binds the section `Cade:RepositoryCopy`. `AddCadeRepositoryCopy` registers it with
`RepositoryCopier` and validates it when the host starts.

| Key | Default | Meaning |
|---|---|---|
| `PollSeconds` | 0 | How long the copier loop waits after each pass. 0 starts no copier. Otherwise from 30 to 3600 |

A value outside that rule gives `Cade:RepositoryCopy:PollSeconds must be 0 or from 30 to 3600.` The loop also needs an
entry in `Cade:Intake:Repositories`. While the loop does not run, also after that list is emptied, the copy changes only through
the reading after an action of an item.

## Failure modes

| Situation | What happens |
|---|---|
| The database cannot be reached | The store throws `TransientException`, see [Database](database.md#failure-modes). The pass ends and the loop logs `The repository copier loop failed and goes on` |
| The secrets or the user of the token cannot be read | The pass ends before the first repository, the loop logs it and the copy stays |
| A list or the labels of one repository cannot be read | The failure is stored with the repository and logged as `Copy of <repository> failed: <message>`. The items stay and the next repository is read |
| The checks of one commit cannot be read | `checks` is null with its time, `Checks of pull request <number> of <repository> not read: <message>` is logged and the repository does not fail |
| A stored `head_sha` of a due pull request is no commit id | `ListChecksDueAsync` throws `StoredDataException` with the table `repository_items` and the key `<owner>/<name>#<number>`, and the repository fails |
| The read port finds a stored value that it cannot read, or a `head_sha` without the rest of the detail | It throws `StoredDataException` with the table and the key of the row, and the request of the panel [fails](panel.md#a-request-that-fails) |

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

`RepositoryCopierTests` in `tests/Cade.Tests/Application/RepositoryCopy/` runs the copier on
`PostgresRepositoryCopyStore`, `FakeItemHost` and `FakeRepositoryHost` and carries the Postgres trait.

| Test | What it proves |
|---|---|
| `The_first_pass_is_a_full_reading` | the items and the labels are stored |
| `A_later_pass_asks_only_for_what_changed` | the changed list is asked from two minutes before the first reading, and the open list and the labels are not asked again |
| `A_full_reading_comes_again_after_an_hour` | the open list and the labels are asked again after 61 minutes |
| `An_item_closed_long_ago_is_not_kept` | an item closed 31 days ago gets no row |
| `The_pull_request_list_wins_over_the_issue_list` | the row has the head and both branches |
| `A_failing_repository_is_recorded_and_the_next_one_is_read` | the failure is stored without the token and the second repository has its items |
| `Checks_that_cannot_be_read_are_stored_as_not_read` | `checks` is null with its time and the repository does not fail |
| `A_repository_that_left_the_settings_loses_its_copy` | its copy is gone after the pass |

`RepositoryCopyOptionsTests` in the same folder needs nothing. `Zero_and_thirty_to_an_hour_are_valid` and
`Any_other_number_is_refused` prove the rule of `PollSeconds`.

`PostgresRepositoryCopyQueriesTests` in `tests/Cade.Tests/Adapters/Postgres/Panel/Items/` runs against `cade-postgres`
and carries the Postgres trait.

| Test | What it proves |
|---|---|
| `An_item_finds_its_task_without_regard_to_case` | an issue and a pull request carry their tasks although the task and the call spell the repository otherwise, and their id has the spelling of the copy |
| `A_pull_request_takes_its_newest_task` | of two tasks with its number the newer one |
| `Checks_of_another_commit_read_as_not_read` | `Checks` is null when the checks were read for another commit than the head |
| `A_closed_list_holds_the_merged_ones` | a closed and a merged pull request, the higher number first, and no open one and no issue |
| `A_finding_is_open_until_its_decision_is_made` | `IsFinding` and `HasOpenFinding` of an issue with an open filing, of one with an accepted filing and of one without a finding |
