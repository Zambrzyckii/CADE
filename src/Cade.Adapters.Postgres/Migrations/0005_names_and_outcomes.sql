do $$
begin
    if exists (select 1 from decisions where action <> 'merge') then
        raise exception 'migration 0005: decisions holds an action other than merge';
    end if;
    if exists (select 1 from decisions where outcome is not null or outcome_at is not null or outcome_reason is not null) then
        raise exception 'migration 0005: decisions holds an outcome that dropping its columns would lose';
    end if;
    if exists (select 1 from decisions where verdict is null group by task_id, action having count(*) > 1) then
        raise exception 'migration 0005: a task has two open decisions of one action';
    end if;
end
$$;

alter table runs drop constraint runs_outcome_check;
alter table runs add constraint runs_outcome_check check (outcome in (
    'committed', 'no_changes', 'agent_failed', 'timed_out', 'orchestrator_error', 'secret_detected', 'cancelled', 'reviewed',
    'branch_moved'));
alter table runs rename column claude_version to agent_version;
alter table runs add column agent_cli text;
update runs set agent_cli = 'Claude Code';
alter table runs alter column agent_cli set not null;

drop index decisions_open;
alter table decisions rename column verdict to decision;
alter table decisions drop constraint decisions_verdict_check;
alter table decisions add constraint decisions_decision_check
    check (decision in ('merged_as_is', 'merged_after_changes', 'closed'));
alter table decisions drop constraint decisions_action_check;
alter table decisions add constraint decisions_action_check check (action in ('merge'));
alter table decisions drop column outcome, drop column outcome_at, drop column outcome_reason;
alter table decisions add column reviewed_sha text;
update decisions d
set reviewed_sha = run.result->>'commit'
from runs run
where run.id = d.proposal_run_id and d.decision is null;
create unique index decisions_open on decisions (task_id, action) where decision is null;
