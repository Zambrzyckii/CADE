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

    // The client allows 1 GiB and five minutes by default, and that memory belongs to the sandboxes.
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

    // Build waits for no broker. The client connects on its own threads, where it also calls the handlers.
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

        // Without a log handler the client writes every failed connection to the error output.
        _producer = new ProducerBuilder<string, byte[]>(config)
            .SetLogHandler((_, line) => Quietly(() => Log.ClientLine(_logger, line.Facility, line.Message)))
            .SetErrorHandler((_, error) => Quietly(() => Log.ClientError(_logger, error.Code, error.Reason)))
            .Build();
    }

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
            // The port never throws, also when the producer is disposed already.
            Dropped(run, exception.GetType().Name);
        }
    }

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
            // A stop of the worker must not fail because of the live view.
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

    // Only the run and a code are logged. An exception of the client holds the message, and so the text of the agent.
    private void Dropped(string run, string failure)
    {
        if (IsFirstDropOf(run))
        {
            Quietly(() => Log.RunEventNotSent(_logger, run, failure));
        }
    }

    // A delivery report can come long after its run ended, so ended runs are remembered too, up to a limit.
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

    // A logger that fails must reach neither the run nor a thread of the client.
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
