ARG SANDBOX_IMAGE
FROM ${SANDBOX_IMAGE}

USER root
RUN rm /home/agent/.local/bin/claude
COPY --chmod=0755 fake-claude.sh /home/agent/.local/bin/claude
COPY success.jsonl failure.jsonl review-approve.jsonl review-findings.jsonl plan-split.jsonl sweep-findings.jsonl \
     slow.jsonl document.md document-hostile.md document-token.md paging.png /opt/fake-claude/
USER agent
