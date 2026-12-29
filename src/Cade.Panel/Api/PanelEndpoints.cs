using Cade.Panel.Api.AgentDocuments;
using Cade.Panel.Api.Agents;
using Cade.Panel.Api.Commands;
using Cade.Panel.Api.Decisions;
using Cade.Panel.Api.ItemActions;
using Cade.Panel.Api.Nights;
using Cade.Panel.Api.Now;
using Cade.Panel.Api.Repositories;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Settings;
using Cade.Panel.Api.Statistics;
using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api;

internal static class PanelEndpoints
{
    public static void MapPanelApi(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/now", NowEndpoints.NowAsync);
        routes.MapGet("/api/decisions", DecisionsEndpoints.DecisionsAsync);
        routes.MapGet("/api/agents", AgentsEndpoints.AgentsAsync);
        routes.MapGet("/api/nights", NightsEndpoints.NightsAsync);
        routes.MapGet("/api/tasks", TasksEndpoints.TasksAsync);
        routes.MapGet("/api/tasks/{key:long}", TasksEndpoints.TaskAsync);
        routes.MapGet("/api/runs/{id}", RunsEndpoints.RunAsync);
        routes.MapGet("/api/runs/{id}/document", AgentDocumentEndpoints.DocumentAsync);
        routes.MapGet("/api/runs/{id}/pictures/{name}", AgentDocumentEndpoints.PictureAsync);
        routes.MapGet("/api/statistics/{period}", StatisticsEndpoints.StatisticsAsync);
        routes.MapGet("/api/repositories", RepositoriesEndpoints.RepositoriesAsync);
        routes.MapGet("/api/repositories/{owner}/{name}/lists/{list}/{state}", RepositoriesEndpoints.ListAsync);
        routes.MapGet("/api/repositories/{owner}/{name}/items/{number:int}", RepositoriesEndpoints.ItemAsync);
        routes.MapGet("/api/settings", SettingsEndpoints.SettingsAsync);
        routes.MapPost("/api/tasks/{key:long}/commands", CommandEndpoints.SendAsync);
        routes.MapPost("/api/tasks/{key:long}/stop", CommandEndpoints.StopAsync);
        routes.MapPost("/api/repositories/{owner}/{name}/items/{number:int}/actions", ItemActionEndpoints.SendAsync);
        routes.MapPost("/api/settings", SettingsEndpoints.SaveAsync);
    }
}
