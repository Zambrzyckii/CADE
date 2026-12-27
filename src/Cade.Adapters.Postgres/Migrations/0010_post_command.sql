alter table outbox_actions drop constraint outbox_actions_type_check;
alter table outbox_actions add constraint outbox_actions_type_check check (type in (
    'push_branch', 'open_pull_request', 'add_labels', 'remove_labels', 'post_comment', 'create_issue', 'close_issue',
    'post_command'));
