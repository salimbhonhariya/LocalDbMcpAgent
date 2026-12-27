using Anthropic;

namespace Agent;

/// <summary>
/// Supplies the Anthropic client. The key comes from configuration: the ANTHROPIC_API_KEY
/// environment variable (a Container Apps secret in Azure) or, locally, .NET user secrets.
/// User secrets reload while the app runs, so a key set after startup is used on the next chat.
/// </summary>
public sealed class AnthropicClientProvider(IConfiguration config)
{
    private readonly Lock _lock = new();
    private string? _key;
    private AnthropicClient? _client;

    public AnthropicClient Get()
    {
        var key = config["ANTHROPIC_API_KEY"];
        lock (_lock)
        {
            if (_client is null || key != _key)
            {
                _key = key;
                // With no key configured, the default client still finds ANTHROPIC_AUTH_TOKEN or an `ant auth login` profile.
                _client = string.IsNullOrEmpty(key) ? new AnthropicClient() : new AnthropicClient { ApiKey = key };
            }
            return _client;
        }
    }
}
