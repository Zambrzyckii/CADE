FROM mcr.microsoft.com/dotnet/sdk:10.0-noble

ARG AGENT_UID=1000
ARG AGENT_GID=1000
ARG CLAUDE_CODE_VERSION=2.1.340
ARG NODE_VERSION=26.12.1
ARG NODE_SHA256=6170b2d474e1c626f43cff3adc118df9fe3b573258a4fc3d850c8dbc6b079bbd

RUN apt-get update \
 && apt-get install -y --no-install-recommends curl ca-certificates xz-utils git \
 && rm -rf /var/lib/apt/lists/*

RUN curl -fsSLo /tmp/node.tar.xz "https://nodejs.org/dist/v${NODE_VERSION}/node-v${NODE_VERSION}-linux-x64.tar.xz" \
 && echo "${NODE_SHA256}  /tmp/node.tar.xz" | sha256sum -c - \
 && tar -xJf /tmp/node.tar.xz -C /usr/local --strip-components=1 \
 && rm /tmp/node.tar.xz

RUN userdel -r ubuntu \
 && (getent group "${AGENT_GID}" >/dev/null || groupadd -g "${AGENT_GID}" agent) \
 && useradd -m -u "${AGENT_UID}" -g "${AGENT_GID}" -s /bin/bash agent

COPY managed/managed-settings.json /etc/claude-code/managed-settings.json
COPY managed/hooks/ /etc/claude-code/hooks/
RUN chmod 0644 /etc/claude-code/managed-settings.json && chmod 0755 /etc/claude-code/hooks/*.sh

USER agent
RUN curl -fsSL https://claude.ai/install.sh | bash -s "${CLAUDE_CODE_VERSION}"

ENV PATH=/home/agent/.local/bin:$PATH \
    DISABLE_UPDATES=1 \
    CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
WORKDIR /workspace
LABEL apss.role=sandbox-image
