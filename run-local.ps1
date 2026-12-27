# Runs the MCP server and the agent on this machine. Stop with Ctrl+C.
#   MCP server: http://localhost:5731/mcp      Agent (chat page): http://localhost:5732
# Set your Anthropic key once (stored in your user profile, outside the repo):
#   dotnet user-secrets set ANTHROPIC_API_KEY "<your key>" --project src/Agent
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet build -c Release --nologo -v quiet
if ($LASTEXITCODE) { throw 'Build failed.' }

$env:ASPNETCORE_ENVIRONMENT = 'Development'     # loads user secrets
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
