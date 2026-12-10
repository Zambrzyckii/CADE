# Configuration

This page lists every setting of the worker, how the data and secrets paths are resolved, and the format of the
secrets file. The settings are in `src/Apss.Worker/appsettings.json` under the section `Apss`, and
`src/Apss.Worker/Config/ApssOptions.cs` has one property for each key. Creating the secrets is described in
[Setup](setup.md).

## Settings

`appsettings.json` is copied to the output directory by `src/Apss.Worker/Apss.Worker.csproj`. Any key can be
overridden with an environment variable that has the prefix `Apss__`, for example `Apss__MaxBudgetUsd=0.01`. This
is the standard .NET configuration naming. `Program.cs` builds the configuration with `Host.CreateApplicationBuilder`, with the content root set to
`AppContext.BaseDirectory` so that `appsettings.json` is found next to the program, and binds the section `Apss` to
`ApssOptions`. It then calls `ApssPaths.Resolve` with the process environment and the current directory.

| Key | Default | Meaning |
|---|---|---|
| `Image` | `apss/sandbox:2.1.340` | The sandbox image that runs Claude Code |
| `Network` | `apss-sandbox` | The Docker network the sandbox joins, see [Egress proxy](../architecture/egress-proxy.md) |
| `ProxyUrl` | `http://apss-proxy:3128` | The proxy the sandbox uses for outbound traffic |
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

`ApssPaths.Resolve(options, environment, currentDirectory)` turns the options into the paths the worker uses. It
reads the environment from the dictionary it is given, so a test never depends on the process environment. An
empty environment variable counts as unset.

| Path | Rule |
|---|---|
| `DataRoot` | `DataRoot` from the options when it is not empty, else `$XDG_DATA_HOME/apss`, else `$HOME/.local/share/apss` |
| `SecretsFile` | `SecretsFile` from the options when it is not empty, else `$XDG_CONFIG_HOME/apss/secrets.env`, else `$HOME/.config/apss/secrets.env` |
| `HarnessPath` | `HarnessPath` from the options, made absolute against the current directory when it is relative |
| `Mirrors` | `<DataRoot>/mirrors` |
| `Workspaces` | `<DataRoot>/workspaces` |
| `Runs` | `<DataRoot>/runs` |

`Resolve` throws `InvalidOperationException` when a default is needed and neither the XDG variable nor `HOME` is
set. The decision behind the locations is [ADR 0017](../decisions/0017-xdg-paths-and-private-secrets-file.md).

## Secrets file

`SecretsFile.Load(path)` reads the file and returns a `Secrets` record with `ClaudeOAuthToken` and `GitHubToken`.
The record's `ToString()` returns `Secrets(***)`, so a value does not reach a log through string formatting.

| Key | Holds |
|---|---|
| `CLAUDE_CODE_OAUTH_TOKEN` | The token from `claude setup-token` |
| `APSS_GITHUB_TOKEN` | The fine-grained GitHub token |

The format is one `KEY=VALUE` per line.

- Blank lines and lines that start with `#` are skipped, and so is a line without `=`.
- The key is trimmed. The value is everything after the first `=`, trimmed, with one pair of surrounding double
  quotes removed.
- Keys other than the two above are ignored.
- When a key appears twice, the later line wins.

`Load` throws `InvalidOperationException` when a check fails. The message names the file or the key and never a
value.

| Check | Message names |
|---|---|
| The file does not exist | the path |
| The file mode has any group or other bit set | the path, and tells to run `chmod 600` on it |
| `CLAUDE_CODE_OAUTH_TOKEN` or `APSS_GITHUB_TOKEN` is missing or empty | the path and the key |

On Windows `Load` throws `PlatformNotSupportedException`, because the mode check needs Unix permissions.

## Tests

| Class | What it covers |
|---|---|
| `ApssPathsTests` | the defaults from `HOME`, the XDG variables, explicit options and the relative harness path, all with a fake environment dictionary |
| `SecretsFileTests` | the file format, the three failing checks and `ToString()`, all with files written under a temporary directory |
