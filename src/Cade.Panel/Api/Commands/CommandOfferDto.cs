namespace Cade.Panel.Api.Commands;

// Number is the issue or the pull request a command goes to. RetryFrom is set while a stop holds the retry back.
internal sealed record CommandOfferDto(
    int Attempt, IReadOnlyList<string> Takes, int Number, SentCommandDto? Sent, DateTimeOffset? RetryFrom);
