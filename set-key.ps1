# Saves your Anthropic API key to the agent's .NET user secrets (outside the repo).
# Usage:  .\set-key.ps1     (paste the key when asked; it isn't shown on screen)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src/Agent'

$secure = Read-Host 'Paste your Anthropic API key (starts with sk-ant-api03-)' -AsSecureString
$key = [System.Net.NetworkCredential]::new('', $secure).Password.Trim().Trim('"', "'")

if (-not $key.StartsWith('sk-ant-api')) {
    throw "That doesn't look like an Anthropic API key (it should start with 'sk-ant-api'). Create one at https://platform.claude.com/settings/keys"
}

dotnet user-secrets set ANTHROPIC_API_KEY $key --project $project
if ($LASTEXITCODE) { throw 'Saving the key failed.' }

$saved = (dotnet user-secrets list --project $project) -match '^ANTHROPIC_API_KEY = sk-ant-api'
if ($saved) {
    Write-Host "Key saved (starts with $($key.Substring(0, 14))..., $($key.Length) characters). The running agent uses it on the next chat." -ForegroundColor Green
} else {
    throw 'The key did not save. Run: dotnet user-secrets list --project src/Agent'
}
