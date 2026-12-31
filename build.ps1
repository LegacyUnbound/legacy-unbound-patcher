# Makes "Legacy Unbound Patcher.exe" in release\ with the compiler that comes with Windows, and runs the tests (-NoTest: not).
param([switch]$NoTest,[string]$Scratch="$env:TEMP\lu-patcher")
$ErrorActionPreference='Stop'
$d=$PSScriptRoot; $csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"; New-Item -ItemType Directory "$d\release",$Scratch -Force | Out-Null

# the icon: our own drawing, a gold ring with LU
Add-Type -AssemblyName System.Drawing
$png=foreach($n in 256,48,32,16){
  $b=New-Object Drawing.Bitmap($n,$n); $g=[Drawing.Graphics]::FromImage($b); $g.SmoothingMode='AntiAlias'; $g.TextRenderingHint='AntiAliasGridFit'
  $g.FillEllipse((New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(20,26,42))),0,0,$n-1,$n-1)
  $p=New-Object Drawing.Pen([Drawing.Color]::FromArgb(226,190,104),[Math]::Max(1.0,$n*0.06)); $g.DrawEllipse($p,$n*0.05,$n*0.05,$n*0.9,$n*0.9)
  $f=New-Object Drawing.Font('Georgia',[single]($n*0.36),[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel); $s=New-Object Drawing.StringFormat; $s.Alignment='Center'; $s.LineAlignment='Center'
  $g.DrawString('LU',$f,(New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(226,190,104))),(New-Object Drawing.RectangleF(0,($n*0.02),$n,$n)),$s)
  $m=New-Object IO.MemoryStream; $b.Save($m,[Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $b.Dispose(); ,@($n,$m.ToArray()) }
$o=New-Object IO.MemoryStream; $w=New-Object IO.BinaryWriter($o); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$png.Count); $at=6+16*$png.Count
foreach($x in $png){ $w.Write([byte]($x[0] % 256)); $w.Write([byte]($x[0] % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$x[1].Length); $w.Write([uint32]$at); $at+=$x[1].Length }
foreach($x in $png){ $w.Write([byte[]]$x[1]) }; $w.Flush(); [IO.File]::WriteAllBytes("$Scratch\lu.ico",$o.ToArray())
[IO.File]::WriteAllText("$Scratch\app.manifest",'<?xml version="1.0" encoding="utf-8"?><assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1"><trustInfo xmlns="urn:schemas-microsoft-com:asm.v2"><security><requestedPrivileges xmlns="urn:schemas-microsoft-com:asm.v3"><requestedExecutionLevel level="asInvoker" uiAccess="false"/></requestedPrivileges></security></trustInfo><application xmlns="urn:schemas-microsoft-com:asm.v3"><windowsSettings><dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true</dpiAware></windowsSettings></application></assembly>')

$refs='/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll'
& $csc /nologo /optimize+ /warn:4 /target:winexe "/win32icon:$Scratch\lu.ico" "/win32manifest:$Scratch\app.manifest" $refs "/out:$d\release\Legacy Unbound Patcher.exe" "$d\src\Core.cs" "$d\src\Extras.cs" "$d\src\Window.cs"; if($LASTEXITCODE){ throw 'the patcher did not compile' }
$e=Get-Item "$d\release\Legacy Unbound Patcher.exe"; "MADE: $($e.Length) bytes, sha256 $((Get-FileHash $e.FullName).Hash.ToLowerInvariant())"
if(-not $NoTest){
  [IO.File]::WriteAllText("$Scratch\stub.cs",'class S { static void Main() { System.IO.File.WriteAllText("started.txt", System.IO.Directory.GetCurrentDirectory()); } }'); & $csc /nologo /target:winexe "/out:$Scratch\stub.exe" "$Scratch\stub.cs"
  & $csc /nologo /warn:4 /target:exe /main:Tests $refs "/out:$Scratch\Tests.exe" "$d\test\Tests.cs" "$d\src\Core.cs" "$d\src\Extras.cs" "$d\src\Window.cs"; if($LASTEXITCODE){ throw 'the tests did not compile' }
  & "$Scratch\Tests.exe" $Scratch; exit $LASTEXITCODE }
