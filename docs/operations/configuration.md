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
`CadeOptions`. It then calls `CadePaths.Resolve` with the process environment and the current directory.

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
| `HarnessPath` | `harness` | The harness folder that is mounted into the sandbox and snapshotted for the run record |
| `DataRoot` | empty | The folder for mirrors, workspaces and runs. Empty means the default below |
| `SecretsFile` | empty | The path of the secrets file. Empty means the default below |
| `CloneUrlTemplate` | `https://github.com/{0}.git` | A `string.Format` template. `{0}` is replaced with `<owner>/<name>` |

## Paths

`CadePaths.Resolve(options, environment, currentDirectory)` turns the options into the paths the worker uses. It
reads the environment from the dictionary it is given, so a test never depends on the process environment. An
empty environment variable counts as unset.

| Path | Rule |
|---|---|
| `DataRoot` | `DataRoot` from the options when it is not empty, else `$XDG_DATA_HOME/cade`, else `$HOME/.local/share/cade` |
| `SecretsFile` | `SecretsFile` from the options when it is not empty, else `$XDG_CONFIG_HOME/cade/secrets.env`, else `$HOME/.config/cade/secrets.env` |
| `HarnessPath` | `HarnessPath` from the options, made absolute against the current directory when it is relative |
| `Mirrors` | `<DataRoot>/mirrors` |
| `Workspaces` | `<DataRoot>/workspaces` |
| `Runs` | `<DataRoot>/runs` |

`Resolve` throws `InvalidOperationException` when a default is needed and neither the XDG variable nor `HOME` is
set. Both locations are outside the repository, which is public and must hold no secrets.

`scripts/preflight.sh` and `scripts/scan-transcript.sh` resolve the two paths with the same rules. `cade_data_root`
and `cade_secrets_file` in `scripts/lib/secrets.sh` read `Cade__DataRoot` and `Cade__SecretsFile` in place of the
options, then the XDG variable, then `HOME`. An empty variable counts as unset. Setting the override variables moves
the worker and both scripts to the same files.

## Secrets file

`SecretsFile.Load(path)` reads the file and returns a `Secrets` record with `ClaudeOAuthToken` and `GitHubToken`.
The record's `ToString()` returns `Secrets(***)`, so a value does not reach a log through string formatting.

| Key | Holds |
|---|---|
| `CLAUDE_CODE_OAUTH_TOKEN` | The token from `claude setup-token` |
| `CADE_GITHUB_TOKEN` | The fine-grained GitHub token |

The format is one `KEY=VALUE` per line.

- Blank lines and lines that start with `#` are skipped, and so is a line without `=`.
- The key is trimmed. The value is everything after the first `=`, trimmed, with one pair of surrounding double
  quotes removed.
- Keys other than the two above are ignored.
- When a key appears twice, the later line wins, also when the later value is empty.

`scripts/preflight.sh` and `scripts/scan-transcript.sh` read the file through `read_secret` in
`scripts/lib/secrets.sh`, which applies the same rules line by line, so the scripts and the worker accept and reject
the same files. A value that is missing or empty counts as missing.

`Load` throws `InvalidOperationException` when a check fails. The message names the file or the key and never a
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
| `CadePathsTests` | the defaults from `HOME`, the XDG variables, explicit options and the relative harness path, all with a fake environment dictionary |
| `SecretsFileTests` | the file format, the three failing checks and `ToString()`, all with files written under a temporary directory |
