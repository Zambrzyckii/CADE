using Cade.Application.Sandbox.Mounts;

namespace Cade.Application.Prompts;

public static class QuestionOffer
{
    public const string Paragraph =
        $"If the task leaves a choice open that only the owner can make, write the question to {SandboxLayout.QuestionFile}, " +
        "leave the workspace unchanged and stop. CADE posts the question and starts the task again with the owner's answer. " +
        "Do not ask about anything you can decide from the task, the code or the project instructions.";
}
