using McpServer.Data;

// Two ways to run the same tools:
//   McpServer --stdio   local, for Claude Code / Claude Desktop (stdin/stdout carry the protocol)
//   McpServer           HTTP (Streamable HTTP at /mcp), for the agent in Azure
var useStdio = args.Contains("--stdio");

// DB file: LOCALDB_PATH, or localdb.sqlite next to the executable.
var dbPath = Environment.GetEnvironmentVariable("LOCALDB_PATH")
             ?? Path.Combine(AppContext.BaseDirectory, "localdb.sqlite");
var database = new Database(dbPath);
database.EnsureCreatedAndSeeded();

if (useStdio)
{
    var builder = Host.CreateApplicationBuilder(args);
    // stdout carries the MCP protocol, so every log line must go to stderr.
    builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
    AddServices(builder.Services, database).WithStdioServerTransport();
    await builder.Build().RunAsync();
}
else
{
    var builder = WebApplication.CreateBuilder(args);
    // Stateless: no MCP session to lose when the container restarts or scales.
    AddServices(builder.Services, database).WithHttpTransport(o => o.Stateless = true);

    var app = builder.Build();
    app.MapGet("/healthz", () => Results.Ok("ok"));
    app.MapMcp("/mcp");
    await app.RunAsync();
}

static IMcpServerBuilder AddServices(IServiceCollection services, Database database)
{
    services.AddSingleton(database);
    services.AddSingleton<StoreRepository>();
    return services.AddMcpServer().WithToolsFromAssembly();
}
