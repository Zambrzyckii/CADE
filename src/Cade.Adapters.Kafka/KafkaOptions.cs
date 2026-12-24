namespace Cade.Adapters.Kafka;

public sealed class KafkaOptions
{
    public const string SectionName = "Cade:Kafka";

    public string BootstrapServers { get; set; } = "";
}
