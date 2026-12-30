Set-Location -LiteralPath $PSScriptRoot
$csc='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$params = @('/nologo','/target:winexe','/platform:x64','/unsafe','/optimize','/codepage:65001','/out:SnapOrbit.exe')
if (Test-Path SnapOrbit.ico){$params += '/win32icon:SnapOrbit.ico'}
& $csc @params SnapOrbit.cs Settings.cs Surface.cs Capture.cs Selector.cs Wheel.cs Thumbnail.cs Recorder.cs
if ($LASTEXITCODE -ne 0){throw 'Compile failed'}
