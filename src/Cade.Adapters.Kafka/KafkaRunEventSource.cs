using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Cade.Application.Ports;
using Cade.Application.Runs.Events;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.Kafka;

internal sealed class KafkaRunEventSource(IOptions<KafkaOptions> options, ILogger<KafkaRunEventSource> logger)
    : IRunEventSource
{
    /// <summary>
    /// The client refuses a consumer without a group.
    /// The consumer assigns its partition itself and joins none.
    /// </summary>
    private const string GroupId = "cade-panel";

    private const int ReadAheadLimit = 256;

    private static readonly TimeSpan ReadWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan QuietLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan QueryLimit = TimeSpan.FromSeconds(2);

    private volatile bool _isReachable;

    public bool IsReachable => _isReachable;

    public bool IsConfigured => true;

    /// <summary>
    /// StartNew gives the reading a thread of its own, because Consume blocks its thread.
    /// The finally block cancels the reading also for a caller that stops reading without cancelling.
    /// It awaits the reading task, because the consumer is closed only when that task ends.
    /// </summary>
    public async IAsyncEnumerable<RunEvent> ReadAllAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateBounded<RunEvent>(ReadAheadLimit);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var reading = Task.Factory.StartNew(
            () => ReadInto(channel.Writer, stop.Token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        try
        {
            await foreach (var runEvent in channel.Reader.ReadAllAsync(ct))
            {
                yield return runEvent;
            }
        }
        finally
        {
            await stop.CancelAsync();
            await reading;
        }
    }

    /// <summary>Every failure completes the channel and so reaches the caller of <see cref="ReadAllAsync"/>.</summary>
    private void ReadInto(ChannelWriter<RunEvent> writer, CancellationToken ct)
    {
        try
        {
            Read(writer, ct);
            writer.Complete();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            writer.Complete();
        }
        catch (Exception exception)
        {
            writer.Complete(exception);
        }
        finally
        {
            _isReachable = false;
        }
    }

    /// <summary>
    /// The broker is asked after a quiet time, because the client reports a lost connection and never that it is back.
    /// </summary>
    private void Read(ChannelWriter<RunEvent> writer, CancellationToken ct)
    {
        using var consumer = BuildConsumer();
        try
        {
            consumer.Assign(new TopicPartitionOffset(RunEventTopic.Name, 0, Offset.Beginning));
            var quiet = Stopwatch.StartNew();
            while (!ct.IsCancellationRequested)
            {
                if (NextMessage(consumer, ct) is { } message)
                {
                    _isReachable = true;
                    quiet.Restart();
                    if (EventOf(message) is { } runEvent)
                    {
                        writer.WriteAsync(runEvent, ct).AsTask().GetAwaiter().GetResult();
                    }
                }
                else if (quiet.Elapsed >= QuietLimit)
                {
                    _isReachable = Answers(consumer);
                    quiet.Restart();
                }
            }
        }
        finally
        {
            Close(consumer);
        }
    }

    /// <summary>Without the log handler the client writes every failed connection to the error output.</summary>
    private IConsumer<Ignore, byte[]> BuildConsumer()
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = options.Value.BootstrapServers,
            GroupId = GroupId,
            EnableAutoCommit = false,
            EnableAutoOffsetStore = false,
            AllowAutoCreateTopics = true,
            AutoOffsetReset = AutoOffsetReset.Earliest,
        };

        return new ConsumerBuilder<Ignore, byte[]>(config)
            .SetLogHandler((_, line) => Log.ClientLine(logger, line.Facility, line.Message))
            .SetErrorHandler((_, error) => Log.ClientError(logger, error.Code, error.Reason))
            .Build();
    }

    /// <summary>Null when no message came within <see cref="ReadWait"/> and after a failed read.</summary>
    private Message<Ignore, byte[]>? NextMessage(IConsumer<Ignore, byte[]> consumer, CancellationToken ct)
    {
        try
        {
            return consumer.Consume(ReadWait)?.Message;
        }
        catch (ConsumeException exception)
        {
            Log.ReadFailed(logger, exception.Error.Code, exception.Error.Reason);
            ct.WaitHandle.WaitOne(RetryWait);
            return null;
        }
    }

    /// <summary>The bytes are tested for null, as any program can write to the topic, also a header without a value.</summary>
    private static RunEvent? EventOf(Message<Ignore, byte[]> message)
    {
        var traceParent = message.Headers is { } headers
            && headers.TryGetLastBytes(KafkaRunEvents.TraceParentHeader, out var bytes)
            && bytes is not null
                ? Encoding.UTF8.GetString(bytes)
                : null;
        return RunEventCodec.TryRead(message.Value, traceParent, out var runEvent) ? runEvent : null;
    }

    private bool Answers(IConsumer<Ignore, byte[]> consumer)
    {
        try
        {
            consumer.QueryWatermarkOffsets(new TopicPartition(RunEventTopic.Name, 0), QueryLimit);
            return true;
        }
        catch (KafkaException exception)
        {
            Log.BrokerNotAnswering(logger, exception.Error.Code, exception.Error.Reason);
            return false;
        }
    }

    /// <summary>A failed close is only logged, so that it cannot take the place of the failure that ended the reading.</summary>
    private void Close(IConsumer<Ignore, byte[]> consumer)
    {
        try
        {
            consumer.Close();
        }
        catch (KafkaException exception)
        {
            Log.ConsumerNotClosed(logger, exception.Error.Code);
        }
    }
}
