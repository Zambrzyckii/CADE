namespace Apss.Worker.Sandbox;

public enum OutputStream { StdOut, StdErr }

public sealed record OutputLine(OutputStream Stream, string Text);
