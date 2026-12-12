namespace Cade.Domain.Errors;

public sealed class UntrustedWorkspaceException(string message) : CadeException(message);
