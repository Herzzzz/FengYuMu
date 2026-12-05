param([string]$ExePath=(Join-Path (Split-Path -Parent $PSScriptRoot) '枫语幕.exe'))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$assembly=Load-TestAssembly $ExePath
Add-Type -AssemblyName System.Drawing
$flags=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
function TypeOf($name) { $assembly.GetType("MapleOverlay.$name",$true) }
function Call($name,$method,[object[]]$values) {
    (TypeOf $name).GetMethod($method,$flags).Invoke($null,$values)
}
function Field($obj,$name) { $obj.GetType().GetField($name,$flags).GetValue($obj) }
function Check($ok,$message) {
    if (-not $ok) { throw $message }
    $script:checks++
}
$checks=0
$reader=[Activator]::CreateInstance((TypeOf MesosFooterReader),$true)
$fixture=Join-Path $PSScriptRoot 'fixtures/classic-hud'
$counts=@{'hud-100'=13;'hud-141'=14;'hud-156'=17;'hud-188'=16}
foreach($image in Get-ChildItem -LiteralPath $fixture -Filter '*.png' | Sort-Object Name) {
    $frame=[Drawing.Bitmap]::new($image.FullName)
    try {
        $hud=Call GameHud Find @($frame)
        $bars=Call GameStatusReader MeasureHud @($frame,$hud)
        $layout=$reader.GetType().GetMethod('Read',$flags).Invoke($reader,@($frame,(Field $hud Scale)))
        $slots=Call HudDigits QuickSlots @($frame,$hud)
        $badges=(TypeOf HudDigits).GetMethod('Buffs',$flags).Invoke($null,@($frame,$hud))
        $open=-not $counts.ContainsKey($image.BaseName)
        $hp=if($open){1041/1262.0}else{514/524.0}
        $exp=if($open){0.6004}else{0.5706}
        foreach($bar in @(@('Hp',$hp),@('Mp',1.0),@('Exp',$exp))) {
            $prefix=$bar[0]
            Check ((Field $bars ("${prefix}Valid")) -and [math]::Abs((Field $bars ("${prefix}Fill"))-$bar[1]) -le .02) "$($image.Name) $prefix outside 2 percentage points"
        }
        Check ((Field $layout Found) -eq $open) "$($image.Name) inventory"
        if($open) {
            Check ((Field $layout Balance) -eq '1193373') "$($image.Name) mesos"
            Check ($slots -eq '上1红药 0 · 上4 65 · 下2 0 · 下3柠檬 392 · 下4 0') "$($image.Name) slots $slots"
            $digits=@($badges | ForEach-Object { "$(Field $_ Slot)=$(Field $_ Value)" }) -join ','
            Check ($digits -eq '1=8,2=1,3=1') "$($image.Name) buff badges $digits"
        } else {
            $expected="上1 11 · 上2红药 2 · 上3橙药 0 · 上4 0 · 下1柠檬 $($counts[$image.BaseName]) · 下2蓝药 0 · 下3 0 · 下4 0"
            Check ($slots -eq $expected) "$($image.Name) quickslots: $slots"
            Check ($badges.Count -eq 0) "$($image.Name) unexpected buff"
        }
        Write-Output ("PASS {0} {1}x{2} UI {3:N3}x" -f $image.BaseName,$frame.Width,$frame.Height,(Field $hud Scale))
    } finally { $frame.Dispose() }
}
$frame=[Drawing.Bitmap]::new((Join-Path $fixture 'inventory.png'))
try {
    $g=[Drawing.Graphics]::FromImage($frame)
    # A neutral interior with the rim intact means a genuine empty bar.
    $g.FillRectangle([Drawing.Brushes]::Gray,781,1096,105,8)
    $bars=Call GameStatusReader Read @($frame)
    Check ((Field $bars HpValid) -and (Field $bars HpFill) -eq 0) 'valid empty HP'
    $g.FillRectangle([Drawing.Brushes]::Gray,770,1080,118,30)
    $bars=Call GameStatusReader Read @($frame)
    Check (-not (Field $bars HpValid)) 'occluded HP must be unknown'
    $g.Clear([Drawing.Color]::Black)
    $bars=Call GameStatusReader Read @($frame)
    Check (-not $bars.GetType().GetProperty('Any',$flags).GetValue($bars,$null)) 'black frame'
    Check (-not (Field ($reader.GetType().GetMethod('Read',$flags).Invoke($reader,@($frame,[double]1))) Found)) 'stale inventory'
} finally {if($g){$g.Dispose()};$frame.Dispose()}
foreach($case in @(@('Time remaining: 2 min 8 sec',128),@('剩余时间：01:05',65),@('8',-1),@('Remaining time: 1:99',-1))) {
    Check ((Call BuffTimerReader ReadSeconds @($case[0])) -eq $case[1]) "duration $($case[0])"
}
foreach($v in @(@('0','0'),@('19','19'),@('1,193,373','1193373'),@('1,19,873',''))) {
    Check ((Call UiNumberReader ParseAmount @($v[0])) -eq $v[1]) "mesos format $($v[0])"
}
foreach($pair in @(@('v5.0-beta10','v5.0-beta4'),@('v5.0','v5.0-beta4'),@('v5.0-beta4','v5.0-beta2'))) {
    Check ((Call ApplicationUpdater CompareTags $pair) -gt 0) "release order $pair"
}
Write-Output "Classic HUD: $checks checks passed."
