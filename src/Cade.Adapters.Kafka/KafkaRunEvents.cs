using System.Text;
using Cade.Application.Ports;
using Cade.Application.Runs.Events;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.Kafka;

internal sealed class KafkaRunEvents : IRunEvents, IDisposable
{
    internal const string TraceParentHeader = "traceparent";

    /// <summary>
    /// This limit, <see cref="QueueLimitMessages"/> and <see cref="MessageTimeoutMilliseconds"/> replace client defaults.
    /// The client allows 1 GiB and five minutes, and that memory belongs to the sandboxes.
    /// </summary>
    private const int QueueLimitKilobytes = 4096;
    private const int QueueLimitMessages = 10_000;
    private const int MessageTimeoutMilliseconds = 30_000;

    private const int RememberedRuns = 256;

    private static readonly TimeSpan FlushLimit = TimeSpan.FromSeconds(2);

    private readonly ILogger<KafkaRunEvents> _logger;
    private readonly IProducer<string, byte[]> _producer;
    private readonly Lock _loggedRunsLock = new();
    private readonly HashSet<string> _loggedRuns = new(StringComparer.Ordinal);
    private readonly Queue<string> _loggedRunsInOrder = new();

    /// <summary>
    /// Build waits for no broker, because the client connects on its own threads, where it also calls the handlers.
    /// Without the log handler the client writes every failed connection to the error output.
    /// </summary>
    public KafkaRunEvents(IOptions<KafkaOptions> options, ILogger<KafkaRunEvents> logger)
    {
        _logger = logger;
        var config = new ProducerConfig
        {
            BootstrapServers = options.Value.BootstrapServers,
            QueueBufferingMaxKbytes = QueueLimitKilobytes,
            QueueBufferingMaxMessages = QueueLimitMessages,
            MessageTimeoutMs = MessageTimeoutMilliseconds,
            Acks = Acks.Leader,
        };

        _producer = new ProducerBuilder<string, byte[]>(config)
            .SetLogHandler((_, line) => Quietly(() => Log.ClientLine(_logger, line.Facility, line.Message)))
            .SetErrorHandler((_, error) => Quietly(() => Log.ClientError(_logger, error.Code, error.Reason)))
            .Build();
    }

    /// <summary>Never throws. The catch of Exception also takes a producer that is disposed already.</summary>
    public void Publish(RunEvent runEvent)
    {
        var run = runEvent.Run.Value;
        try
        {
            var message = new Message<string, byte[]> { Key = run, Value = RunEventCodec.Write(runEvent) };
            if (runEvent.TraceParent is { } traceParent)
            {
                message.Headers = new Headers { { TraceParentHeader, Encoding.UTF8.GetBytes(traceParent) } };
            }

            _producer.Produce(RunEventTopic.Name, message, OnDelivery);
        }
        catch (KafkaException exception)
        {
            Dropped(run, exception.Error.Code.ToString());
        }
        catch (Exception exception)
        {
            Dropped(run, exception.GetType().Name);
        }
    }

    /// <summary>Never throws. The catch of Exception keeps a stop of the worker from failing because of the live view.</summary>
    public void Dispose()
    {
        try
        {
            using (_producer)
            {
                _producer.Flush(FlushLimit);
            }
        }
        catch (Exception exception)
        {
            Quietly(() => Log.ProducerNotClosed(_logger, exception.GetType().Name));
        }
    }

    private void OnDelivery(DeliveryReport<string, byte[]> report)
    {
        if (report.Error.IsError)
        {
            Dropped(report.Message.Key, report.Error.Code.ToString());
        }
    }

    /// <summary>Logs only the run and a code, because an exception of the client holds the text of the agent.</summary>
    private void Dropped(string run, string failure)
    {
        if (IsFirstDropOf(run))
        {
            Quietly(() => Log.RunEventNotSent(_logger, run, failure));
        }
    }

    /// <summary>Ended runs are remembered too, up to a limit, because a delivery report can come long after its run.</summary>
    private bool IsFirstDropOf(string run)
    {
        lock (_loggedRunsLock)
        {
            if (!_loggedRuns.Add(run))
            {
                return false;
            }

            _loggedRunsInOrder.Enqueue(run);
            if (_loggedRunsInOrder.Count > RememberedRuns)
            {
                _loggedRuns.Remove(_loggedRunsInOrder.Dequeue());
            }

            return true;
        }
    }

    /// <summary>Swallows every exception, so that a failing logger reaches neither the run nor a thread of the client.</summary>
    private static void Quietly(Action log)
    {
        try
        {
            log();
        }
        catch (Exception)
        {
        }
    }
}
