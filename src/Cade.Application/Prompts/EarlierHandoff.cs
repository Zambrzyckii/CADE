namespace Cade.Application.Prompts;

// The handoff value of the fix and review prompts, which is the handoff of the run before them or None.
public static class EarlierHandoff
{
    public const string Placeholder = "handoff";
    public const string None = "The earlier run wrote no handoff.";
}
