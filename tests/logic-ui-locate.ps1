param(
 [string]$ExePath,
 [string]$FramePath,
 [string]$TemplatePath
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$assembly = Load-TestAssembly $ExePath
$flags = [System.Reflection.BindingFlags]'NonPublic,Static'
$fieldFlags = [System.Reflection.BindingFlags]'NonPublic,Instance'

$type = $assembly.GetType('MapleOverlay.UiLocator', $true)
$find = $type.GetMethod('Find', $flags)

Add-Type -AssemblyName System.Drawing
$frameBmp = [System.Drawing.Bitmap]::FromFile($FramePath)
$templateBmp = [System.Drawing.Bitmap]::FromFile($TemplatePath)
try {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $match = $find.Invoke($null, @($frameBmp, $templateBmp, 18))
  $sw.Stop()
  $bounds = $match.GetType().GetField('Bounds', $fieldFlags).GetValue($match)
  $found = $match.GetType().GetField('Found', $fieldFlags).GetValue($match)
  $score = $match.GetType().GetField('Score', $fieldFlags).GetValue($match)
  Write-Host ("found={0} score={1} at {2},{3} size={4}x{5} ({6}ms)" -f $found, $score, $bounds.X, $bounds.Y, $bounds.Width, $bounds.Height, $sw.ElapsedMilliseconds)
  if(-not $found){ throw '模板没有在截图里找到' }
  if([Math]::Abs($bounds.X - 790) -gt 6 -or [Math]::Abs($bounds.Y - 395) -gt 6){
    throw ("定位偏差过大: {0},{1}（期望约 790,395）" -f $bounds.X, $bounds.Y)
  }
  Write-Output ("UI locate: title bar found at {0},{1}, score {2}" -f $bounds.X, $bounds.Y, $score)
}
finally { $frameBmp.Dispose(); $templateBmp.Dispose() }
