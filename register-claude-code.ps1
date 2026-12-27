# Local use: build -> smoke test -> publish -> (re)register the MCP server with Claude Code (stdio).
# Usage:  ./register-claude-code.ps1        Skip the smoke test with -SkipTests.
# Registers in user scope, so the tools are available in Claude Code in any folder.
param([switch]$SkipTests, [string]$Name = 'localdb')
$ErrorActionPreference = 'Stop'

$root       = $PSScriptRoot
$project    = Join-Path $root 'src/McpServer'
$publishDir = Join-Path $root 'publish'
$exe        = Join-Path $publishDir 'McpServer.exe'

function Step($text) { Write-Host "`n==> $text" -ForegroundColor Cyan }

# Finds the Claude Code CLI: on PATH, else the newest copy bundled with the VS Code extension.
function Find-Claude {
    $cmd = Get-Command claude -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $bundled = Get-ChildItem "$env:USERPROFILE\.vscode\extensions\anthropic.claude-code-*\resources\native-binary\claude.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [version]($_.FullName -replace '.*claude-code-([\d.]+)-.*', '$1') } -Descending |
        Select-Object -First 1
    if ($bundled) { return $bundled.FullName }
    throw 'Claude Code CLI not found. Install it with: irm https://claude.ai/install.ps1 | iex'
}

Step 'Build'
dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE) { throw 'Build failed.' }

if (-not $SkipTests) {
    Step 'Smoke test'
    & (Join-Path $root 'smoke-test.ps1')
}

# Claude keeps the published exe running, which locks it. Stop only instances of this exe.
$running = Get-Process McpServer -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) {
    Step "Stopping $($running.Count) running instance(s) of the published server so it can be replaced"
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

Step 'Publish'
dotnet publish $project -c Release -o $publishDir --nologo -v quiet
if ($LASTEXITCODE) { throw 'Publish failed.' }

Step "Register '$Name' with Claude Code"
$claude = Find-Claude
& $claude mcp remove $Name -s user 2>$null | Out-Null   # fine if it wasn't registered
& $claude mcp add $Name -s user -- $exe --stdio
if ($LASTEXITCODE) { throw 'claude mcp add failed.' }
& $claude mcp get $Name

Write-Host "`nDone. In an open Claude Code chat, run /mcp and reconnect '$Name' (or start a new chat)." -ForegroundColor Green
