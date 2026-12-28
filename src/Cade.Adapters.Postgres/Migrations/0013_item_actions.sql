alter table outbox_actions add column item_repo text;
alter table outbox_actions add column item_number integer;
alter table outbox_actions drop constraint outbox_actions_owner_check;
alter table outbox_actions add constraint outbox_actions_owner_check
    check (num_nonnulls(task_id, issue_id, finding_id, item_repo) = 1
        and (task_id is null) = (attempt is null)
        and (item_repo is null) = (item_number is null));
create unique index outbox_actions_item_seq on outbox_actions (item_repo, item_number, seq) where item_repo is not null;
create unique index outbox_actions_item_pending on outbox_actions (item_repo, item_number)
    where item_repo is not null and status = 'pending';

alter table outbox_actions drop constraint outbox_actions_type_check;
alter table outbox_actions add constraint outbox_actions_type_check check (type in (
    'push_branch', 'open_pull_request', 'add_labels', 'remove_labels', 'post_comment', 'create_issue', 'close_issue',
    'post_command', 'merge_pull_request', 'close_pull_request', 'close_issue_silently', 'post_owner_comment',
    'change_labels', 'start_issue'));
