param([string]$ExePath=(Join-Path (Split-Path -Parent $PSScriptRoot) '枫语幕.exe'))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$a=Load-TestAssembly $ExePath
Add-Type -AssemblyName System.Drawing
$f=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
function T($n){$a.GetType("MapleOverlay.$n",$true)}
function ReadField($o,$k){$o.GetType().GetField($k,$f).GetValue($o)}
function NewItem($n){[Activator]::CreateInstance((T $n),$true)}
function SetField($o,$k,$v){$o.GetType().GetField($k,$f).SetValue($o,$v.PSObject.BaseObject)}
function Check($test,$msg){if(!$test){throw $msg}}
foreach($file in Get-ChildItem (Join-Path $PSScriptRoot 'fixtures/exp-percent') -Filter '*.png'){
 $b=[Drawing.Bitmap]::new($file.FullName)
 try{
 $h=(T GameHud).GetMethod('Find',$f).Invoke($null,@($b))
 $e=(T HudExperience).GetMethod('Read',$f).Invoke($null,@($b,$h))
 $parts=$file.BaseName.Split('-')
 Check ($null -ne $e -and (ReadField $e Level) -eq [int]$parts[1] -and (ReadField $e Percent) -eq ([decimal]$parts[2]/100) -and (ReadField $e Points) -eq -1) $file.Name
 }finally{$b.Dispose()}
}
$s=NewItem HudStatistics
$epoch=[datetime]'2026-12-01T00:00:00Z'
function Exp($sec,$lv,$pct){
 $e=NewItem HudExperience
 SetField $e Level ([int]$lv);SetField $e Percent ([decimal]$pct);SetField $e Points ([long]-1)
 (T HudStatistics).GetMethod('Observe',$f).Invoke($s,@($epoch.AddSeconds($sec),$e,''))
}
Exp 0 98 99.99
Exp 5 99 0.01
$expected=[math]::Round(4515315023*.0001)+[math]::Round(9482161548*.0001)
Check ((ReadField $s ExperienceGain) -eq $expected) 'cross-level percentage'
Exp 10 99 0.02
Check ((ReadField $s ExperienceGain) -eq ($expected+[math]::Round(9482161548*.0002)-[math]::Round(9482161548*.0001))) '99 percent delta'
(T HudStatistics).GetMethod('SetSupplyTracking',$f).Invoke($s,@($true))
$m=(T HudStatistics).GetMethod('ObserveSupplies',$f)
function Qty($sec,$slot,$quantity){
 $list=[Activator]::CreateInstance($m.GetParameters()[1].ParameterType)
 if($slot -ge 0){$v=NewItem 'HudDigits+SlotReading';SetField $v Slot ([int]$slot);SetField $v Name '柠檬';SetField $v Quantity ([int]$quantity);$list.Add($v)}
 $m.Invoke($s,@($epoch.AddSeconds($sec),$list))
}
Qty 0 0 100;Qty 1 0 100;Qty 2 0 99;Qty 3 0 98;Qty 4 0 98
Qty 5 0 210;Qty 6 0 210;Qty 7 0 20;Qty 8 0 210
Qty 9 3 22;Qty 10 3 22;Qty 11 -1 0;Qty 12 3 4;Qty 13 3 4
$r=(T HudStatistics).GetMethod('SupplyRows',$f).Invoke($s,@())
Check ($r[0].Contains('2 个') -and $r[0].Contains('/分') -and $r[0].Contains('/时')) ('Supplies: '+$r[0])
function ReadFixtureSlot([string]$file,[int]$slot){
 $bmp=[Drawing.Bitmap]::new((Join-Path $PSScriptRoot "fixtures/classic-hud/$file"))
 try{
  $hud=(T GameHud).GetMethod('Find',$f).Invoke($null,@($bmp))
  (T HudDigits).GetMethod('ReadSlots',$f).Invoke($null,@($bmp,$hud)) |
   Where-Object { (ReadField $_ Slot) -eq $slot } | Select-Object -First 1
 }finally{$bmp.Dispose()}
}
$first=ReadFixtureSlot 'inventory.png' 3
$other=ReadFixtureSlot 'hud-100.png' 0
Check ($null -ne $first -and (ReadField $first Quantity) -eq 65 -and
       [string]::IsNullOrEmpty((ReadField $first Name)) -and @(ReadField $first Icon).Count -gt 0) 'unnamed item and quantity read from actual HUD'
Check ($null -ne $other -and (ReadField $other Quantity) -eq 11 -and
       [string]::IsNullOrEmpty((ReadField $other Name)) -and @(ReadField $other Icon).Count -gt 0) 'alternate icon read from actual HUD'

$s=NewItem HudStatistics
(T HudStatistics).GetMethod('SetSupplyTracking',$f).Invoke($s,@($true))
function UnknownQty([int]$sec,[object]$original,[int]$quantity,[int]$slot,[int]$mirror=-1){
 $items=[Activator]::CreateInstance($m.GetParameters()[1].ParameterType)
 $slots=@($slot)
 if($mirror -ge 0){$slots+=5}
 foreach($slotNumber in $slots){
  $reading=NewItem 'HudDigits+SlotReading'
  SetField $reading Slot ([int]$slotNumber)
  SetField $reading Name ''
  SetField $reading Quantity ([int]$(if($slotNumber -eq 5){$mirror}else{$quantity}))
  $reading.GetType().GetField('Icon',$f).SetValue($reading,$original.GetType().GetField('Icon',$f).GetValue($original))
  $items.Add($reading)
 }
 $m.Invoke($s,@($epoch.AddSeconds($sec),$items))
}
function UnnamedRow([string]$position,[int]$used){
 $rows=@((T HudStatistics).GetMethod('SupplyRows',$f).Invoke($s,@()))
 Check (@($rows | Where-Object { $_ -match ('^'+$position+'物品\s+'+$used+' 个') }).Count -eq 1) ($rows -join ' | ')
}
UnknownQty 0 $first 65 3
UnknownQty 1 $first 65 3
UnknownQty 2 $first 62 3
UnknownQty 3 $first 62 3
UnnamedRow '上4' 3
# The lower number belongs to a different icon in the same slot.
UnknownQty 4 $other 11 3
UnknownQty 5 $other 11 3
UnnamedRow '上4' 3
UnknownQty 6 $other 10 3 10
UnknownQty 7 $other 10 3 10
UnnamedRow '上4' 4
Check (@((T HudStatistics).GetMethod('SupplyRows',$f).Invoke($s,@())).Count -eq 1) 'mirrored icon should be counted once'
UnknownQty 8 $other 8 3 10
UnknownQty 9 $other 7 3 10
UnknownQty 10 $other 7 3
UnknownQty 11 $other 7 3
UnnamedRow '上4' 4
# A visible zero count with the same icon captures the last dose.
UnknownQty 12 $other 0 3
UnknownQty 13 $other 0 3
UnnamedRow '上4' 11
Write-Output 'PASS screenshot percentages, level 98 to 99, named and unknown consumables, refill, swap, mirrors, zero and transient misread.'
