namespace GovCloud.Host;

internal sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>
    /// When false (default), RabbitMQ consumers and the publisher stay off so readiness probes with a
    /// placeholder amqp URI do not start a broker connection.
    /// </summary>
    public bool Enabled { get; set; }

    public int PollIntervalSeconds { get; set; } = 1;

    public string[] Schemas { get; set; } = [];
}
