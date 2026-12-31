# LocalDb MCP Agent

A chat agent that answers questions about a small store database. An Azure OpenAI model (gpt-5.4-mini) decides which database tools to call, and an MCP server written in C# runs them.

```
Browser ──(Entra sign-in)──► Agent (ASP.NET Core) ──MCP over HTTP──► MCP server (C#) ──► SQLite
                                     │
                                     └──(managed identity)──► Azure OpenAI (gpt-5.4-mini)
```

| Project | What it does |
|---|---|
| [src/McpServer](src/McpServer) | MCP server with six tools over a SQLite database: `list_products`, `get_product`, `search_products`, `get_customer_orders`, `update_stock`, `query_database` (read-only SQL). Runs over Streamable HTTP at `/mcp`, or over stdio with `--stdio`. |
| [src/Agent](src/Agent) | Web chat page plus `POST /api/chat`. Sends each prompt to the model with the MCP server's tools, through `Microsoft.Extensions.AI`. Its function-invocation layer carries out each tool call against the MCP server and returns the results to the model. Signs in to Azure OpenAI with Entra ID, so there is no API key. Keeps each signed-in user's chat history in memory. |
| [infra](infra) | Bicep for Azure Container Apps: the MCP server with internal-only ingress, the agent behind Entra sign-in, an Azure OpenAI account with a `chat` deployment, a container registry, a managed identity and Log Analytics. |

## Run locally

```powershell
dotnet build -c Release
./smoke-test.ps1        # MCP server over stdio, needs nothing else
./run-local.ps1         # MCP server on :5731 and the agent on :5732
```

Then open http://localhost:5732. The agent uses the Azure OpenAI resource from `azd up` (below), signed in with your `az login`. `azd up` gives your account the *Cognitive Services OpenAI User* role on it, so run it once first.

## Use the MCP server in VS Code

This workspace includes `.vscode/mcp.json`, which registers the local MCP server as `localdb` and starts it over stdio. Open this repository in VS Code, open the MCP server list from the Chat view, and start `localdb`. Approve the workspace MCP configuration if prompted; its six database tools will then be available in Copilot Chat. This local server uses the sample SQLite database and does not require Azure or `azd up`.

## Deploy to Azure

Needs the Azure Developer CLI (`azd`), a subscription with `gpt-5.4-mini` DataZoneStandard quota in your region, and permission to create an Entra app registration. The registration is used for sign-in.

```powershell
azd auth login
azd env new localdb-agent-prod
azd env set AZURE_LOCATION eastus2
azd up
```

`azd up` prints `AGENT_URL`. Open it and sign in with your Entra account. Redeploy code changes with `azd deploy`, and remove everything with `azd down --purge`.

What it runs: two Container Apps with one replica each (0.25 and 0.5 vCPU), an Azure OpenAI account (pay per token, 30K tokens per minute), a Basic container registry and a Log Analytics workspace. Change the model with `azd env set CHAT_MODEL_NAME` and `CHAT_MODEL_VERSION`.

Things to know:
- **The data resets.** The database is SQLite inside the MCP container, so it goes back to the sample data whenever that container restarts. For real data, point `StoreRepository` at Azure SQL or PostgreSQL.
- **Chat history is kept in memory,** so the agent runs one replica and loses chats when it restarts.
- **`update_stock` asks before it writes.** The system prompt tells the model to state the change and wait for the user to confirm. It's an instruction to the model, not a hard approval gate.
- **No keys anywhere.** The Azure OpenAI account has key access turned off; the agent's managed identity has the *Cognitive Services OpenAI User* role on it.

## CI/CD (GitHub Actions)

| Workflow | Runs on | What it does |
|---|---|---|
| [ci.yml](.github/workflows/ci.yml) | pull requests, and before every deploy | Builds, smoke-tests the MCP server over stdio and HTTP, checks for vulnerable packages, lints the Bicep, builds both images |
| [cd.yml](.github/workflows/cd.yml) | every push to `main`, or by hand | Runs CI, then `azd provision` and `azd deploy`. Skipped until the settings below exist. |

GitHub signs in to Azure with OpenID Connect, so no Azure secret is stored in GitHub. The app itself needs no secret either.

**One-time setup for deploys:**

1. Deploy once from your machine (`azd up`, see above). That creates the Entra app registration for sign-in, which the pipeline then reuses, so the pipeline's identity needs no Entra permissions.
2. Create an identity for GitHub and let it deploy to the subscription:
   ```powershell
   $sub = az account show --query id -o tsv
   az group create -n rg-localdb-agent-cicd -l eastus2
   $id = az identity create -g rg-localdb-agent-cicd -n id-github-localdb-agent | ConvertFrom-Json
   # GitHub's token subject includes the owner and repository IDs: repo:<owner>@<ownerId>/<repo>@<repoId>:ref:refs/heads/main
   $ids = gh api repos/salimbhonhariya/LocalDbMcpAgent --jq '"\(.owner.id) \(.id)"'
   $ownerId, $repoId = $ids -split ' '
   az identity federated-credential create -g rg-localdb-agent-cicd --identity-name id-github-localdb-agent -n github-main `
     --issuer https://token.actions.githubusercontent.com --audiences api://AzureADTokenExchange `
     --subject "repo:salimbhonhariya@$ownerId/LocalDbMcpAgent@${repoId}:ref:refs/heads/main"
   # Contributor creates the resources (the Bicep deploys at subscription scope).
   az role assignment create --assignee-object-id $id.principalId --assignee-principal-type ServicePrincipal --role Contributor --scope /subscriptions/$sub
   # RBAC Administrator only on the app's resource group, and only for the two roles the Bicep grants:
   # AcrPull (7f951dda-...) and Cognitive Services OpenAI User (5e0bd9bd-...).
   $roles = '7f951dda-4ed3-4680-a7ca-43fe172d538d, 5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
   $condition = "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$roles})) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$roles}))"
   az role assignment create --assignee-object-id $id.principalId --assignee-principal-type ServicePrincipal --role "Role Based Access Control Administrator" `
     --scope /subscriptions/$sub/resourceGroups/rg-localdb-agent-prod --condition $condition --condition-version 2.0
   ```
3. Add the repository variables:
   ```powershell
   gh variable set AZURE_CLIENT_ID --body $id.clientId
   gh variable set AZURE_TENANT_ID --body (az account show --query tenantId -o tsv)
   gh variable set AZURE_SUBSCRIPTION_ID --body $sub
   gh variable set AZURE_ENV_NAME --body localdb-agent-prod
   gh variable set AZURE_LOCATION --body eastus2
   gh variable set AUTH_CLIENT_ID --body (azd env get-value AUTH_CLIENT_ID)
   ```

After that, every push to `main` deploys.

## Use the MCP server in Claude Code

```powershell
./register-claude-code.ps1     # build, smoke test, publish to ./publish, register as 'localdb' (user scope)
```

Then run `/mcp` in Claude Code, or start a new chat.
------------------------
<img width="1729" height="807" alt="AgentWithMCPtoLocalDatabasewithAZureAIDeployed" src="https://github.com/user-attachments/assets/04bb00ab-aebe-4300-92f0-074de9a1e07a" />

Once you deploy to Azure, it looks like this.
<img width="1721" height="1003" alt="image" src="https://github.com/user-attachments/assets/0ffede3a-6a1d-49d5-85aa-b589437d6f33" />
<img width="1009" height="503" alt="ResourcesNeededtoDeployMCPandAgentToAzureAI" src="https://github.com/user-attachments/assets/bd7b3f29-f806-469d-83ba-6c5b6025459e" />
