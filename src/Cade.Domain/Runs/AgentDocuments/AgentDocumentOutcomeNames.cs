namespace Cade.Domain.Runs.AgentDocuments;

public static class AgentDocumentOutcomeNames
{
    private static readonly EnumNames<AgentDocumentOutcome> Table = new(new Dictionary<AgentDocumentOutcome, string>
    {
        [AgentDocumentOutcome.Kept] = "kept",
        [AgentDocumentOutcome.TextTooLarge] = "text_too_large",
        [AgentDocumentOutcome.NotText] = "not_text",
        [AgentDocumentOutcome.Linked] = "linked",
        [AgentDocumentOutcome.TooManyPictures] = "too_many_pictures",
        [AgentDocumentOutcome.PictureTooLarge] = "picture_too_large",
        [AgentDocumentOutcome.NotAPicture] = "not_a_picture",
        [AgentDocumentOutcome.PictureHoldsSecret] = "picture_holds_secret",
        [AgentDocumentOutcome.NotStored] = "not_stored",
    });

    public static string Name(AgentDocumentOutcome outcome) => Table.Name(outcome);

    public static AgentDocumentOutcome Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out AgentDocumentOutcome outcome) => Table.TryParse(name, out outcome);
}
