# Only one release at a time on this PC, and only one full run of tests: two at once take longer than one after the other, and fail for want of time.
# A turn ends with the PowerShell that has it, however that ends. Whoever has it already may take it again.
$script:turns = @{}
# Whoever uses the PC goes first, often with VibeCast itself. What is started from here gets the same.
# Where other work with normal priority keeps every core busy, that left nothing at all, and tests ran out of time. VIBECAST_BUSY=1 is for that.
try { [Diagnostics.Process]::GetCurrentProcess().PriorityClass = if ($env:VIBECAST_BUSY) { 'Normal' } else { 'BelowNormal' } } catch { }
# Something that takes a while, such as the tests, while this script goes on with what does not need its result. What it says is shown by Complete-Beside.
function Start-Beside([string]$Name, [string]$Program, [string]$Given) {
    $out = [IO.Path]::GetTempFileName()
    $p = Start-Process $Program $Given -NoNewWindow -PassThru -RedirectStandardOutput $out -RedirectStandardError "$out.err"
    [void]$p.Handle # Without it there is no exit code later.
    @{ name = $Name; run = $p; out = $out }
}
# Waits for it. Whatever must not happen before it went well comes after this.
function Complete-Beside($It, [string]$Otherwise) {
    if ((Wait-Beside $It) -ne 0) { throw "$($It.name) failed. $Otherwise" }
}
# Waits for it too, but only gives its exit code. Whoever calls this has to decide.
function Wait-Beside($It) {
    $It.run.WaitForExit()
    Get-Content $It.out, "$($It.out).err" -Encoding utf8 | Where-Object { $_ } | Write-Host
    $code = $It.run.ExitCode
    Stop-Beside $It
    $code
}
# Also when this script fails or is stopped: what it started does not go on alone.
function Stop-Beside($It) {
    if (-not $It) { return }
    if (-not $It.run.HasExited) { taskkill /pid $It.run.Id /t /f | Out-Null }
    Remove-Item $It.out, "$($It.out).err" -ErrorAction SilentlyContinue
}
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

# What passed all tests, by its files and the .NET that tested it, so that a release that failed later does not repeat them. Shared by all worktrees.
function Get-TestedState([string]$Dir) { "$(git -C $Dir rev-parse 'HEAD^{tree}') $(dotnet --version)" }
function Get-TestedList([string]$Dir) { Join-Path (git -C $Dir rev-parse --path-format=absolute --git-common-dir) 'vibecast-tested.txt' }
function Test-Tested([string]$Dir, [string]$What) { $f = Get-TestedList $Dir; (Test-Path $f) -and [IO.File]::ReadAllLines($f) -contains $What }
function Add-Tested([string]$Dir, [string]$What) { [IO.File]::AppendAllText((Get-TestedList $Dir), "$What`n") }
