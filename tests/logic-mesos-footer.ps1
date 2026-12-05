param([string]$ExePath=(Join-Path (Split-Path -Parent $PSScriptRoot) '枫语幕.exe'))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
$a=Load-TestAssembly $ExePath
Add-Type -AssemblyName System.Drawing
$f=[Reflection.BindingFlags]'NonPublic,Public,Instance'
$t=$a.GetType('MapleOverlay.MesosFooterReader')
$reader=[Activator]::CreateInstance($t,$true)
Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'fixtures/mesos-footer') -Filter '*.png' | ForEach-Object {
    $b=[Drawing.Bitmap]::new($_.FullName)
    try {
        $r=$t.GetMethod('Read',$f).Invoke($reader,@($b,[double]1))
        $balance=$r.GetType().GetField('Balance',$f).GetValue($r)
        $expected=if($_.BaseName -match '^\d+$'){$_.BaseName}else{''}
        if($balance -ne $expected){throw "$($_.Name) expected [$expected], got [$balance]"}
        Write-Output "PASS $($_.Name)"
    } finally {$b.Dispose()}
}
