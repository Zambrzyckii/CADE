using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local;
using Cade.Application;
using Cade.Worker.CommandLine;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateEmptyApplicationBuilder(
    new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory });
builder.AddRunOnceCommand(args);
builder.Services
    .AddCadeApplication(builder.Configuration)
    .AddClaudeCodeAgent()
    .AddDockerSandbox(builder.Configuration)
    .AddFileStorage(builder.Configuration)
    .AddGitWorkspaces()
    .AddGitHarness(builder.Configuration)
    .AddGitHubDelivery(builder.Configuration);

using var host = builder.Build();
return await host.RunCommandAsync();
