param([string]$ExePath=(Join-Path (Split-Path -Parent $PSScriptRoot) '枫语幕.exe'))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$a=Load-TestAssembly $ExePath
$f=[Reflection.BindingFlags]'NonPublic,Public,Instance'
$fixture='[Console]::WriteLine("READY"); while($null -ne ($line=[Console]::ReadLine())){if($line -eq "hang"){Start-Sleep -Seconds 20};[Console]::WriteLine("OK")}'
$cmd=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($fixture))
$info=New-Object Diagnostics.ProcessStartInfo
$info.FileName=(Get-Process -Id $PID).Path
$info.Arguments="-NoProfile -EncodedCommand $cmd"
$info.CreateNoWindow=$true
$info.UseShellExecute=$false
$info.RedirectStandardInput=$true
$info.RedirectStandardOutput=$true
$type=$a.GetType('MapleOverlay.CaptureProcessSession',$true)
$s=$type.GetConstructors($f)[0].Invoke(@($info.PSObject.BaseObject,4000,250))
$send=$type.GetMethod('SendAsync',$f)
function Request($cmd){$send.Invoke($s,@($cmd,[Threading.CancellationToken]::None)).GetAwaiter().GetResult()}
try{
 $null=Request 'ready'
 $timedOut=$false
 try{$null=Request 'hang'}catch{$timedOut=$_.Exception.GetBaseException() -is [TimeoutException]}
 if(!$timedOut){throw 'did not exercise capture timeout'}
 $clock=[Diagnostics.Stopwatch]::StartNew()
 $retried=$false
 do{
  Start-Sleep -Milliseconds 300
  try{$ok=Request 'retry'}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw};$retried=$true;continue}
  if($ok -eq 'OK'){break}
 }while($clock.Elapsed.TotalSeconds -lt 7)
 if(!$retried -or $ok -ne 'OK'){throw 'Frequent polling prevented capture recovery'}
 $stats=[Activator]::CreateInstance($a.GetType('MapleOverlay.HudStatistics'),$true)
 function Act($name){$stats.GetType().GetMethod($name,$f).Invoke($stats,@())}
 Act Start
 Start-Sleep -Milliseconds 1100
 Act Pause
 $paused=Act get_Duration
 Start-Sleep -Milliseconds 1100
 if($paused -eq '00:00:00' -or (Act get_Duration) -ne $paused){throw 'No-frame or paused clock failed'}
 Act Resume
 Start-Sleep -Milliseconds 1100
 Act Stop
 if((Act get_Duration) -eq $paused){throw 'Resume clock failed'}
 'PASS capture timeout, repeated cooldown requests, automatic recovery, clock without frames, pause, resume'
}finally{$s.Dispose()}
