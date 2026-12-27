using Microsoft.Extensions.Logging;

namespace Cade.Tests.Support.Logging;

public sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);
