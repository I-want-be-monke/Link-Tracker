namespace LinkTracker.Messaging.Contracts.Configuration;

public class SchemaRegistrySettings
{
    public string Url { get; set; } = "http://localhost:8081";
    public string? BasicAuthUsername { get; set; }
    public string? BasicAuthPassword { get; set; }
}
