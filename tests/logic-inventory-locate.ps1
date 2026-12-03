param(
 [string]$ExePath,
 [string]$FramePath
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$assembly = Load-TestAssembly $ExePath
$flags = [System.Reflection.BindingFlags]'NonPublic,Static'
$fieldFlags = [System.Reflection.BindingFlags]'NonPublic,Instance'

$type = $assembly.GetType('MapleOverlay.InventoryReader', $true)
$reset = $type.GetMethod('Reset', $flags)
$locate = $type.GetMethod('Locate', $flags)

[string]$appRoot = Split-Path -Parent $ExePath
$reset.Invoke($null, @($appRoot)) | Out-Null

Add-Type -AssemblyName System.Drawing
$bmp = [System.Drawing.Bitmap]::FromFile($FramePath)
try {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $layout = $locate.Invoke($null, @($bmp))
  $sw.Stop()
  $found = $layout.GetType().GetField('WindowFound', $fieldFlags).GetValue($layout)
  $win = $layout.GetType().GetField('Window', $fieldFlags).GetValue($layout)
  $mesos = $layout.GetType().GetField('MesosStrip', $fieldFlags).GetValue($layout)
  Write-Host ("windowFound={0} window={1},{2} {3}x{4} mesos={5},{6} {7}x{8} ({9}ms)" -f `
    $found, $win.X, $win.Y, $win.Width, $win.Height, `
    $mesos.X, $mesos.Y, $mesos.Width, $mesos.Height, $sw.ElapsedMilliseconds)
  if(-not $found){ throw '背包窗口没有定位到' }
  if([Math]::Abs($win.X - 790) -gt 8 -or [Math]::Abs($win.Y - 389) -gt 10){
    throw ("窗口偏差过大: {0},{1}" -f $win.X, $win.Y)
  }
  if([Math]::Abs($mesos.Y - 660) -gt 14){
    throw ("金币行位置偏差过大: y={0}（期望约 660）" -f $mesos.Y)
  }
  Write-Output ("Inventory locate: window {0},{1}, mesos strip y={2}" -f $win.X, $win.Y, $mesos.Y)
}
finally { $bmp.Dispose() }
