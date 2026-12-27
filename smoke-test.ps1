# Smoke test: starts the MCP server and speaks JSON-RPC to it over stdio, as Claude does.
# Usage: dotnet build -c Release; ./smoke-test.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot "src/McpServer/bin/Release/net10.0/McpServer$(if ($IsWindows) { '.exe' })"
if (-not (Test-Path $exe)) { throw "Build first: dotnet build -c Release" }

$psi = [System.Diagnostics.ProcessStartInfo]::new($exe, '--stdio')
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.UseShellExecute = $false
$proc = [System.Diagnostics.Process]::Start($psi)

$script:id = 0
function Send-Rpc([string]$method, $params, [switch]$Notify) {
    $msg = @{ jsonrpc = '2.0'; method = $method }
    if ($null -ne $params) { $msg.params = $params }
    if (-not $Notify) { $msg.id = ++$script:id }
    $proc.StandardInput.WriteLine(($msg | ConvertTo-Json -Depth 10 -Compress))
    $proc.StandardInput.Flush()
    if ($Notify) { return }
    while ($true) {   # skip any server-initiated messages until our response arrives
        $line = $proc.StandardOutput.ReadLine()
        if ($null -eq $line) { throw "Server exited. stderr: $($proc.StandardError.ReadToEnd())" }
        $resp = $line | ConvertFrom-Json
        if ($resp.id -eq $script:id) { return $resp }
    }
}

function Invoke-Tool([string]$name, [hashtable]$arguments = @{}) {
    $r = Send-Rpc 'tools/call' @{ name = $name; arguments = $arguments }
    if ($r.error) { throw "$name failed: $($r.error.message)" }
    Write-Host "`n--- $name $($arguments | ConvertTo-Json -Compress)" -ForegroundColor Cyan
    Write-Host $r.result.content[0].text
    if ($r.result.isError) { throw "$name returned isError" }
    return $r.result
}

try {
    $init = Send-Rpc 'initialize' @{
        protocolVersion = '2025-06-18'
        capabilities    = @{}
        clientInfo      = @{ name = 'smoke-test'; version = '1.0' }
    }
    Write-Host "Connected to $($init.result.serverInfo.name) (protocol $($init.result.protocolVersion))" -ForegroundColor Green
    Send-Rpc 'notifications/initialized' $null -Notify

    $tools = (Send-Rpc 'tools/list' @{}).result.tools
    Write-Host "Tools: $($tools.name -join ', ')" -ForegroundColor Green

    Invoke-Tool 'list_products' @{ category = 'Peripherals' } | Out-Null
    Invoke-Tool 'get_product' @{ id = 3 } | Out-Null
    Invoke-Tool 'search_products' @{ term = 'usb' } | Out-Null
    Invoke-Tool 'get_customer_orders' @{ customerName = 'contoso' } | Out-Null
    Invoke-Tool 'query_database' @{ sql = 'SELECT Category, SUM(Stock) AS TotalStock FROM Products GROUP BY Category ORDER BY Category' } | Out-Null

    # Read-only guard: a write through query_database must be refused by SQLite.
    $w = Invoke-Tool 'query_database' @{ sql = 'DELETE FROM Products' }
    if ($w.content[0].text -notmatch 'readonly') { throw 'Expected the write to be rejected' }

    Write-Host "`nSMOKE TEST PASSED" -ForegroundColor Green
}
finally {
    $proc.StandardInput.Close()
    if (-not $proc.WaitForExit(5000)) { $proc.Kill() }
}
