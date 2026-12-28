namespace Cade.Application.Sandbox.Mounts;

public static class SandboxLayout
{
    public const string WorkspacePath = "/workspace";
    public const string HarnessPath = "/harness";
    public const string HandoffPath = "/handoff";
    public const string HandoffFile = "/handoff/handoff.md";
    public const string QuestionFile = "/handoff/question.md";
    public const string DocumentFile = "/handoff/document.md";
    public const string PicturesPath = "/handoff/pictures";
    public const string ProjectVariable = "CADE_PROJECT";
    public const string RunKindVariable = "CADE_RUN_KIND";
    public const string CheckCommand = "/harness/bin/cade-check";
}
