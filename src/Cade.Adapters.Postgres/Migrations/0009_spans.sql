create table spans (
    trace_id text not null,
    span_id text not null,
    parent_span_id text,
    name text not null,
    started_at timestamptz not null,
    duration_ms bigint not null check (duration_ms >= 0),
    failed boolean not null,
    attributes jsonb not null,
    events jsonb not null,
    primary key (trace_id, span_id)
);
create index spans_started on spans (started_at);
create index spans_run on spans ((attributes->>'cade.run.id')) where (attributes->>'cade.run.id') is not null;
create index spans_task on spans ((attributes->>'cade.task.id')) where (attributes->>'cade.task.id') is not null;
create index spans_night on spans ((attributes->>'cade.night')) where (attributes->>'cade.night') is not null;
