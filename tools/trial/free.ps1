$ErrorActionPreference='Stop'
. C:\VibeCast\retro-1.98.3\VibeCast\tools\starts.ps1
$n='VibeCast.StandIn.'+[guid]::NewGuid().ToString('N')
function Hold($s){ $c="`$m=New-Object Threading.Mutex(`$true,'$n'); Start-Sleep $s"
  $p=Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList '-NoProfile','-Command',$c; $null=$p.Handle
  for($o=$null;-not [Threading.Mutex]::TryOpenExisting($n,[ref]$o);){Start-Sleep -Milliseconds 100}; $o.Dispose(); $p }
$t=[Diagnostics.Stopwatch]::StartNew(); Confirm-Free -Name $n; "nothing open: passes after $([int]$t.ElapsedMilliseconds) ms"
$p=Hold 10; $t.Restart(); Confirm-Free -Name $n; "closes by itself: passes after $([int]$t.Elapsed.TotalSeconds) s"; $p.WaitForExit()
$p=Hold 25; $t.Restart(); try{ Confirm-Free 7 $n; 'WRONG: passed' }catch{ "stays open: stops after $([int]$t.Elapsed.TotalSeconds) s: $($_.Exception.Message)" }
"stand-in still running, not closed by it: $(-not $p.HasExited)"; $p.WaitForExit()
foreach($f in 'starts','plugin','release'){ $e=$null;$k=$null;[void][Management.Automation.Language.Parser]::ParseFile("C:\VibeCast\retro-1.98.3\VibeCast\tools\$f.ps1",[ref]$k,[ref]$e); "$f.ps1: $($e.Count) parse errors" }
