# A busy PC now and then fails a test that is fine, while a release is built and packed beside the tests. Up to three such tests get one more
# try, alone and with nothing beside them. Everything else stops the release: more failures, a second failure, or a run that did not finish.
$script:mostAgain = 3

# What a run says in its .trx file: every result, and how it ended. $null when there is none, as after a crash.
function Read-Results([string]$File) {
    if (-not (Test-Path -LiteralPath $File)) { return $null }
    $all = [xml]::new()
    try { $all.Load((Resolve-Path -LiteralPath $File).ProviderPath) } catch { return $null } # Cut off in the middle.
    $names = [Xml.XmlNamespaceManager]::new($all.NameTable)
    $names.AddNamespace('t', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')
    $end = $all.SelectSingleNode('/t:TestRun/t:ResultSummary', $names)
    if (-not $end) { return $null }
    $methods = @{}
    foreach ($u in $all.SelectNodes('//t:UnitTest', $names)) { $m = $u.SelectSingleNode('t:TestMethod', $names); $methods[$u.GetAttribute('id')] = "$($m.GetAttribute('className')).$($m.GetAttribute('name'))" }
    $results = @(foreach ($r in $all.SelectNodes('/t:TestRun/t:Results/t:UnitTestResult', $names)) {
        [pscustomobject]@{ Name = $r.GetAttribute('testName'); Method = $methods[$r.GetAttribute('testId')]; Outcome = $r.GetAttribute('outcome') }
    })
    $counted = $end.SelectSingleNode('t:Counters', $names)
    [pscustomobject]@{
        Results = $results
        Failed = @($results | Where-Object Outcome -eq 'Failed')
        # Everything that began also came to an end, the numbers agree with the list, and nothing but failed tests was complained of.
        Whole = $end.GetAttribute('outcome') -in 'Completed', 'Failed' -and [int]$counted.GetAttribute('total') -eq $results.Count -and [int]$counted.GetAttribute('failed') -eq @($results | Where-Object Outcome -eq 'Failed').Count `
            -and -not $all.SelectSingleNode("//t:RunInfo[@outcome='Error' and not(contains(t:Text, '[FAIL]'))]", $names)
    }
}

# Decides after the first run. Throws unless everything passed in the end. $Run gets a filter for the tests and a file for their results, and gives the exit code.
function Confirm-Tests([int]$Code, [string]$First, [string]$Second, [scriptblock]$Run, [string]$Otherwise = 'Nothing was published.') {
    if ($Code -eq 0) { return }
    $was = Read-Results $First
    if (-not $was -or -not $was.Whole -or -not $was.Failed) { throw "The tests did not come to their end. $Otherwise" }
    $list = ($was.Failed | ForEach-Object { "  $($_.Name)" }) -join "`n"
    if ($was.Failed.Count -gt $script:mostAgain) { throw "$($was.Failed.Count) tests failed. $Otherwise`n$list" }
    Write-Host "== Once more, alone: $($was.Failed.Count) failed while the PC was busy" -ForegroundColor Yellow
    Write-Host $list -ForegroundColor Yellow
    if ($was.Failed | Where-Object { -not $_.Method }) { throw "A failed test could not be found again. $Otherwise" }
    if (Test-Path -LiteralPath $Second) { Remove-Item -LiteralPath $Second }
    # A test with several cases runs with all of them.
    $filter = ($was.Failed.Method | Sort-Object -Unique | ForEach-Object { "FullyQualifiedName=$_" }) -join '|'
    $again = & $Run $filter $Second
    $now = Read-Results $Second
    # Each of them by name, because a run that found no tests also ends well.
    $not = @($was.Failed | Where-Object { $n = $_.Name; -not ($now.Results | Where-Object { $_.Name -ceq $n -and $_.Outcome -eq 'Passed' }) })
    if ($again -ne 0 -or -not $now -or -not $now.Whole -or $now.Failed -or $not) {
        $still = @(@($now.Failed) + $not | Where-Object { $_ } | ForEach-Object { "  $($_.Name)" } | Sort-Object -Unique) -join "`n"
        throw "Failed again, alone. $Otherwise`n$still"
    }
    Write-Host "PASSED ONLY ON THE SECOND TRY, make them steady:`n$list" -ForegroundColor Yellow
}
