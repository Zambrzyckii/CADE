FROM mcr.microsoft.com/dotnet/sdk:10.0-noble

ARG AGENT_UID=1000
ARG AGENT_GID=1000
ARG CLAUDE_CODE_VERSION
ARG NODE_VERSION
ARG NODE_SHA256

RUN test -n "$CLAUDE_CODE_VERSION" && test -n "$NODE_VERSION" && test -n "$NODE_SHA256" || { echo "build this image with scripts/build-sandbox-image.sh" >&2; exit 1; }

RUN apt-get update \
 && apt-get install -y --no-install-recommends curl ca-certificates xz-utils git \
 && rm -rf /var/lib/apt/lists/*

RUN curl -fsSLo /tmp/node.tar.xz "https://nodejs.org/dist/v${NODE_VERSION}/node-v${NODE_VERSION}-linux-x64.tar.xz" \
 && echo "${NODE_SHA256}  /tmp/node.tar.xz" | sha256sum -c - \
 && tar --no-same-owner -xJf /tmp/node.tar.xz -C /usr/local --strip-components=1 \
 && rm /tmp/node.tar.xz

RUN userdel -r ubuntu \
 && (getent group "${AGENT_GID}" >/dev/null || groupadd -g "${AGENT_GID}" agent) \
 && useradd -m -u "${AGENT_UID}" -g "${AGENT_GID}" -s /bin/bash agent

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
