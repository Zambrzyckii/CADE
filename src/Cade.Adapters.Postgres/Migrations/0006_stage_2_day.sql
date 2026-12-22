do $$
begin
    if exists (select 1 from decisions where action <> 'merge') then
        raise exception 'migration 0006: decisions holds an action other than merge';
    end if;
end
$$;

alter table tasks drop constraint tasks_kind_check;
alter table tasks add constraint tasks_kind_check check (kind in ('spec', 'feature', 'fix', 'chore', 'epic'));
alter table tasks add column continuation_source text not null default 'owner'
    check (continuation_source in ('owner', 'external_review'));

alter table runs drop constraint runs_kind_check;
alter table runs add constraint runs_kind_check check (kind in ('implement', 'review', 'fix', 'plan', 'sweep', 'triage'));
alter table runs drop constraint runs_outcome_check;
alter table runs add constraint runs_outcome_check check (outcome in (
    'committed', 'no_changes', 'agent_failed', 'timed_out', 'orchestrator_error', 'secret_detected', 'cancelled', 'reviewed',
    'branch_moved', 'planned', 'swept', 'triaged'));

alter table decisions alter column task_id drop not null;
alter table decisions add column finding_id bigint;
alter table decisions add column payload jsonb;
alter table decisions drop constraint decisions_action_check;
alter table decisions add constraint decisions_action_check check (action in ('merge', 'approve_split', 'file_finding'));
alter table decisions drop constraint decisions_proposal_check;
alter table decisions add constraint decisions_proposal_check check (
    (action = 'merge' and (proposal is null or proposal in ('merge_as_is', 'needs_owner')))
    or (action = 'approve_split' and proposal = 'split')
    or (action = 'file_finding' and proposal = 'file'));
alter table decisions drop constraint decisions_decision_check;
alter table decisions add constraint decisions_decision_check check (
    decision is null
    or (action = 'merge' and decision in ('merged_as_is', 'merged_after_changes', 'closed'))
    or (action = 'approve_split' and decision in ('approved', 'rejected'))
    or (action = 'file_finding' and decision in ('accepted', 'rejected')));
alter table decisions add constraint decisions_owner_check check (num_nonnulls(task_id, finding_id) = 1);
alter table decisions add constraint decisions_reviewed_sha_check check (reviewed_sha is null or action = 'merge');
alter table decisions add constraint decisions_payload_check check (payload is null or action = 'approve_split');
create unique index decisions_open_finding on decisions (finding_id, action) where decision is null and finding_id is not null;

alter table issues add column created_by text not null default 'owner';
alter table issues add column finding_id bigint;
alter table issues add column approved_by_comment_id bigint;
alter table issues add column replaces_task_id bigint references tasks (id);
alter table issues add constraint issues_created_by_check
    check (created_by in ('owner', 'cade')
        and (created_by = 'owner' or approved_by_comment_id is not null or finding_id is not null or replaces_task_id is not null));

alter table owner_commands drop constraint owner_commands_command_check;
alter table owner_commands add constraint owner_commands_command_check
    check (command in ('answer', 'retry', 'fix', 'approve', 'reject'));

alter table outbox_actions drop constraint outbox_actions_type_check;
alter table outbox_actions add constraint outbox_actions_type_check check (type in (
    'push_branch', 'open_pull_request', 'add_labels', 'remove_labels', 'post_comment', 'create_issue', 'close_issue'));

create table review_rounds (
    id bigint generated always as identity primary key,
    task_id bigint not null references tasks (id),
    pull_request_number integer not null check (pull_request_number > 0),
    window_closed_at timestamptz not null,
    started boolean not null,
    reviewer_ids bigint[] not null,
    texts jsonb not null,
    request text not null,
    created_at timestamptz not null default now(),
    unique (task_id, pull_request_number)
);
