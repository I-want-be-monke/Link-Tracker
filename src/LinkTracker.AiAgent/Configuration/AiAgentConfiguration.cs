namespace LinkTracker.AiAgent.Configuration;

using LinkTracker.Messaging.Contracts.Configuration;

public class AiAgentConfiguration
{
    public FilteringSettings Filtering { get; set; } = new();
    public SummarizationSettings Summarization { get; set; } = new();
    public PrioritizationSettings Prioritization { get; set; } = new();
    public GroupingSettings Grouping { get; set; } = new();
}
