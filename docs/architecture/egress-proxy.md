# Egress proxy

## Purpose

The egress proxy is the only way out of the sandbox. Sandbox containers sit on a network with no route to the
outside and no IPv4 address on the host, and the proxy forwards only the hosts on an allowlist. A compromised agent
can then reach the Claude API and the package registries and nothing else.

## How it works

`deploy/compose.yaml` defines the proxy container `apss-proxy` (image `ubuntu/squid:7.2-26.04_stable`) and two
networks. The proxy is attached to both. Nothing is published on the host, because the file has no `ports`.

| Network | Type | Who is attached |
|---|---|---|
| `apss-sandbox` | internal, bridge without an IPv4 address on the host | the proxy and every sandbox container |
| `apss-egress` | ordinary bridge | the proxy only |

Three settings on `apss-sandbox` in `deploy/compose.yaml` keep a container off the host and off the internet.

| Setting | Effect |
|---|---|
| `internal: true` | Docker adds no route to the outside, so a request to an outside address fails. |
| `com.docker.network.bridge.gateway_mode_ipv4: isolated` | The host bridge of the network gets no IPv4 address. Without it the host holds the gateway address of the network and its own services, such as sshd, answer a container on the network. |
| `com.docker.network.bridge.name: br-apss-sandbox` | A fixed bridge name, so `scripts/check-egress.sh` can ask the host for the bridge's IPv4 addresses. |

A container on `apss-sandbox` can therefore reach the other containers on it, by container name, and nothing
else. The proxy is the one container that also sits on `apss-egress`, and that network has a route to the
internet. A sandbox gets the proxy by setting `HTTPS_PROXY` and `https_proxy` to `http://apss-proxy:3128`. A
request that does not use the proxy has nowhere to go.

```mermaid
flowchart LR
    S["Sandbox container"] -- "apss-sandbox, internal" --> P["apss-proxy, Squid"]
    P -- "allowed host" --> I["Internet through apss-egress"]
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

Squid writes `/var/log/squid/access.log` into the named volume `apss-squid-logs`, so the log survives a
restart of the container. To list the denied requests run this.

```bash
docker exec apss-proxy grep TCP_DENIED /var/log/squid/access.log
```

A line has the fields time, elapsed milliseconds, client address, `result/status`, bytes, method, target, user,
hierarchy and content type. A denied HTTPS request looks like this.

```
1796927449.456      0 172.24.0.3 TCP_DENIED/403 1600 CONNECT example.com:443 - HIER_NONE/- text/html
```

`TCP_DENIED/403` means the proxy refused the request and `CONNECT example.com:443` names the host. An allowed
request is logged as `TCP_TUNNEL/200` with the host it was forwarded to.

### Adding a host

A host is added to `deploy/squid.conf` only when a run failed without it and the host is one of these.

- A host on the Claude Code network-config page, namely `api.anthropic.com`, `claude.ai`, `claude.com`,
  `platform.claude.com`, `downloads.claude.ai`, `mcp-proxy.anthropic.com`,
  `http-intake.logs.us5.datadoghq.com` and `browser-intake-us5-datadoghq.com`.
- A NuGet or npm host that restore needs. The push endpoint of a registry (`www.nuget.org` for NuGet) is never added.

Any other host needed by a failed run is the owner's decision. Every host added later gets a line in the
Allowlist table above, naming the run that needed it. Squid reads the file at start, so the proxy is
restarted with `docker compose -f deploy/compose.yaml restart apss-proxy` after a change.

## Configuration

| Item | Value | Where |
|---|---|---|
| Image | `ubuntu/squid:7.2-26.04_stable` | `deploy/compose.yaml` |
| Container name | `apss-proxy` | `deploy/compose.yaml` |
| Proxy URL for sandboxes | `http://apss-proxy:3128` | `http_port 3128` in `deploy/squid.conf` |
| Log volume | `apss-squid-logs`, mounted at `/var/log/squid` | `deploy/compose.yaml` |
| Sandbox bridge | `br-apss-sandbox` with no IPv4 address | `deploy/compose.yaml` |
| Resource labels | `apss.role` is `proxy`, `sandbox-network`, `egress-network` or `proxy-logs` | `deploy/compose.yaml` |

`deploy/squid.conf` is mounted read-only at `/etc/squid/squid.conf`. How to start the proxy is in
[Setup](../operations/setup.md).

## Failure modes

- The proxy needs a few seconds after `docker compose up` before it answers. `scripts/check-egress.sh` repeats
  its first probe every 2 seconds. It checks the 30 second deadline only between probes, and one probe may take up
  to 10 seconds, so the wait can reach about 40 seconds before the script reports anything.
- The bridge `br-apss-sandbox` has no IPv4 address, but it has an IPv6 link-local address (`fe80::`), which the kernel
  assigns on its own. `scripts/check-egress.sh` asks the host only for IPv4 addresses. A sandbox container cannot use
  that address while IPv6 is disabled on its `eth0`. On this PC the command `docker run --rm --pull=never --label
  apss.role=probe --network apss-sandbox --entrypoint cat apss/sandbox:2.1.340 /proc/sys/net/ipv6/conf/all/disable_ipv6`
  prints `0`, but `all` is not what decides. The file for `eth0` reads `1`, `/proc/net/if_inet6` lists only the loopback
  address `::1`, and `docker network inspect apss-sandbox` shows `EnableIPv6` as `false`. The isolation of host services
  from the sandbox therefore depends on Docker leaving IPv6 off for a network that does not enable it (an observation on
  this PC, and the reason is an assumption). A host service that listens on `::` would be reachable on the link-local
  address if a sandbox ever got an IPv6 address on this bridge.
- A sandbox started without the proxy variables cannot reach any host, including the allowed ones.
- The proxy filters by destination host name and does not inspect the traffic. Inside an allowed host the
  agent can send anything, which is the residual risk recorded in ADR 0006.
- `registry.npmjs.org` is both the restore host and the publish channel of npm, and the proxy cannot tell a download
  from a `PUT` inside the tunnel. An injected agent can be given an npm token of the attacker's own, and then `npm
  publish` sends data out of the sandbox to an account the attacker controls. The risk is exfiltration. This stays a
  residual risk until the sandbox restores through a read-only registry mirror.

## Tests

`scripts/check-egress.sh` starts five short-lived `curlimages/curl:8.24.0` containers on `apss-sandbox`, each
with `--rm` and the label `apss.role=probe`, and then asks the host about the bridge. It prints one line per
probe and exits 1 unless the output is exactly these six lines.

| Line | What it proves |
|---|---|
| `allowed https://api.anthropic.com` | an allowlisted host works through the proxy |
| `allowed https://registry.npmjs.org` | a second allowlisted host works through the proxy |
| `blocked https://example.com` | a host that is not on the list is refused by the proxy |
| `blocked https://example.com (no proxy)` | a sandbox that ignores the proxy cannot resolve a host name, so the request fails at name resolution |
| `blocked https://1.1.1.1 (no proxy)` | a sandbox that ignores the proxy and uses a literal IP address still has no route out |
| `blocked host bridge` | `ip -4 -o addr show dev br-apss-sandbox` succeeds on the host and prints nothing, so the bridge has no IPv4 address and no host service is reachable from the network over IPv4. Any IPv4 address on the bridge, or a missing bridge, prints `allowed host bridge` |

## Decisions

- [ADR 0006. Container as the isolation boundary, egress through an allowlisting proxy](../decisions/0006-container-boundary-and-egress-proxy.md)
