create table issues (
    id bigint generated always as identity primary key,
    repo text not null,
    number integer not null check (number > 0),
    task_id bigint unique references tasks (id),
    created_at timestamptz not null default now(),
    unique (repo, number)
);

alter table tasks add column labels text[] not null default '{}';
alter table tasks add column state_since timestamptz not null default now();

create table owner_commands (
    comment_id bigint primary key,
    task_id bigint not null references tasks (id),
    attempt integer not null,
    command text not null check (command in ('answer', 'retry', 'fix')),
    argument text not null,
    commented_at timestamptz not null,
    applied_at timestamptz not null default now()
);
create index owner_commands_task on owner_commands (task_id, applied_at);

alter table outbox_actions alter column task_id drop not null;
alter table outbox_actions alter column attempt drop not null;
alter table outbox_actions add column issue_id bigint references issues (id);
create unique index outbox_actions_issue_seq on outbox_actions (issue_id, seq) where issue_id is not null;
alter table outbox_actions add constraint outbox_actions_owner_check
    check (num_nonnulls(task_id, issue_id) = 1 and (task_id is null) = (attempt is null));
alter table outbox_actions drop constraint outbox_actions_type_check;
alter table outbox_actions add constraint outbox_actions_type_check check (type in (
    'push_branch', 'open_pull_request', 'add_labels', 'remove_labels', 'post_comment'));
