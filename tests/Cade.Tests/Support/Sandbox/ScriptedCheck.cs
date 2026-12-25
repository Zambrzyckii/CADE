namespace Cade.Tests.Support.Sandbox;

public sealed record ScriptedCheck(long ExitCode, params string[] Lines);
