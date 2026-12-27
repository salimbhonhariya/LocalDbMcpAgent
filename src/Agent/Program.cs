using Agent;
using System.ClientModel;
using Azure.Identity;

var builder = WebApplication.CreateBuilder(args);

// AZURE_OPENAI_ENDPOINT / AZURE_OPENAI_DEPLOYMENT: environment variables, or locally user secrets.
// Sign-in is Entra ID: the managed identity in Azure, az login locally.
builder.Services.AddSingleton<ChatClientProvider>();
builder.Services.AddSingleton<McpConnection>();
builder.Services.AddSingleton<ConversationStore>();
builder.Services.AddSingleton<ChatAgent>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/healthz", () => Results.Ok("ok"));

app.MapPost("/api/chat", async (ChatRequest req, HttpContext http, ChatAgent agent, McpConnection mcp, ILogger<Program> log, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Message) || req.Message.Length > 4000)
        return Results.BadRequest(new { error = "Message must be 1-4000 characters." });
    if (!Guid.TryParse(req.ConversationId, out _))
        return Results.BadRequest(new { error = "conversationId must be a GUID." });

    try
    {
        return Results.Ok(await agent.AskAsync(ConversationKey(http, req.ConversationId), req.Message, ct));
    }
    catch (ClientResultException ex) when (ex.Status == 429)
    {
        return Results.Json(new { error = "The model is rate limited right now. Try again in a minute." }, statusCode: 429);
    }
    catch (ClientResultException ex)
    {
        log.LogError(ex, "Model call failed with status {Status}", ex.Status);
        return Results.Json(new { error = "The call to the model failed. See the app logs." }, statusCode: 502);
    }
    catch (AuthenticationFailedException ex)
    {
        log.LogError(ex, "Could not get an Entra ID token for Azure OpenAI");
        return Results.Json(new { error = "Couldn't sign in to Azure OpenAI. Locally, run az login." }, statusCode: 500);
    }
    catch (HttpRequestException ex)
    {
        log.LogError(ex, "MCP server unreachable at {Endpoint}", mcp.Endpoint);
        await mcp.ResetAsync();
        return Results.Json(new { error = "The store database (MCP server) is unreachable." }, statusCode: 503);
    }
});

app.MapPost("/api/reset", (ChatRequest req, HttpContext http, ConversationStore store) =>
{
    store.Remove(ConversationKey(http, req.ConversationId));
    return Results.NoContent();
});

app.Run();

// Built-in auth in Container Apps sets this header for the signed-in user; locally there is none.
static string ConversationKey(HttpContext http, string conversationId) =>
    $"{http.Request.Headers["X-MS-CLIENT-PRINCIPAL-ID"].FirstOrDefault() ?? "local"}:{conversationId}";

record ChatRequest(string ConversationId, string Message);
