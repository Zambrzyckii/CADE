# Configuration

This page lists every setting of the worker, how the data and secrets paths are resolved, and the format of the
secrets file. The settings are in `src/Cade.Worker/appsettings.json` under the section `Cade`, and
`src/Cade.Worker/Config/CadeOptions.cs` has one property for each key. Creating the secrets is described in
[Setup](setup.md).

## Settings

`appsettings.json` is copied to the output directory by `src/Cade.Worker/Cade.Worker.csproj`. Any key can be
overridden with an environment variable that has the prefix `Cade__`, for example `Cade__MaxBudgetUsd=0.01`. This
is the standard .NET configuration naming. `Program.cs` builds the configuration with `Host.CreateApplicationBuilder`, with the content root set to
`AppContext.BaseDirectory` so that `appsettings.json` is found next to the program, and binds the section `Cade` to
`CadeOptions`. It then copies `DataRoot` and `SecretsFile` into a `StorageOptions` and calls `StorageLayout.Resolve`
with the process environment. It copies `HarnessPath` into a `HarnessOptions` and calls `ResolvePath` with the current
directory.

| Key | Default | Meaning |
|---|---|---|
| `Image` | `cade/sandbox:2.1.340` | The sandbox image that runs Claude Code |
| `Network` | `cade-sandbox` | The Docker network the sandbox joins, see [Egress proxy](../architecture/egress-proxy.md) |
| `ProxyUrl` | `http://cade-proxy:3128` | The proxy the sandbox uses for outbound traffic |
| `Model` | `claude-sonnet-5-5` | The model passed to `claude --model` |
| `MaxTurns` | `30` | The value of `claude --max-turns` |
| `MaxBudgetUsd` | `2` | The value of `claude --max-budget-usd`, in US dollars |
| `MemoryBytes` | `4294967296` | The memory limit of the sandbox container, 4 GiB |
| `Cpus` | `2` | The CPU limit of the sandbox container |
| `TimeoutSeconds` | `1200` | How long one agent run may take before it is stopped |
| `HarnessPath` | `harness` | The harness folder that is mounted into the sandbox. The run record stores a version stamp of it |
| `DataRoot` | empty | The folder for mirrors, workspaces and runs. Empty means the default below |
| `SecretsFile` | empty | The path of the secrets file. Empty means the default below |
| `CloneUrlTemplate` | `https://github.com/{0}.git` | A `string.Format` template that `GitHubRepositoryHost` fills in. `{0}` is replaced with `<owner>/<name>` |

The GitHub API base URL is not a setting. `GitHubOptions.ApiBaseUrl` in `src/Cade.Adapters.GitHub/GitHubOptions.cs`
has the fixed default `https://api.github.com/`, and `Program.cs` sets only `CloneUrlTemplate` from `CadeOptions`.

## Paths

`StorageLayout.Resolve(options, environment)` in `Cade.Adapters.Local` turns a `StorageOptions` into the paths the
worker uses. It reads the environment from the dictionary it is given, so a test never depends on the process
environment. An empty environment variable counts as unset. `HarnessOptions.ResolvePath(currentDirectory)` in the same
project resolves the harness path.

| Path | Rule |
|---|---|
| `DataRoot` | `DataRoot` from the options when it is not empty, else `$XDG_DATA_HOME/cade`, else `$HOME/.local/share/cade` |
| `SecretsFile` | `SecretsFile` from the options when it is not empty, else `$XDG_CONFIG_HOME/cade/secrets.env`, else `$HOME/.config/cade/secrets.env` |
| `HarnessPath` | `HarnessPath` from the options, made absolute against the current directory when it is relative |
| `Mirrors` | `<DataRoot>/mirrors` |
| `Workspaces` | `<DataRoot>/workspaces` |
| `Runs` | `<DataRoot>/runs` |

`Resolve` throws `InvalidInputException` when a default is needed and neither the XDG variable nor `HOME` is
set. Both locations are outside the repository, which is public and must hold no secrets.

`scripts/preflight.sh` and `scripts/scan-transcript.sh` resolve the two paths with the same rules. `cade_data_root`
and `cade_secrets_file` in `scripts/lib/secrets.sh` read `Cade__DataRoot` and `Cade__SecretsFile` in place of the
options, then the XDG variable, then `HOME`. An empty variable counts as unset. Setting the override variables moves
the worker and both scripts to the same files.

## Secrets file

`ISecretStore.Load()` returns a `SecretSet` with one `Secret` for each key that was registered. `SecretsFileStore` in
`Cade.Adapters.Local` implements the port for a file. Its constructor takes the path and the list of `RequiredSecret`,
and `Program.cs` registers the two keys below. The key names are held by `ClaudeCodeSecretKeys` in
`Cade.Adapters.ClaudeCode` and `GitHubSecretKeys` in `Cade.Adapters.GitHub`. A `SecretKey` accepts uppercase ASCII
letters, digits and `_`, and starts with a letter. A `Secret` never has an empty value.

The `ToString()` of a `Secret` returns `<KEY>(***)` and the one of a `SecretSet` returns `SecretSet(***)`, so a value
does not reach a log through string formatting. `SecretSet.Redact` replaces every value in a text with `***`.

| Key | Held by | Holds |
|---|---|---|
| `CLAUDE_CODE_OAUTH_TOKEN` | `ClaudeCodeSecretKeys.OAuthToken` | The token from `claude setup-token` |
| `CADE_GITHUB_TOKEN` | `GitHubSecretKeys.Token` | The fine-grained GitHub token |

The format is one `KEY=VALUE` per line.

- Blank lines and lines that start with `#` are skipped, and so is a line without `=`.
- The key is trimmed. The value is everything after the first `=`, trimmed, with one pair of surrounding double
  quotes removed.
- Keys that were not registered are ignored.
- When a key appears twice, the later line wins, also when the later value is empty.

`scripts/preflight.sh` and `scripts/scan-transcript.sh` read the file through `read_secret` in
`scripts/lib/secrets.sh`, which applies the same rules line by line, so the scripts and the worker accept and reject
the same files. A value that is missing or empty counts as missing.

`Load` throws `InvalidInputException` when a check fails. The message names the file or the key and never a
value.

| Check | Message names |
|---|---|
| The file does not exist | the path |
| The file mode has any group or other bit set | the path, and tells to run `chmod 600` on it |
| `CLAUDE_CODE_OAUTH_TOKEN` or `CADE_GITHUB_TOKEN` is missing or empty | the path and the key |

The mode rule is the same in `is_private_file` in `scripts/lib/secrets.sh`. It reads `stat -L -c %a` and requires a
`0` in both the group and the other digit, so `700` passes and `640` fails. It is not a fixed `600`.

On Windows `Load` throws `PlatformNotSupportedException`, because the mode check needs Unix permissions.

## Tests

| Class | What it covers |
|---|---|
| `StorageLayoutTests` | the defaults from `HOME`, the XDG variables, explicit options and the error for a missing `HOME`, all with a fake environment dictionary |
| `HarnessOptionsTests` | the relative harness path made absolute against a given current directory |
| `SecretsFileStoreTests` | the file format, the three failing checks, the registered keys and the mode `700`, all with files written under a temporary directory. The tests of the format rules name the step of `read_secret` that mirrors the rule in their failure message |
