create table role_settings (
    id bigint generated always as identity primary key,
    role text not null check (role in ('writer', 'reviewer', 'planner', 'sweep', 'triage')),
    model text not null,
    effort text not null,
    max_turns integer not null,
    max_budget_usd numeric(18, 6) not null,
    timeout_seconds integer not null,
    changed_at timestamptz not null default now()
);

create index role_settings_newest on role_settings (role, id desc);

create table role_defaults (
    role text primary key check (role in ('writer', 'reviewer', 'planner', 'sweep', 'triage')),
    model text not null,
    effort text not null,
    max_turns integer not null,
    max_budget_usd numeric(18, 6) not null,
    timeout_seconds integer not null,
    recorded_at timestamptz not null default now()
);
