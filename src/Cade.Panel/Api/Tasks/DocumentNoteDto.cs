namespace Cade.Panel.Api.Tasks;

internal sealed record DocumentNoteDto(string Role, string Run, int? Attempt, string Outcome);
