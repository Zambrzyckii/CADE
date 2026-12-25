using Confluent.Kafka;
using Microsoft.Extensions.Logging;

namespace Cade.Adapters.Kafka;

internal static partial class Log
{
    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A run event of run {Run} was not sent to Kafka after {Failure}. Later ones of the run are not logged")]
    public static partial void RunEventNotSent(ILogger logger, string run, string failure);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Kafka client {Facility}: {Line}")]
    public static partial void ClientLine(ILogger logger, string facility, string line);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Kafka client error {Error}: {Reason}")]
    public static partial void ClientError(ILogger logger, ErrorCode error, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Kafka producer did not close cleanly after {Failure}")]
    public static partial void ProducerNotClosed(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Reading the run events failed with {Error}: {Reason}")]
    public static partial void ReadFailed(ILogger logger, ErrorCode error, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The broker did not answer the reader of run events, {Error}: {Reason}")]
    public static partial void BrokerNotAnswering(ILogger logger, ErrorCode error, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The Kafka consumer did not close cleanly after {Error}")]
    public static partial void ConsumerNotClosed(ILogger logger, ErrorCode error);
}
