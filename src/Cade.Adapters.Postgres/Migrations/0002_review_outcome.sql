alter table runs drop constraint runs_outcome_check;
alter table runs add constraint runs_outcome_check check (outcome in (
    'committed', 'no_changes', 'agent_failed', 'timed_out', 'orchestrator_error', 'secret_detected', 'cancelled', 'reviewed'));
