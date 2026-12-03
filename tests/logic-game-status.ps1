param(
 [string]$ExePath
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$assembly = Load-TestAssembly $ExePath
$flags = [System.Reflection.BindingFlags]'NonPublic,Static'
$fieldFlags = [System.Reflection.BindingFlags]'NonPublic,Instance'

$type = $assembly.GetType('MapleOverlay.GameStatusReader', $true)
$read = $type.GetMethod('Read', $flags)

$fixture = 'C:\Users\49480\Pictures\枫语幕实测截图\分辨率采样\QQ20261009-132837.png'
if(-not (Test-Path -LiteralPath $fixture)){ throw "缺少参考截图: $fixture" }

Add-Type -AssemblyName System.Drawing
$bmp = [System.Drawing.Bitmap]::FromFile($fixture)
try {
  $snapshot = $read.Invoke($null, @($bmp))
  $hp = $snapshot.GetType().GetField('HpFill', $fieldFlags).GetValue($snapshot)
  $mp = $snapshot.GetType().GetField('MpFill', $fieldFlags).GetValue($snapshot)
  $exp = $snapshot.GetType().GetField('ExpFill', $fieldFlags).GetValue($snapshot)
  $hpValid = $snapshot.GetType().GetField('HpValid', $fieldFlags).GetValue($snapshot)
  $mpValid = $snapshot.GetType().GetField('MpValid', $fieldFlags).GetValue($snapshot)
  $expValid = $snapshot.GetType().GetField('ExpValid', $fieldFlags).GetValue($snapshot)

  Write-Host ("HP={0:P1} valid={1}" -f $hp, $hpValid)
  Write-Host ("MP={0:P1} valid={1}" -f $mp, $mpValid)
  Write-Host ("EXP={0:P1} valid={1}" -f $exp, $expValid)

  $checks = 0
  if(-not $hpValid){ throw 'HP 条被判无效，参考截图的 HP 条应能读到' }
  $checks++
  if(-not $mpValid){ throw 'MP 条被判无效' }
  $checks++
  if(-not $expValid){ throw 'EXP 条被判无效' }
  $checks++
  if($hp -lt 0.70){ throw ("HP 填充比例过低: {0:P1}（截图显示 HP 514/524）" -f $hp) }
  $checks++
  if($mp -lt 0.70){ throw ("MP 填充比例过低: {0:P1}" -f $mp) }
  $checks++
  if($exp -lt 0.30 -or $exp -gt 0.85){ throw ("EXP 填充比例超出截图区间: {0:P1}（截图显示 57.06%）" -f $exp) }
  $checks++
  Write-Output ("Game status bars: $checks checks passed; HP={0:P1} MP={1:P1} EXP={2:P1}" -f $hp, $mp, $exp)
}
finally { $bmp.Dispose() }
