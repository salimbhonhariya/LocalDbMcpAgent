using System.Collections.Concurrent;
using Anthropic.Models.Beta.Messages;

namespace Agent;

public sealed class Conversation
{
    public SemaphoreSlim Lock { get; } = new(1, 1);
    public List<BetaMessageParam> Messages { get; set; } = [];
    public DateTimeOffset LastUsed { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// In-memory chat histories, keyed by signed-in user + conversation id. They are lost when
/// the container restarts, which is fine for a chat demo; use a database to keep them.
/// </summary>
public sealed class ConversationStore
{
    private static readonly TimeSpan Expiry = TimeSpan.FromHours(2);
    private readonly ConcurrentDictionary<string, Conversation> _conversations = new();

    public Conversation Get(string key)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (k, c) in _conversations)
            if (now - c.LastUsed > Expiry) _conversations.TryRemove(k, out _);

        var conversation = _conversations.GetOrAdd(key, _ => new Conversation());
        conversation.LastUsed = now;
        return conversation;
    }

    public void Remove(string key) => _conversations.TryRemove(key, out _);
}
