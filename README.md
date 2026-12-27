# LocalDb MCP Agent

A chat agent that answers questions about a small store database. Claude decides which database tools to call, and an MCP server written in C# runs them.

```
Browser ──(Entra sign-in)──► Agent (ASP.NET Core + Claude) ──MCP over HTTP──► MCP server (C#) ──► SQLite
                                     │
                                     └──► Anthropic API (claude-opus-5-6)
```

| Project | What it does |
|---|---|
| [src/McpServer](src/McpServer) | MCP server with six tools over a SQLite database: `list_products`, `get_product`, `search_products`, `get_customer_orders`, `update_stock`, `query_database` (read-only SQL). Runs over Streamable HTTP at `/mcp`, or over stdio with `--stdio`. |
| [src/Agent](src/Agent) | Web chat page plus `POST /api/chat`. Sends each prompt to Claude with the MCP server's tools. The Anthropic SDK's tool runner carries out each tool call against the MCP server and returns the results to Claude. Keeps each signed-in user's chat history in memory. |
| [infra](infra) | Bicep for Azure Container Apps: the MCP server with internal-only ingress, the agent behind Entra sign-in, a container registry, a managed identity and Log Analytics. |

## Run locally

```powershell
dotnet build -c Release
./smoke-test.ps1                                   # MCP server over stdio, no API key needed

# Terminal 1: MCP server over HTTP
$env:ASPNETCORE_URLS = 'http://localhost:5731'; dotnet run --project src/McpServer

# Terminal 2: agent (reaches the MCP server at http://localhost:5731/mcp by default)
$env:ANTHROPIC_API_KEY = '<your key>'; $env:ASPNETCORE_URLS = 'http://localhost:5732'; dotnet run --project src/Agent
```

Then open http://localhost:5732. Get an API key from the Claude Console: https://platform.claude.com/settings/keys

## Deploy to Azure

Needs the Azure Developer CLI (`azd`), a subscription, and permission to create an Entra app registration. The registration is used for sign-in.

```powershell
azd auth login
azd env new localdb-agent-prod
azd env set AZURE_LOCATION eastus2
azd env set ANTHROPIC_API_KEY '<your key>'      # stored in .azure/ (gitignored) and as a Container Apps secret
azd up
```

`azd up` prints `AGENT_URL`. Open it and sign in with your Entra account. Redeploy code changes with `azd deploy`, and remove everything with `azd down --purge`.

What it runs: two Container Apps with one replica each (0.25 and 0.5 vCPU), a Basic container registry and a Log Analytics workspace. You pay Azure for those, plus Anthropic for the tokens each chat uses.

Things to know:
- **The data resets.** The database is SQLite inside the MCP container, so it goes back to the sample data whenever that container restarts. For real data, point `StoreRepository` at Azure SQL or PostgreSQL.
- **Chat history is kept in memory,** so the agent runs one replica and loses chats when it restarts.
- **`update_stock` asks before it writes.** The system prompt tells Claude to state the change and wait for the user to confirm. It's an instruction to the model, not a hard approval gate.
- **Claude Opus 5.6 needs 30-day data retention** on your Anthropic organization. Use `azd env set ANTHROPIC_MODEL claude-opus-5-5` if your organization uses zero data retention.

## Use the MCP server in Claude Code

```powershell
./register-claude-code.ps1     # build, smoke test, publish to ./publish, register as 'localdb' (user scope)
```

Then run `/mcp` in Claude Code, or start a new chat.
