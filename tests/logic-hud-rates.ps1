param([string]$ExePath=(Join-Path (Split-Path -Parent $PSScriptRoot) '枫语幕.exe'))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$a=Load-TestAssembly $ExePath
Add-Type -AssemblyName System.Drawing
$f=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
function TypeOf($s){ $a.GetType("MapleOverlay.$s",$true) }
function Field($o,$n){ $o.GetType().GetField($n,$f).GetValue($o) }
function Put($o,$n,$v){ $o.GetType().GetField($n,$f).SetValue($o,$v.PSObject.BaseObject) }
function Check($ok,$message){ if(!$ok){throw $message};$script:checks++ }
$checks=0
foreach($file in Get-ChildItem (Join-Path $PSScriptRoot 'fixtures/classic-hud') -Filter *.png){
    $b=[Drawing.Bitmap]::new($file.FullName)
    try {
        $hud=(TypeOf GameHud).GetMethod('Find',$f).Invoke($null,@($b))
        $exp=(TypeOf HudExperience).GetMethod('Read',$f).Invoke($null,@($b,$hud))
        $low=$file.Name.StartsWith('hud-')
        $points=if($low){11536}else{653004}
        $level=if($low){20}else{58}
        Check ((Field $exp Points) -eq $points -and (Field $exp Level) -eq $level) "$($file.Name) EXP or level"
    } finally{$b.Dispose()}
}
$s=[Activator]::CreateInstance((TypeOf HudStatistics),$true)
$et=TypeOf HudExperience
$t=[datetime]'2026-12-04T12:00:00Z'
function Sample([int]$second,[long]$points,[decimal]$percent,[string]$balance){
    $x=[Activator]::CreateInstance($et,$true)
    Put $x Points $points;Put $x Percent $percent
    $level=$et.GetMethod('ResolveLevel',$f).Invoke($null,@($points,$percent))
    Put $x Level ([int]$level)
    $s.GetType().GetMethod('Observe',$f).Invoke($s,@($t.AddSeconds($second),$x,$balance))
}
function Action($name){$s.GetType().GetMethod($name,$f).Invoke($s,@())}
Sample 0 653004 60.04 '1000000'
Sample 5 653907 60.13 ''
Check ((Action Summary).Contains('1,000,000')) 'mesos row missing when bag closed'
Check ((Action Summary).Contains('净金币')) 'net mesos column missing'
Sample 10 654810 60.21 '1001000'
$text=Action Summary
# beta8: only hourly rates, amounts in 万, and no potion line.
foreach($v in '65.0万/时','36.0万/时','近期','1.1万/分','净金币 +1,000'){
    Check ($text.Contains($v)) "absent $v in $text"
}
Check ($text.Contains('6,000/分')) 'money per minute'
Check (-not $text.Contains('消耗')) "potion line still shown: $text"
Action TogglePause
Sample 11 670000 61.61 '1100000'
Check ((Field $s ExperienceGain) -eq 1806) 'paused session changed'
Action TogglePause
Sample 20 680000 62.53 '1200000'
Check ((Field $s ExperienceGain) -eq 1806 -and (Field $s NetMesos) -eq 1000) 'resume counted changes while paused'
Action Toggle;Action Toggle
Sample 21 1087000 99.95 ''
Sample 25 11471 1.00 ''
Check ((Field $s ExperienceGain) -eq 12007) 'level-up delta not based on the table'
Action Toggle;Action Toggle
Sample 30 653004 60.04 ''
Sample 35 -1 60.13 ''
Check ((Action Summary).Contains('约')) 'percentage estimate missing'
Sample 40 653907 60.13 ''
Check ((Field $s ExperienceGain) -eq 903) 'percentage preview counted twice'
Action Start
Sample 50 653004 60.04 '1050232'
Check ((Action Summary).Contains('余额 1,050,232') -and (Action Summary).Contains('金币 —/时')) 'first balance should be shown without an invented rate'
Sample 55 653004 60.04 ''
Sample 60 653004 60.04 '1050928'
Check ((Field $s NetMesos) -eq 696 -and (Field $s MoneySeconds) -eq 10) 'bag reopen did not settle'
Sample 65 653004 60.04 '1050800'
Check ((Field $s NetMesos) -eq 568) 'spending should reduce the net'
Action Stop
Check ((Action Summary).Contains('1,050,800')) 'stop should preserve final balance'
function ReadRate([string]$name,[int]$unit){
    $s.GetType().GetMethod($name,$f).Invoke($s,@($unit))
}
$observe=$s.GetType().GetMethod('Observe',$f)
function Farm([int]$second,[long]$experience,[string]$wallet=''){
    $e=[Activator]::CreateInstance($et,$true)
    Put $e Points $experience
    Put $e Percent 60.0d
    Put $e Level 58
    $observe.Invoke($s,@($t.AddSeconds($second),$e,$wallet))
}

Action Start
Check ((ReadRate ExpLiveRate 3600) -eq '—') 'real-time EXP waits for data'
Check ((ReadRate MoneyLiveRate 3600) -eq '—') 'real-time money waits for data'
for($second=0;$second -le 30;$second+=5){Farm $second (650000+$second*100) (100000+$second*10)}
Check ((ReadRate ExpLiveRate 3600) -eq '36.0万') 'steady real-time EXP'
Check ((ReadRate MoneyLiveRate 60) -eq '600') 'steady real-time money'
for($second=35;$second -le 270;$second+=5){Farm $second 653000}
Check ((ReadRate ExpLiveRate 3600) -eq '0') 'idle should age out earlier kills'
Check ((ReadRate MoneyLiveRate 3600) -eq '—') 'closed bag must not be read as zero income'
# First opening of the bag after several minutes only settles the session total.
Farm 275 653500 102350
Check ((ReadRate MoneyLiveRate 3600) -eq '—') 'long gap money delta leaked into the recent window'
for($second=280;$second -le 300;$second+=5){
    Farm $second (653000+($second-270)*100) (102350+($second-275)*10)
}
Check ((ReadRate ExpLiveRate 3600) -eq '36.0万') 'real-time EXP did not recover after 30 seconds'
Check ((ReadRate ExpLiveRate 60) -eq '6,000') 'real-time per-minute EXP'
Check ((ReadRate ExpRate 3600) -eq '7.2万') 'session EXP average dropped by idle time'
Check ((ReadRate MoneyLiveRate 60) -eq '600') 'recent gold rate recovered from short bag reads'
Check ((ReadRate MoneyRate 60) -eq '520') 'long-interval gold still belongs to the average'
Action Pause
Farm 600 800000 705000
Check ((ReadRate ExpLiveRate 3600) -eq '36.0万') 'paused rate should freeze'
Action Resume
Farm 610 800000 705000
Check ((ReadRate ExpLiveRate 3600) -eq '—') 'resume must start a new real-time window'
Check ((ReadRate MoneyLiveRate 3600) -eq '—') 'resume carried over gold samples'
Check ((ReadRate ExpRate 3600) -eq '7.2万') 'resume erased session average'
Write-Output "HUD session rates: $checks checks passed."
