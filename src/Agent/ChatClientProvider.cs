using System.ClientModel.Primitives;
using Azure.Identity;
using Microsoft.Extensions.AI;
using OpenAI;

namespace Agent;

/// <summary>
/// Builds the chat client for Azure OpenAI's OpenAI-compatible v1 endpoint, signed in with
/// Entra ID (no API key). DefaultAzureCredential uses the container app's managed identity
/// in Azure (AZURE_CLIENT_ID picks it) and your az login when run locally.
/// </summary>
public sealed class ChatClientProvider
{
    public ChatClientProvider(IConfiguration config)
    {
        var endpoint = config["AZURE_OPENAI_ENDPOINT"]
            ?? throw new InvalidOperationException("AZURE_OPENAI_ENDPOINT is not set (azd env get-value AZURE_OPENAI_ENDPOINT).");
        Deployment = config["AZURE_OPENAI_DEPLOYMENT"] ?? "chat";

        var auth = new BearerTokenPolicy(new DefaultAzureCredential(), "https://cognitiveservices.azure.com/.default");
        var options = new OpenAIClientOptions { Endpoint = new Uri(new Uri(endpoint), "openai/v1/") };

        // Token-credential constructor: the pattern Microsoft documents for Azure OpenAI's v1 endpoint,
        // still marked experimental in the OpenAI SDK.
#pragma warning disable OPENAI001
        Client = new OpenAIClient(auth, options)
            .GetChatClient(Deployment)
            .AsIChatClient()
            .AsBuilder()
            // Runs the model's tool calls against the MCP server and sends the results back.
            .UseFunctionInvocation(configure: f => f.MaximumIterationsPerRequest = 10)
            .Build();
#pragma warning restore OPENAI001
    }

    public string Deployment { get; }
    public IChatClient Client { get; }
}
