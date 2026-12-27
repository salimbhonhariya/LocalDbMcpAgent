using ModelContextProtocol.Client;

namespace Agent;

/// <summary>
/// One MCP client for the app, connected to the MCP server over Streamable HTTP.
/// Its tools are listed once; each McpClientTool is an AIFunction that forwards calls to the server.
/// </summary>
public sealed class McpConnection(IConfiguration config, ILoggerFactory loggerFactory) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private McpClient? _client;
    private IReadOnlyList<McpClientTool>? _tools;

    public Uri Endpoint { get; } = new(config["MCP_URL"] ?? "http://localhost:5731/mcp");

    public async Task<IReadOnlyList<McpClientTool>> GetToolsAsync(CancellationToken ct)
    {
        if (_tools is { } cached) return cached;
        await _gate.WaitAsync(ct);
        try
        {
            if (_tools is { } again) return again;
            _client ??= await McpClient.CreateAsync(
                new HttpClientTransport(new HttpClientTransportOptions { Endpoint = Endpoint, Name = "localdb" }, loggerFactory),
                loggerFactory: loggerFactory,
                cancellationToken: ct);
            _tools = [.. await _client.ListToolsAsync(cancellationToken: ct)];
            return _tools;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Drops the connection so the next request reconnects, e.g. after the server was unreachable.</summary>
    public async Task ResetAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_client is not null) await _client.DisposeAsync();
            _client = null;
            _tools = null;
        }
        finally { _gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null) await _client.DisposeAsync();
    }
}
