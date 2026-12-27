# Runs the MCP server and the agent on this machine. Stop with Ctrl+C.
#   MCP server: http://localhost:5731/mcp      Agent (chat page): http://localhost:5732
# The agent calls the Azure OpenAI resource that 'azd up' created, signed in as you (az login),
# so run 'azd up' once first. No API key is involved.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$env:AZURE_OPENAI_ENDPOINT = azd env get-value AZURE_OPENAI_ENDPOINT
if ($LASTEXITCODE -or -not $env:AZURE_OPENAI_ENDPOINT) { throw "No AZURE_OPENAI_ENDPOINT in the azd environment. Run 'azd up' first." }

dotnet build -c Release --nologo -v quiet
if ($LASTEXITCODE) { throw 'Build failed.' }

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$mcp = Start-Process -PassThru -NoNewWindow 'src/McpServer/bin/Release/net10.0/McpServer.exe' `
    -Environment @{ ASPNETCORE_URLS = 'http://localhost:5731' }
try {
    Write-Host "MCP server: http://localhost:5731/mcp  |  Chat page: http://localhost:5732" -ForegroundColor Green
    $env:ASPNETCORE_URLS = 'http://localhost:5732'
    $env:MCP_URL = 'http://localhost:5731/mcp'
    & 'src/Agent/bin/Release/net10.0/Agent.exe' --contentRoot (Resolve-Path 'src/Agent')
}
finally {
    Stop-Process -Id $mcp.Id -ErrorAction SilentlyContinue
}
