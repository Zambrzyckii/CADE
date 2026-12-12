create table tasks (
    id bigint generated always as identity primary key,
    source text not null check (source in ('file', 'github_issue')),
    external_id text not null,
    slug text not null unique check (slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'),
    kind text not null check (kind in ('spec', 'feature', 'fix', 'chore')),
    parent_id bigint references tasks (id),
    repo text not null,
    base_branch text not null,
    title text not null,
    spec text not null,
    status text not null default 'queued' check (status in (
        'queued', 'running', 'verifying', 'reviewing', 'fixing', 'gated', 'awaiting_decision',
        'awaiting_answer', 'delivering', 'delivered', 'needs_human', 'closed')),
    status_reason text,
    priority integer not null default 0,
    attempt integer not null default 0,
    max_attempt integer not null default 3,
    lease_owner text,
    lease_expires_at timestamptz,
    available_at timestamptz not null default now(),
    pushed_sha text,
    pull_request_number integer,
    pull_request_url text,
    merge_state text check (merge_state in ('open', 'merged', 'closed')),
    merged_sha text,
    merge_changed_at timestamptz,
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    unique (source, external_id),
    check ((lease_owner is null) = (lease_expires_at is null)),
    check ((pull_request_number is null) = (pull_request_url is null)),
    check (parent_id <> id)
);
create index tasks_claimable on tasks (priority desc, id) where status = 'queued';
create index tasks_leased on tasks (lease_expires_at) where lease_expires_at is not null;
create index tasks_open_pull_requests on tasks (id) where merge_state = 'open';

create table task_dependencies (
    task_id bigint not null references tasks (id),
    depends_on_id bigint not null references tasks (id),
    primary key (task_id, depends_on_id),
    check (task_id <> depends_on_id)
);
create index task_dependencies_target on task_dependencies (depends_on_id);

create table runs (
    id text primary key,
    task_id bigint not null references tasks (id),
    attempt integer not null,
    kind text not null check (kind in ('implement', 'review', 'fix')),
    base_branch text not null,
    base_commit text,
    repo_commit text not null,
    repo_dirty boolean not null,
    harness_tree text not null,
    harness_dirty boolean not null,
    claude_version text not null,
    model text not null,
    image_id text not null,
    runtime text not null,
    session_id text,
    subtype text,
    is_error boolean,
    num_turns integer,
    total_cost_usd numeric(12, 6),
    tool_calls integer not null,
    exit_code bigint,
    started_at timestamptz not null,
    duration_ms bigint not null,
    outcome text not null check (outcome in (
        'committed', 'no_changes', 'agent_failed', 'timed_out', 'orchestrator_error', 'secret_detected', 'cancelled')),
    error text,
    record_path text not null,
    result jsonb
);
create index runs_task on runs (task_id, attempt);

create table outbox_actions (
    id bigint generated always as identity primary key,
    task_id bigint not null references tasks (id),
    attempt integer not null,
    seq integer not null,
    type text not null check (type in ('push_branch', 'open_pull_request', 'add_labels', 'post_comment')),
    idempotency_key text not null unique,
    payload jsonb not null,
    status text not null default 'pending' check (status in ('pending', 'done', 'failed', 'skipped')),
    attempts integer not null default 0,
    max_attempts integer not null default 5,
    available_at timestamptz not null default now(),
    last_error text,
    result jsonb,
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    unique (task_id, seq)
);
create index outbox_pending on outbox_actions (available_at, id) where status = 'pending';

create table decisions (
    id bigint generated always as identity primary key,
    task_id bigint not null references tasks (id),
    action text not null check (action in ('merge', 'approve_split', 'file_finding', 'set_priority')),
    category text not null,
    proposal text check (proposal in ('merge_as_is', 'needs_owner')),
    proposal_run_id text references runs (id),
    proposed_at timestamptz,
    verdict text check (verdict in ('merged_as_is', 'merged_after_changes', 'closed')),
    decided_at timestamptz,
    outcome text check (outcome in ('reverted', 'edited_after_merge')),
    outcome_at timestamptz,
    outcome_reason text,
    created_at timestamptz not null default now(),
    check ((proposal is null) = (proposed_at is null)),
    check ((verdict is null) = (decided_at is null)),
    check (verdict is null or proposed_at is null or proposed_at <= decided_at)
);
create index decisions_open on decisions (task_id) where verdict is null;
