namespace Cade.Application.Intake.Commands;

/// <summary>
/// GitHub cuts the time of a text down to the second, and the database keeps the fraction of a state.
/// So a text counts when it is not older than the second in which the state began.
/// </summary>
public static class ListeningStart
{
    public static DateTimeOffset Of(DateTimeOffset stateSince) =>
        DateTimeOffset.FromUnixTimeSeconds(stateSince.ToUnixTimeSeconds());
}
