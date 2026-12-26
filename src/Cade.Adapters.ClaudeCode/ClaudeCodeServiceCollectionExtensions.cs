using Cade.Application;
using Cade.Application.Ports.Runs;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Adapters.ClaudeCode;

public static class ClaudeCodeServiceCollectionExtensions
{
    public static IServiceCollection AddClaudeCodeAgent(this IServiceCollection services)
    {
        services.AddSingleton<IAgentCli, ClaudeCodeCli>();
        return services.AddRequiredSecret(ClaudeCodeSecretKeys.OAuthToken);
    }
}
