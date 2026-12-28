namespace Cade.Domain.Runs.AgentDocuments;

public enum AgentDocumentOutcome
{
    Kept,
    TextTooLarge,
    NotText,
    Linked,
    TooManyPictures,
    PictureTooLarge,
    NotAPicture,
    PictureHoldsSecret,
    NotStored,
}
