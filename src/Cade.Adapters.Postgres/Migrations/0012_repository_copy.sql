create table repository_copies (
    repo text primary key,
    repository text not null,
    base_branch text not null,
    owner_id bigint not null,
    owner_login text not null,
    read_at timestamptz,
    full_read_at timestamptz,
    failed_at timestamptz,
    failure text
);

create table repository_labels (
    repo text not null references repository_copies (repo) on delete cascade,
    name text not null,
    primary key (repo, name)
);

create table repository_items (
    repo text not null references repository_copies (repo) on delete cascade,
    number integer not null,
    kind text not null check (kind in ('issue', 'pull_request')),
    state text not null check (state in ('open', 'closed', 'merged')),
    title text not null,
    body text not null,
    author_id bigint not null,
    author_login text not null,
    labels text[] not null,
    created_at timestamptz not null,
    changed_at timestamptz not null,
    closed_at timestamptz,
    head_sha text,
    head_branch text,
    base_branch text,
    draft boolean,
    checks text check (checks in ('none', 'running', 'passed', 'failed')),
    checks_sha text,
    checks_read_at timestamptz,
    read_at timestamptz not null,
    primary key (repo, number)
);

create index repository_items_list on repository_items (repo, kind, state, number desc);
