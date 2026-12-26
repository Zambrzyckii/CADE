using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Policy;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue;

internal static class ProposalSql
{
    internal static async Task InsertProposalAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, MergeProposal proposal, CancellationToken ct)
    {
        var recorded = await connection.QuerySingleAsync<bool>(
            """
            with run as (
                select id, result from runs where id = @run and result->>'recordedAt' is not null
            ),
            written as (
                insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at, reviewed_sha)
                select @taskId, @mergeAction, @category, @recommendation, run.id, (run.result->>'recordedAt')::timestamptz,
                    run.result->>'commit'
                from run
                on conflict (task_id, action) where decision is null do update
                set category = excluded.category, proposal = excluded.proposal, proposal_run_id = excluded.proposal_run_id,
                    proposed_at = excluded.proposed_at, reviewed_sha = excluded.reviewed_sha
            )
            select exists (select 1 from run)
            """,
            new
            {
                taskId = task,
                category = proposal.Category,
                recommendation = MergeRecommendationNames.Name(proposal.Recommendation),
                run = proposal.ReviewRun.Value,
                mergeAction = DecisionNames.MergeAction,
            },
            transaction,
            ct);
        if (!recorded)
        {
            throw new InvalidOperationException($"Review run {proposal.ReviewRun.Value} has no recorded verdict.");
        }
    }

    internal static async Task InsertSplitAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, SplitDecision split, CancellationToken ct)
    {
        var recorded = await connection.QuerySingleAsync<bool>(
            """
            with run as (
                select id, result from runs
                where id = @run and result->'split' is not null and result->>'recordedAt' is not null
            ),
            written as (
                insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at, payload)
                select @taskId, @approveSplit, @category, @proposal, run.id, (run.result->>'recordedAt')::timestamptz,
                    @payload::jsonb
                from run
                on conflict (task_id, action) where decision is null do update
                set category = excluded.category, proposal = excluded.proposal, proposal_run_id = excluded.proposal_run_id,
                    proposed_at = excluded.proposed_at, payload = excluded.payload
            )
            select exists (select 1 from run)
            """,
            new
            {
                taskId = task,
                approveSplit = DecisionNames.ApproveSplitAction,
                category = SplitDecision.Category,
                proposal = DecisionNames.SplitProposal,
                run = split.PlanRun.Value,
                payload = RunEvidenceCodec.Serialize(split.Proposal),
            },
            transaction,
            ct);
        if (!recorded)
        {
            throw new InvalidOperationException($"Plan run {split.PlanRun.Value} has no recorded split.");
        }
    }
}
