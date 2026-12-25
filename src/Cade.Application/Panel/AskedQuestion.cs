using Cade.Domain.Runs;

namespace Cade.Application.Panel;

public sealed record AskedQuestion(RunKind AskedBy, string Text, DateTimeOffset AskedAt);
