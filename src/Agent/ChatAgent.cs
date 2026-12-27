using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Agent;

public sealed record ToolCall(string Name, string Input);
public sealed record ChatReply(string Reply, IReadOnlyList<ToolCall> ToolCalls);

/// <summary>
/// Answers one user prompt: the model reads the conversation, calls MCP tools as it needs them
/// (the function-invocation layer executes each call against the MCP server and feeds the result
/// back), and replies when it is done.
/// </summary>
public sealed class ChatAgent(ChatClientProvider chat, McpConnection mcp, ConversationStore store)
{
    private const string SystemPrompt = """
        You are the assistant for a small computer-accessories store. You answer questions about
        its products, stock, customers and orders using the store database tools.

        Look data up with the tools rather than guessing, and say so when the data doesn't
        answer the question. Prices are in US dollars. Keep answers short; use a Markdown table
        when you list more than three rows.

        update_stock changes the database. Before calling it, tell the user exactly which product
        and stock value you will set, and call it only after they confirm in a later message.
        """;

    public async Task<ChatReply> AskAsync(string conversationKey, string prompt, CancellationToken ct)
    {
        var conversation = store.Get(conversationKey);
        await conversation.Lock.WaitAsync(ct);
        try
        {
            var tools = await mcp.GetToolsAsync(ct);
            var userMessage = new ChatMessage(ChatRole.User, prompt);
            List<ChatMessage> messages = [new(ChatRole.System, SystemPrompt), .. conversation.Messages, userMessage];

            var response = await chat.Client.GetResponseAsync(messages, new ChatOptions { Tools = [.. tools] }, ct);

            var contents = response.Messages.SelectMany(m => m.Contents).ToList();
            var toolCalls = contents.OfType<FunctionCallContent>()
                .Select(c => new ToolCall(c.Name, JsonSerializer.Serialize(c.Arguments)))
                .ToList();

            // Hit the iteration cap mid tool-use: the history would end on an unanswered call, so don't keep it.
            var answered = contents.OfType<FunctionResultContent>().Select(r => r.CallId).ToHashSet();
            if (contents.OfType<FunctionCallContent>().Any(c => !answered.Contains(c.CallId)))
                return new ChatReply("I needed too many steps for that. Try asking something narrower.", toolCalls);

            // Keep the whole exchange (tool calls and results included) for the next prompt.
            conversation.Messages = [.. conversation.Messages, userMessage, .. response.Messages];

            var text = response.Text;
            if (response.FinishReason == ChatFinishReason.ContentFilter)
                text = string.IsNullOrWhiteSpace(text) ? "The model's content filter blocked that answer." : text;
            else if (response.FinishReason == ChatFinishReason.Length)
                text += "\n\n(The answer was cut off because it hit the length limit.)";

            return new ChatReply(text, toolCalls);
        }
        finally { conversation.Lock.Release(); }
    }
}
