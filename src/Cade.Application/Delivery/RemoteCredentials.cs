using Cade.Domain.Secrets;

namespace Cade.Application.Delivery;

public sealed record RemoteCredentials(string Username, Secret Password);
