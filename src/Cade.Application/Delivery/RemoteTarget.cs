namespace Cade.Application.Delivery;

public sealed record RemoteTarget(RemoteUrl Url, RemoteCredentials? Credentials);
