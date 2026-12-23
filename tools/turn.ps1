# Only one release at a time on this PC, and only one full run of tests: two at once take longer than one after the other, and fail for want of time.
# A turn ends with the PowerShell that has it, however that ends. Whoever has it already may take it again.
$script:turns = @{}
function Enter-Turn([string]$Name, [int]$Minutes = 25) {
    $m = [Threading.Mutex]::new($false, "Local\VibeCast.$Name")
    $mine = $false
    try {
        $mine = $m.WaitOne(0)
        if (-not $mine) {
            Write-Host "Waiting for its turn: $Name" -ForegroundColor Yellow
            $mine = $m.WaitOne([TimeSpan]::FromMinutes($Minutes))
        }
    }
    catch [Threading.AbandonedMutexException] { $mine = $true } # The one before was stopped.
    if (-not $mine) { throw "$Name is still taken after $Minutes minutes." }
    $script:turns[$Name] = $m
}
function Exit-Turn([string]$Name) {
    if ($script:turns[$Name]) { $script:turns[$Name].ReleaseMutex(); $script:turns[$Name].Dispose(); $script:turns.Remove($Name) }
}
