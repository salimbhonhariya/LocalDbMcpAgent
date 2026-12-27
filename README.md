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

## CI/CD (GitHub Actions)

| Workflow | Runs on | What it does |
|---|---|---|
| [ci.yml](.github/workflows/ci.yml) | pull requests, and before every deploy | Builds, smoke-tests the MCP server over stdio and HTTP, checks for vulnerable packages, lints the Bicep, builds both images |
| [cd.yml](.github/workflows/cd.yml) | every push to `main`, or by hand | Runs CI, then `azd provision` and `azd deploy`. Skipped until the settings below exist. |

GitHub signs in to Azure with OpenID Connect, so no Azure secret is stored in GitHub. The only secret is the Anthropic key.

**One-time setup for deploys:**

1. Deploy once from your machine (`azd up`, see above). That creates the Entra app registration for sign-in, which the pipeline then reuses, so the pipeline's identity needs no Entra permissions.
2. Create an identity for GitHub and let it deploy to the subscription:
   ```powershell
   $sub = az account show --query id -o tsv
   az group create -n rg-localdb-agent-cicd -l eastus2
   $id = az identity create -g rg-localdb-agent-cicd -n id-github-localdb-agent | ConvertFrom-Json
   az identity federated-credential create -g rg-localdb-agent-cicd --identity-name id-github-localdb-agent -n github-main `
     --issuer https://token.actions.githubusercontent.com --audiences api://AzureADTokenExchange `
     --subject repo:salimbhonhariya/LocalDbMcpAgent:ref:refs/heads/main
   # Contributor creates the resources; RBAC Administrator lets the Bicep grant the apps' AcrPull role.
   az role assignment create --assignee-object-id $id.principalId --assignee-principal-type ServicePrincipal --role Contributor --scope /subscriptions/$sub
   az role assignment create --assignee-object-id $id.principalId --assignee-principal-type ServicePrincipal --role "Role Based Access Control Administrator" --scope /subscriptions/$sub
   ```
3. Add the repository variables and the secret (the secret command asks for the key, so it doesn't land in your shell history):
   ```powershell
   gh variable set AZURE_CLIENT_ID --body $id.clientId
   gh variable set AZURE_TENANT_ID --body (az account show --query tenantId -o tsv)
   gh variable set AZURE_SUBSCRIPTION_ID --body $sub
   gh variable set AZURE_ENV_NAME --body localdb-agent-prod
   gh variable set AZURE_LOCATION --body eastus2
   gh variable set AUTH_CLIENT_ID --body (azd env get-value AUTH_CLIENT_ID)
   gh secret set ANTHROPIC_API_KEY
   ```

After that, every push to `main` deploys. Optionally set `ANTHROPIC_MODEL` as a variable to change the model.

## Use the MCP server in Claude Code

```powershell
./register-claude-code.ps1     # build, smoke test, publish to ./publish, register as 'localdb' (user scope)
```

Then run `/mcp` in Claude Code, or start a new chat.
------------------------
<img width="1276" height="789" alt="LocalDbMcpAgent" src="https://github.com/user-attachments/assets/a837e715-786c-418d-a0a3-2ba411f7702d" />
