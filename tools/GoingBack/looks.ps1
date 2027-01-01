<#
Pictures of the update screen while a version does not open, goes back, and nothing opens at all. Every 0.7 seconds one, for 22 seconds.

  dotnet build src\VibeCast.Updating -c Release; .\tools\GoingBack\looks.ps1 [folder for the pictures]

Starts no VibeCast: a small program of Windows stands in for it, which ends at once. On a desktop that is never shown.
#>
param([string]$To)
$ErrorActionPreference = 'Stop'
$c = Split-Path (Split-Path $PSScriptRoot)
. $c\tools\back.ps1
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class Shot { [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
 delegate bool Each(IntPtr w, IntPtr l); [StructLayout(LayoutKind.Sequential)] struct R{public int L,T,Rt,B;}
 [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr OpenDesktopW(string n,int f,bool i,uint a); [DllImport("user32")] static extern bool SetThreadDesktop(IntPtr d);
 [DllImport("user32")] static extern bool EnumDesktopWindows(IntPtr d, Each e, IntPtr l); [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w); [DllImport("user32")] static extern bool GetWindowRect(IntPtr w,out R r);
 [DllImport("user32")] static extern bool PrintWindow(IntPtr w, IntPtr dc, int f); [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr w,out int id);
 public static string Take(string desktop,string process,string file){ string said="none"; var t=new Thread(()=>{ var d=OpenDesktopW(desktop,0,false,0x10000000); SetThreadDesktop(d); SetThreadDpiAwarenessContext(new IntPtr(-4));
  EnumDesktopWindows(d,(w,_)=>{ int id; GetWindowThreadProcessId(w,out id); string n; try{n=System.Diagnostics.Process.GetProcessById(id).ProcessName;}catch{return true;} R r; GetWindowRect(w,out r); if(!IsWindowVisible(w)||!n.StartsWith(process)||r.Rt-r.L<600) return true;
   using(var b=new Bitmap(r.Rt-r.L,r.B-r.T)) using(var g=Graphics.FromImage(b)){ var dc=g.GetHdc(); PrintWindow(w,dc,2); g.ReleaseHdc(dc); b.Save(file); } said=n+" "+(r.Rt-r.L)+"x"+(r.B-r.T); return true; },IntPtr.Zero); }); t.Start(); t.Join(); return said; } }
'@
$w = if ($To) { $To } else { "$c\build\going-back\looks-$(Get-Date -Format HHmmss)" }; $r="$w\app"; New-Item -ItemType Directory "$r\current","$r\last\app","$w\data" | Out-Null
foreach($p in "$r\current","$r\last\app"){ Copy-Item C:\Windows\System32\where.exe "$p\VibeCast.exe" }
[IO.File]::WriteAllText("$r\current\sq.version",'<version>0.1.328</version>'); [IO.File]::WriteAllText("$r\last\app\sq.version",'<version>0.1.327</version>')
[IO.File]::WriteAllText("$r\last\state.txt","0.1.327`n0.1.328`n$w\data`n0,0,1280,720,0`n0`nwhole")
$u="$w\VibeCast.Updating-t.exe"; Copy-Item "$c\src\VibeCast.Updating\bin\Release\net48\VibeCast.Updating.exe" $u
$desk=[VibeCastDesk]::new(); $name=$desk.GetType().GetField('_name','NonPublic,Instance').GetValue($desk)
$clock=[Diagnostics.Stopwatch]::StartNew()
[void]$desk.Start($u,"shot$PID 0 0 1280 720 0 999999 `"$r`" 0.1.328 `"`" `"$w\data`" update")
$i=0; while($clock.Elapsed.TotalSeconds -lt 22){ $i++; "$([int]$clock.ElapsedMilliseconds) $([Shot]::Take($name,'VibeCast.Updating',"$w\$('{0:00}' -f $i).png"))"; Start-Sleep -Milliseconds 700 }
Get-Content "$w\data\updates.log"; "installed $(Get-Installed $r)"; $desk.Dispose(); $w
