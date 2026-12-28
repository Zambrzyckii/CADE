using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Kafka;
using Cade.Adapters.Local;
using Cade.Adapters.OpenTelemetry;
using Cade.Adapters.Postgres;
using Cade.Application;
using Cade.Worker.Hosting;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateEmptyApplicationBuilder(
    new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory });
builder.AddCommand(args);
builder.Services
    .AddCadeApplication(builder.Configuration)
    .AddCadeQueue(builder.Configuration)
    .AddCadeIntake(builder.Configuration)
    .AddCadeRepositoryCopy(builder.Configuration)
    .AddClaudeCodeAgent()
    .AddDockerSandbox(builder.Configuration)
    .AddFileStorage(builder.Configuration)
    .AddGitWorkspaces()
    .AddMirrorLock()
    .AddGitHarness(builder.Configuration)
    .AddGitHubDelivery(builder.Configuration)
    .AddPostgres(builder.Configuration)
    .AddOpenTelemetryExport(builder.Configuration)
    .AddKafkaRunEvents(builder.Configuration);

using var host = builder.Build();
return await host.RunCommandAsync();
