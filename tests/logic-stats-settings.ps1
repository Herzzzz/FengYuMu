param([string]$ExePath=(Join-Path (Split-Path -Parent $PSScriptRoot) '枫语幕.exe'), [string]$Preview)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
. (Join-Path $PSScriptRoot 'Load-TestAssembly.ps1')
[Windows.Forms.Application]::EnableVisualStyles()
$a=Load-TestAssembly $ExePath
$f=[Reflection.BindingFlags]'Public,NonPublic,Instance'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class SettingsNative {
    [DllImport("user32.dll")]
    public static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
}
"@
function NewLocal([string]$type){
    [Activator]::CreateInstance($a.GetType('MapleOverlay.'+$type),$true)
}
function AssertLayout($form){
    $rows=$form.Controls[0]
    $size=$rows.GetControlFromPosition(1,0)
    $opacity=$rows.GetControlFromPosition(1,1)
    $label=$rows.GetControlFromPosition(0,1)
    $number=$rows.GetControlFromPosition(2,1)
    if(!$opacity.Visible -or $opacity.Bottom -gt $rows.Height -or $opacity.Height -lt 30 -or
       $size.Bottom -gt $opacity.Top -or $size.Bounds.IntersectsWith($opacity.Bounds) -or
       $label.PreferredWidth -gt $label.Width -or $opacity.Bounds.IntersectsWith($number.Bounds)){
        throw "Invalid opacity layout: $($rows.ClientSize), $($opacity.Bounds), $($label.Bounds)"
    }
}
function AssertOpacity($card,[double]$expected){
    [uint32]$key=0
    [byte]$alpha=0
    [uint32]$flags=0
    if($expected -eq 1 -and $card.Opacity -eq 1 -and
       ![SettingsNative]::GetLayeredWindowAttributes($card.Handle,[ref]$key,[ref]$alpha,[ref]$flags)){return}
    if([Math]::Abs($card.Opacity-$expected) -gt .001 -or
       ![SettingsNative]::GetLayeredWindowAttributes($card.Handle,[ref]$key,[ref]$alpha,[ref]$flags) -or
       [Math]::Abs([int]$alpha-255*$expected) -gt 1){
        throw "Opacity should be $expected (WinForms $($card.Opacity), Windows alpha $alpha)"
    }
}
$handle=NewLocal StatsHandleWindow
$card=NewLocal StatisticsWindow
try{
    $handle.Location=[Drawing.Point]::new(70,120)
    $card.Bounds=[Drawing.Rectangle]::new(440,95,250,188)
    $handle.GetType().GetField('Card',$f).SetValue($handle,$card)
    $card.Show()
    $handle.Show()
    $opener=$handle.GetType().GetMethod('ShowSettings',$f)
    $opener.Invoke($handle,@())
    $form=$handle.GetType().GetField('settings',$f).GetValue($handle)
    [Windows.Forms.Application]::DoEvents()
    AssertLayout $form
    $rows=$form.Controls[0]
    $opacity=$rows.GetControlFromPosition(1,1)
    $number=$rows.GetControlFromPosition(2,1)
    AssertOpacity $card .60
    if($opacity.Value -ne 60 -or $number.Value -ne 60){throw 'Initial percent is not synchronized'}
    [void]$opacity.Focus()
    # Normal native keyboard event (VK_LEFT) goes through the same TrackBar scroll path.
    [void][SettingsNative]::SendMessage($opacity.Handle,0x100,[IntPtr]37,[IntPtr]1)
    [void][SettingsNative]::SendMessage($opacity.Handle,0x101,[IntPtr]37,[IntPtr]1)
    if($opacity.Value -ne 59 -or $number.Value -ne 59){throw 'Slider did not respond to keyboard input'}
    AssertOpacity $card .59
    $railPoint=[IntPtr]::new((($opacity.Height/3 -as [int]) -shl 16) -bor ($opacity.Width-20))
    [void][SettingsNative]::SendMessage($opacity.Handle,0x201,[IntPtr]1,$railPoint)
    [void][SettingsNative]::SendMessage($opacity.Handle,0x202,[IntPtr]0,$railPoint)
    if($opacity.Value -le 59 -or $number.Value -ne $opacity.Value){throw "Slider did not respond to a rail click"}
    AssertOpacity $card ($opacity.Value/100)
    foreach($percent in 20,75,100,60){
        $number.Value=$percent
        if($opacity.Value -ne $percent){throw 'Numeric input did not update slider'}
        AssertOpacity $card ($percent/100)
    }
    if($Preview){
        $bitmap=[Drawing.Bitmap]::new($form.Width,$form.Height)
        try{
            $form.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,$form.Width,$form.Height))
            $bitmap.Save($Preview)
        }finally{$bitmap.Dispose()}
    }
    foreach($factor in 1.25,1.2,(4/3)){
        $form.Scale([Drawing.SizeF]::new($factor,$factor))
        [Windows.Forms.Application]::DoEvents()
        AssertLayout $form
    }
    $number.Value=67
    $form.Close()
    $opener.Invoke($handle,@())
    [Windows.Forms.Application]::DoEvents()
    $form=$handle.GetType().GetField('settings',$f).GetValue($handle)
    if($form.Controls[0].GetControlFromPosition(1,1).Value -ne 67){throw 'Reopen lost opacity'}
    $form.Close()
    'PASS settings rendered, row scaling 125%/150%/200%, slider keyboard, numerical input, Win32 opacity, and reopening'
}finally{$handle.Dispose();$card.Dispose()}

