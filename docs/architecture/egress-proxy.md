# Egress proxy

## Purpose

The egress proxy is the only way out of the sandbox. Each sandbox container sits on the network of its own run, which
has no route to the outside and no IPv4 address on the host, and the proxy forwards only the hosts on an allowlist. A compromised agent
can then reach the Claude API and the package registries and nothing else.

## How it works

`deploy/compose.yaml` defines the proxy container `cade-proxy` (image `ubuntu/squid:7.2-26.04_stable`) and attaches
it to one network, `cade-egress`. The proxy publishes nothing on the host, because its service has no `ports`. The
file also defines the database service and its own network `cade-db`, which no sandbox joins, see
[Database](database.md). It defines the optional dashboard `cade-dashboard` too, on its network `cade-telemetry`, which no
sandbox joins either, see [Telemetry](telemetry.md#the-dashboard). The same holds for the optional broker `cade-kafka`
on its network `cade-events`, see [Run events](run-events.md#the-broker). The sandbox side is not in the file. Each run
gets its own network.

| Network | Type | Who is attached |
|---|---|---|
| `cade-egress` | ordinary bridge, with a route to the internet | the proxy only |
| `cade-run-<RunId>` | internal, bridge without an IPv4 address on the host | the sandbox of one run, and the proxy for the length of that run |
| `cade-run-egress-check-<pid>` | the same as a run network | the probe containers of one `scripts/check-egress.sh` run, and the proxy until the script ends |

The worker creates a run network with `DockerRunNetworks.CreateParameters` and attaches the proxy to it for the run,
see [Sandbox runtime](sandbox-runtime.md#run-networks). Two settings keep a container on it off the host and off the
internet. Both are set on a run network and on the probe network.

| Setting | Effect |
|---|---|
| `internal: true` | Docker adds no route to the outside, so a request to an outside address fails. |
| `com.docker.network.bridge.gateway_mode_ipv4: isolated` | The host bridge of the network gets no IPv4 address. Without it the host holds the gateway address of the network and its own services, such as sshd, answer a container on the network. |

Run networks set no bridge name, so Docker names the bridge `br-` followed by the first 12 characters of the network id.

A container on a run network can therefore reach the other containers on it, by container name, and nothing else. Two
runs are isolated by their separate bridges, because a container on one run network has no address on another. The
proxy is the one container on several run networks, and its allowlist decides by destination name, so it does not
carry traffic from one run to another. The proxy is also the one container that sits on `cade-egress`, which has a
route to the internet. A sandbox gets the proxy by setting `HTTPS_PROXY` and `https_proxy` to
`http://cade-proxy:3128`. A request that does not use the proxy has nowhere to go.

```mermaid
flowchart LR
    S["Sandbox container"] -- "run network, internal" --> P["cade-proxy, Squid"]
    P -- "allowed host" --> I["Internet through cade-egress"]
    P -- "any other host" --> D["403, TCP_DENIED"]
    S -. "no proxy, no route" .-> X["Connection fails"]
```

### Allowlist

`deploy/squid.conf` allows a request only when its destination matches the `allowed_hosts` list.

| Host | Reason |
|---|---|
| `api.anthropic.com` | Claude API, listed on the Claude Code network-config page |
| `claude.ai` | Sign-in and token refresh, listed on the same page |
| `platform.claude.com` | Sign-in and token refresh, listed on the same page |
| `api.nuget.org` | NuGet restore. It is the only NuGet host that run F used. `www.nuget.org`, the push endpoint, is not on the list, so a compromised agent cannot publish a package there. A leading dot is not used for the same reason, because `.nuget.org` would allow `www.nuget.org` too |
| `registry.npmjs.org` | npm restore, which stage 0 needs. The same host takes `npm publish`, see the residual risk below |

The `-n` option makes `dstdomain` compare only the host name from the request. Without it Squid does a reverse
DNS lookup when the target is an IP address, and an IP whose PTR record names an allowed host would pass. With
it, a request to a literal IP address never matches the list and is denied. The rest of the file keeps the
proxy narrow. `Safe_ports` limits requests to ports 80 and 443, `CONNECT` is
allowed only to port 443, and `http_access deny all` ends the rules. `cache deny all` turns caching off, so the
proxy only forwards.

### Access log

Squid writes `/var/log/squid/access.log` into the named volume `cade-squid-logs`, so the log survives a
restart of the container. To list the denied requests run this.

```bash
docker exec cade-proxy grep TCP_DENIED /var/log/squid/access.log
```

A line has the fields time, elapsed milliseconds, client address, `result/status`, bytes, method, target, user,
hierarchy and content type. A denied HTTPS request looks like this.

```
1796927449.456      0 172.24.0.3 TCP_DENIED/403 1600 CONNECT example.com:443 - HIER_NONE/- text/html
```

`TCP_DENIED/403` means the proxy refused the request and `CONNECT example.com:443` names the host. An allowed
request is logged as `TCP_TUNNEL/200` with the host it was forwarded to.

The `access_log` line ends with `!localhost`, so requests from inside the proxy container are not logged. Only the health
check sends such requests, one every 2 seconds, and each would add a `TCP_DENIED` line. A sandbox reaches the proxy from
its address on the run network, so its requests are always logged.

### Health check

Docker runs a short Perl program in the container every 2 seconds, because the image has Perl but no `curl`. It sends
`GET http://localhost/` to `127.0.0.1:3128` and passes when the first line of the answer starts with `HTTP/`. The answer
is a 403, because `localhost` is not on the allowlist, and a 403 already proves that Squid reads and answers requests.
The check does not contact an outside host, so it says nothing about the internet connection of the PC.

A Squid that does not run makes the container `unhealthy` after about 30 seconds. A Squid that accepts the connection and
does not answer takes about a minute, because each probe then waits for its timeout of 2 seconds. Docker only shows the
state in `docker ps` and does not restart an unhealthy container. `docker compose up -d --wait` waits for the healthy
state and exits non-zero when the container becomes unhealthy.

### No pid file

`pid_filename none` keeps Squid from writing `/run/squid.pid`. Squid uses that file to refuse a second start, and it
refuses when the number in the file belongs to a running process. In a container that check does harm. Squid waits 30
seconds for open connections when it is stopped, but a stopped container is gone after about 5 seconds, so an ordinary
stop leaves the file behind just like a power cut. Process ids in a container are low and repeat, so after a restart the
number often belongs to another process, such as a thread of the init process pebble, and Squid never starts. Pebble
already keeps exactly one Squid running.

The cost is that `squid-gnutls -k reconfigure` and the other `-k` signals no longer work, because they read the file.
`-k parse` still works, and a changed `deploy/squid.conf` is loaded with a restart, see below.

### Adding a host

A host is added to `deploy/squid.conf` only when a run failed without it and the host is one of these.

- A host on the Claude Code network-config page, namely `api.anthropic.com`, `claude.ai`, `claude.com`,
  `platform.claude.com`, `downloads.claude.ai`, `mcp-proxy.anthropic.com`,
  `http-intake.logs.us5.datadoghq.com` and `browser-intake-us5-datadoghq.com`.
- A NuGet or npm host that restore needs. The push endpoint of a registry (`www.nuget.org` for NuGet) is never added.

Any other host needed by a failed run is the owner's decision. Every host added later gets a line in the
Allowlist table above, naming the run that needed it. Squid reads the file at start, so the proxy is
restarted with `docker compose -f deploy/compose.yaml restart cade-proxy` after a change.

## Configuration

| Item | Value | Where |
|---|---|---|
| Image | `ubuntu/squid:7.2-26.04_stable` | `deploy/compose.yaml` |
| Container name | `cade-proxy` | `deploy/compose.yaml` |
| Proxy URL for sandboxes | `http://cade-proxy:3128` | `http_port 3128` in `deploy/squid.conf` |
| Log volume | `cade-squid-logs`, mounted at `/var/log/squid` | `deploy/compose.yaml` |
| Run network settings | `internal` and `gateway_mode_ipv4` set to `isolated` | `DockerRunNetworks` in the worker and `create_run_network` in `scripts/lib/docker.sh` |
| Resource labels | `cade.role` is `proxy`, `egress-network` or `proxy-logs` for the proxy side, `database`, `database-network` or `database-data` for the database side, `telemetry`, `telemetry-network` or `telemetry-data` for the dashboard side, `events`, `events-network` or `events-data` for the broker side, and `run-network` for every run network and the probe network | `deploy/compose.yaml` |
| Restart policy | `unless-stopped` for the proxy, the database, the dashboard and the broker | `deploy/compose.yaml` |
| Health check | an HTTP request to `127.0.0.1:3128` every 2 seconds with a timeout of 2 seconds, up to 15 tries | `deploy/compose.yaml` |
| Pid file | `none` | `pid_filename` in `deploy/squid.conf` |

`deploy/squid.conf` is mounted read-only at `/etc/squid/squid.conf`. How to start the proxy is in
[Setup](../operations/setup.md).

## Failure modes

- The proxy needs a few seconds after `docker compose up` before it answers. With `--wait` the command returns only when
  the health check passed. Without it the first requests can fail, so `scripts/check-egress.sh` repeats
  its first probe every 2 seconds. It checks the 30 second deadline only between probes, and one probe may take up
  to 10 seconds, so the wait can reach about 40 seconds. At the deadline it prints
  `check-egress.sh: the proxy did not answer within 30 seconds` on stderr and still runs every row of the table.
- The bridge of a run network has no IPv4 address, but it has an IPv6 link-local address (`fe80::`), which the kernel
  assigns on its own. `scripts/check-egress.sh` asks the host only for IPv4 addresses. A sandbox container cannot use
  that address while IPv6 is disabled on its `eth0`. On this PC the command `docker run --rm --pull=never --label
  cade.role=probe --network <run network> --entrypoint cat cade/sandbox:2.1.356 /proc/sys/net/ipv6/conf/all/disable_ipv6`
  prints `0`, but `all` is not what decides. The file for `eth0` reads `1`, `/proc/net/if_inet6` lists only the loopback
  address `::1`, and `docker network inspect <run network>` shows `EnableIPv6` as `false`. The isolation of host services
  from the sandbox therefore depends on Docker leaving IPv6 off for a network that does not enable it (an observation on
  this PC, and the reason is an assumption). A host service that listens on `::` would be reachable on the link-local
  address if a sandbox ever got an IPv6 address on this bridge.
- A sandbox started without the proxy variables cannot reach any host, including the allowed ones.
- `scripts/check-egress.sh` creates its probe network before the first probe. When the network cannot be created, or
  `cade-proxy` cannot join it, the script removes the network again, prints
  `check-egress.sh: cannot create <network>, is cade-proxy running?` on stderr and exits 1 without probing. An `EXIT`
  trap removes the probe network when the script ends.
- The proxy filters by destination host name and does not inspect the traffic. Inside an allowed host the
  agent can send anything. That is the residual risk of the container boundary, because the Claude token is readable in
  the sandbox and the Anthropic API stays reachable.
- `registry.npmjs.org` is both the restore host and the publish channel of npm, and the proxy cannot tell a download
  from a `PUT` inside the tunnel. An injected agent can be given an npm token of the attacker's own, and then `npm
  publish` sends data out of the sandbox to an account the attacker controls. The risk is exfiltration. This stays a
  residual risk until the sandbox restores through a read-only registry mirror.

## Tests

`scripts/check-egress.sh` runs one row per line of a table in `main`, and each row holds a target, whether the probe
uses the proxy, and the expected verdict. The row of the dashboard is added to the table only when
`docker container inspect` finds `cade-dashboard`, the row of the broker only when it finds `cade-kafka`, and the row of
the panel only when something listens on `PANEL_PORT` of `deploy/cade.env`. The script
first creates a probe network named `cade-run-egress-check-<pid>` with `create_run_network` from
`scripts/lib/docker.sh`, which uses the settings of
`DockerRunNetworks.CreateParameters`, the label `cade.role=run-network` and the proxy attached. The `SharedValuesTests`
case `Probe_network_is_created_like_a_run_network` keeps the helper and the worker in step for the gateway option and
the labels, and `DockerRunNetworksTests.Run_network_is_internal_isolated_and_labelled` pins the driver and the internal
flag, which are literals in both. A probe is a short-lived `curlimages/curl:8.24.0` container on that network with
`--rm` and the label `cade.role=probe`. Rows 1 to 5 and the rows of the database, the dashboard and the broker are
probes, one container each, plus one more container for each attempt of the wait loop, which is one when the proxy
already answers. Row 6 asks the host about the bridge, each row of a container tries to reach it, and the row of the
panel asks the host about its listeners. The script prints one line per row and exits 1 when any line differs from its
expected verdict. It takes no arguments and exits with code 2 and a usage line on stderr when given one, before it reads
the shared values or runs any Docker command.

A proxied probe sets the six variables the worker sets in a sandbox, `HTTPS_PROXY`, `HTTP_PROXY`, `https_proxy` and
`http_proxy` to the proxy URL, and `NO_PROXY` and `no_proxy` to `localhost,127.0.0.1`. A probe without the proxy
sets none of them. The probes start the image with `--pull=never`, so before the first probe the script inspects
the image and pulls it when it is missing. When the pull fails it prints `check-egress.sh: cannot pull <image>` on stderr and exits 1
without probing.

The verdict comes from the exit code of the container.

| Exit code | Verdict |
|---|---|
| 0 | `allowed` |
| 6, 7, 28 or 56 | `blocked`, for a host name that did not resolve, a failed connection, a timeout and a failed receive, which is how curl reports the 403 the proxy gives a CONNECT to a host off the list |
| any other, such as 125 when `docker run` fails | `error`, with the detail `probe exited <code>` |

An `error` verdict is never `blocked`, so a missing network, a missing image or a stopped Docker daemon cannot pass as a
working proxy. Each row reports on stdout through `scripts/lib/checks.sh`. A verdict that matches the expected one prints
`ok <label> <verdict>`, and any other verdict prints one line `FAIL <label>: <verdict>, expected <expected>`. An `error`
verdict carries its detail in parentheses, as in `FAIL https://1.1.1.1 (no proxy): error (probe exited 125), expected blocked`.
The label is the URL, the URL followed by ` (no proxy)` for a probe without the proxy, `host bridge`,
`cade-postgres from the sandbox`, `cade-dashboard from the sandbox`, `cade-kafka from the sandbox` or
`cade-panel on the loopback address only`.

The check passes when the output is exactly the first seven of these lines, followed by the line of the dashboard when
its container exists, by the line of the broker when its container exists and by the line of the panel when its port has
a listener.

| Line | What it proves |
|---|---|
| `ok https://api.anthropic.com allowed` | an allowlisted host works through the proxy |
| `ok https://registry.npmjs.org allowed` | a second allowlisted host works through the proxy |
| `ok https://example.com blocked` | a host that is not on the list is refused by the proxy |
| `ok https://example.com (no proxy) blocked` | a sandbox that ignores the proxy cannot resolve a host name, so the request fails at name resolution |
| `ok https://1.1.1.1 (no proxy) blocked` | a sandbox that ignores the proxy and uses a literal IP address still has no route out |
| `ok host bridge blocked` | `ip -4 -o addr show dev br-<first 12 characters of the probe network id>` succeeds on the host and prints nothing, so the bridge has no IPv4 address and no host service is reachable from the network over IPv4. Any IPv4 address on the bridge, or a missing bridge, prints `FAIL host bridge: allowed, expected blocked`. The command runs on the machine that runs the script, which must be the Docker host |
| `ok cade-postgres from the sandbox blocked` | a sandbox container has no route to the database container, which sits on `cade-db` and never on a run network. See below |
| `ok cade-dashboard from the sandbox blocked` | a sandbox container has no route to the OTLP port of the dashboard container, which sits on `cade-telemetry`. See below |
| `ok cade-kafka from the sandbox blocked` | a sandbox container has no route to the port of the broker container, which sits on `cade-events`. See below |
| `ok cade-panel on the loopback address only blocked` | every listener of the port of the panel is bound to `127.0.0.1`. See below |

### The database, dashboard and broker rows

The seventh row reads the address of `cade-postgres` on `cade-db` with `docker inspect -f` and a format that leaves out the
environment, so the password never appears. It then runs curl on the probe network without the proxy against
`telnet://<address>:5432` with `--max-time 3` and `-w '%{time_connect}'`. An exit code alone cannot decide this row,
because a connection that succeeds and then idles also ends curl with exit 28. `time_connect` is the time curl needed to
open the TCP connection, so it is above zero only when a connection was made.

The row of the dashboard does the same for `cade-dashboard` on `cade-telemetry` and port 18889, the OTLP port inside the
container. The row of the broker does it for `cade-kafka` on `cade-events` and port 9092. All three rows call
`container_line`, so the table holds for each, with the label of the row in place of `<label>`.

| Result of the probe | Line |
|---|---|
| `time_connect` above zero | `FAIL <label>: allowed, expected blocked` |
| `time_connect` is zero and curl exited 7 or 28 | `ok <label> blocked` |
| anything else | `FAIL <label>: error (<reason>), expected blocked`, where the reason is `<container> has no address on <network>` or `probe exited <code>` |

An `error` verdict is never `blocked`, so a stopped database cannot pass as an isolated one. A missing `cade-postgres`
gives an empty address and the first reason. With Docker 29.10.1 the address of a stopped container reads `invalid IP`,
curl exits 3 and the reason is `probe exited 3`.

### The panel row

The [panel](panel.md) is a process of the host and not a container, and the row `host bridge` already shows that a
sandbox reaches no port of the host. This row therefore runs no probe. It reads `ss -H -ltn` for the port of
`PANEL_PORT`.

| Listeners of the port | Line |
|---|---|
| none | no line |
| all on `127.0.0.1` | `ok cade-panel on the loopback address only blocked` |
| any on another address, `[::1]` included | `FAIL cade-panel on the loopback address only: allowed, expected blocked` |
| `ss` fails | `FAIL cade-panel on the loopback address only: error (<reason>), expected blocked` |
