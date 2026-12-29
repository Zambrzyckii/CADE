# The sandbox image that Claude Code runs in, with the .NET SDK, Node, tmux, git, Claude Code and the managed
# settings with the push hook. Built only through scripts/build-sandbox-image.sh, which passes the version and
# checksum pins of deploy/cade.env as build arguments. The guard steps stop a build without them.
# CI publishes the stage tools as a public image, so nothing of Claude Code and nothing of CADE belongs in it.
FROM mcr.microsoft.com/dotnet/sdk:10.0-resolute AS tmux
ARG TMUX_VERSION
ARG TMUX_SHA256
RUN test -n "$TMUX_VERSION" && test -n "$TMUX_SHA256" || { echo "build this image with scripts/build-sandbox-image.sh" >&2; exit 1; }
# bison is here only because tmux's configure wants a yacc.
RUN apt-get update \
 && apt-get install -y --no-install-recommends build-essential bison pkg-config libevent-dev libncurses-dev curl ca-certificates \
 && rm -rf /var/lib/apt/lists/*
RUN curl -fsSLo /tmp/tmux.tar.gz "https://github.com/tmux/tmux/releases/download/${TMUX_VERSION}/tmux-${TMUX_VERSION}.tar.gz" \
 && echo "${TMUX_SHA256}  /tmp/tmux.tar.gz" | sha256sum -c - \
 && tar -xzf /tmp/tmux.tar.gz -C /tmp \
 && cd "/tmp/tmux-${TMUX_VERSION}" \
 && ./configure --prefix=/usr/local \
 && make -j"$(nproc)" \
 && make install

FROM mcr.microsoft.com/dotnet/sdk:10.0-resolute AS tools

ARG NODE_VERSION
ARG NODE_SHA256

RUN test -n "$NODE_VERSION" && test -n "$NODE_SHA256" || { echo "build this image with scripts/build-sandbox-image.sh" >&2; exit 1; }

RUN apt-get update \
 && apt-get install -y --no-install-recommends curl ca-certificates xz-utils git less libevent-core-2.1-7t64 libtinfo6 \
 && rm -rf /var/lib/apt/lists/*

# --no-same-owner keeps /usr/local root-owned, so the agent user cannot replace Node.
RUN curl -fsSLo /tmp/node.tar.xz "https://nodejs.org/dist/v${NODE_VERSION}/node-v${NODE_VERSION}-linux-x64.tar.xz" \
 && echo "${NODE_SHA256}  /tmp/node.tar.xz" | sha256sum -c - \
 && tar --no-same-owner -xJf /tmp/node.tar.xz -C /usr/local --strip-components=1 \
 && rm /tmp/node.tar.xz

COPY --from=tmux /usr/local/bin/tmux /usr/local/bin/tmux

FROM tools

ARG AGENT_UID=1000
ARG AGENT_GID=1000
ARG CLAUDE_CODE_VERSION

RUN test -n "$CLAUDE_CODE_VERSION" || { echo "build this image with scripts/build-sandbox-image.sh" >&2; exit 1; }

# userdel -r ubuntu frees uid 1000 for the agent user.
RUN (! id ubuntu >/dev/null 2>&1 || userdel -r ubuntu) \
 && (getent group "${AGENT_GID}" >/dev/null || groupadd -g "${AGENT_GID}" agent) \
 && useradd -m -u "${AGENT_UID}" -g "${AGENT_GID}" -s /bin/bash agent

# mkdir -p comes before COPY --chmod so the mode does not land on the directory.
RUN mkdir -p /etc/claude-code/hooks
COPY --chmod=0644 managed/managed-settings.json /etc/claude-code/managed-settings.json
COPY --chmod=0755 managed/hooks/block-push.sh /etc/claude-code/hooks/block-push.sh
COPY --chmod=0644 managed/hooks/read-command.js /etc/claude-code/hooks/read-command.js

USER agent
RUN curl -fsSL https://claude.ai/install.sh | bash -s "${CLAUDE_CODE_VERSION}"

ENV PATH=/home/agent/.local/bin:$PATH \
    DISABLE_UPDATES=1 \
    CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
WORKDIR /workspace
LABEL cade.role=sandbox-image
RUN false
