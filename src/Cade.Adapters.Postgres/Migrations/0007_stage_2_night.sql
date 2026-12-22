do $$
begin
    if exists (
        select 1 from information_schema.tables
        where table_schema = current_schema() and table_name in ('findings', 'jobs')) then
        raise exception 'migration 0007 expects no findings or jobs table';
    end if;
    if exists (select 1 from runs where task_id is null) then
        raise exception 'migration 0007 expects every run to have a task';
    end if;
end
$$;

create table jobs (
    id bigint generated always as identity primary key,
    kind text not null check (kind in ('night')),
    repo text not null,
    night date not null,
    window_start timestamptz not null,
    window_end timestamptz not null,
    gate jsonb,
    outcome text check (outcome in (
        'done', 'gate_closed', 'preflight_failed', 'no_sweep_skill', 'cap_reached', 'window_ended', 'failed')),
    progress text not null default 'none' check (progress in ('none', 'swept', 'triaged')),
    reason text,
    findings_waiting integer not null default 0,
    runs_started integer not null default 0 check (runs_started >= 0),
    cost_usd numeric(12, 6) not null default 0 check (cost_usd >= 0),
    created_at timestamptz not null default now(),
    finished_at timestamptz,
    unique (repo, night)
);

create table findings (
    id bigint generated always as identity primary key,
    source text not null check (source in ('reviewer', 'sweep')),
    run_id text not null references runs (id),
    task_id bigint references tasks (id),
    job_id bigint references jobs (id),
    repo text not null,
    text text not null,
    path text,
    evidence text,
    category text,
    verdict text constraint findings_verdict_word_check check (verdict in ('file', 'reject', 'duplicate')),
    verdict_reason text,
    verdict_run_id text references runs (id),
    duplicate_of_finding_id bigint references findings (id),
    duplicate_of_issue integer check (duplicate_of_issue > 0),
    issue_id bigint references issues (id),
    created_at timestamptz not null default now(),
    triaged_at timestamptz,
    constraint findings_owner_check check (num_nonnulls(task_id, job_id) = 1),
    constraint findings_verdict_check check (
        (verdict is null) = (verdict_reason is null) and (verdict is null) = (triaged_at is null)
        and num_nonnulls(duplicate_of_finding_id, duplicate_of_issue) = case when verdict = 'duplicate' then 1 else 0 end
        and (duplicate_of_finding_id is null or duplicate_of_finding_id <> id)
        and (issue_id is null or verdict is not distinct from 'file'))
);
create index findings_untriaged on findings (repo, created_at) where verdict is null;
create index findings_repo_created on findings (repo, created_at);

alter table runs alter column task_id drop not null;
alter table runs alter column attempt drop not null;
alter table runs add column job_id bigint references jobs (id);
alter table runs add constraint runs_owner_check
    check (num_nonnulls(task_id, job_id) = 1 and (task_id is null) = (attempt is null));
create index runs_job on runs (job_id) where job_id is not null;

alter table decisions add constraint decisions_finding_fk foreign key (finding_id) references findings (id);
alter table decisions drop constraint decisions_payload_check;
alter table decisions add constraint decisions_payload_check
    check (payload is null or action in ('approve_split', 'file_finding'));

alter table issues add constraint issues_finding_fk foreign key (finding_id) references findings (id);

alter table outbox_actions add column finding_id bigint references findings (id);
alter table outbox_actions drop constraint outbox_actions_owner_check;
alter table outbox_actions add constraint outbox_actions_owner_check
    check (num_nonnulls(task_id, issue_id, finding_id) = 1 and (task_id is null) = (attempt is null));
create unique index outbox_actions_finding_seq on outbox_actions (finding_id, seq) where finding_id is not null;
