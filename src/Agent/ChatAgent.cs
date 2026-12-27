using System.Text.Json;
using Anthropic.Helpers.Beta;
using Anthropic.Models.Beta.Messages;

namespace Agent;

public sealed record ToolCall(string Name, string Input);
public sealed record ChatReply(string Reply, IReadOnlyList<ToolCall> ToolCalls);

/// <summary>
/// Answers one user prompt: Claude reads the conversation, calls MCP tools as it needs them
/// (the SDK's tool runner executes each call against the MCP server and feeds the result back),
/// and replies when it is done.
/// </summary>
public sealed class ChatAgent(AnthropicClientProvider anthropic, McpConnection mcp, ConversationStore store, IConfiguration config)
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

    private readonly string _model = config["ANTHROPIC_MODEL"] ?? "claude-opus-5-6";

    public async Task<ChatReply> AskAsync(string conversationKey, string prompt, CancellationToken ct)
    {
        var conversation = store.Get(conversationKey);
        await conversation.Lock.WaitAsync(ct);
        try
        {
            var tools = await mcp.GetToolsAsync(ct);
            List<BetaMessageParam> messages = [.. conversation.Messages, new BetaUserMessageParam { Content = prompt }];

            var runner = anthropic.Get().Beta.Messages.ToolRunner(
                new MessageCreateParams
                {
                    Model = _model,
                    MaxTokens = 16000,
                    System = SystemPrompt,
                    Messages = messages,
                    OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
                    // If Claude declines in a category that has a recommended fallback model,
                    // that model answers inside the same call.
                    Betas = ["server-side-fallback-2026-07-01"],
                    Fallbacks = new Default(),
                },
                tools,
                maxIterations: 10);

            var toolCalls = new List<ToolCall>();
            BetaMessage? last = null;
            await foreach (var message in runner.WithCancellation(ct))
            {
                last = message;
                foreach (var block in message.Content)
                    if (block.TryPickToolUse(out BetaToolUseBlock? use))
                        toolCalls.Add(new ToolCall(use.Name, JsonSerializer.Serialize(use.Input)));
            }

            if (last is null) throw new InvalidOperationException("Claude returned no message.");
            var stop = last.StopReason?.Raw();

            // Hit maxIterations mid tool-use: the history ends on an unanswered tool call, so don't keep it.
            if (stop == "tool_use")
                return new ChatReply("I needed too many steps for that. Try asking something narrower.", toolCalls);

            // Keep the whole exchange (tool calls and results included) for the next prompt.
            // The runner appends each response to its params; add the final reply if it isn't there yet.
            // Blocks go back as their raw JSON, so thinking blocks stay byte-for-byte intact.
            List<BetaMessageParam> history = [.. runner.Params.Messages];
            if (history.Count == 0 || !IsAssistant(history[^1]))
                history.Add(new BetaAssistantMessageParam { Content = last.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
            conversation.Messages = history;

            var text = string.Join("\n\n", last.Content
                .Select(b => b.TryPickText(out BetaTextBlock? t) ? t.Text : null)
                .Where(t => !string.IsNullOrWhiteSpace(t)));

            if (stop == "refusal")
                text = string.IsNullOrWhiteSpace(text) ? "Claude declined to answer that request." : text;
            else if (stop == "max_tokens")
                text += "\n\n(The answer was cut off because it hit the length limit.)";

            return new ChatReply(text, toolCalls);
        }
        finally { conversation.Lock.Release(); }
    }

    // Read the role from the JSON: params wrapped from raw JSON don't match TryPick*.
    private static bool IsAssistant(BetaMessageParam message) =>
        message.Json.ValueKind == JsonValueKind.Object
        && message.Json.TryGetProperty("role", out var role)
        && role.GetString() == "assistant";
}
