$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
python -X utf8 speech_assets.py
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:Aris25.ico /out:work/ArisStage.exe Host.cs /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:work\Band.png,Band.png work\Lines.g.cs Speech.cs SpeechPaint.cs SpeechVerify.cs Library.cs Layer.cs ScaleBlit.cs Pet.cs HeadPat.cs HeadPatVerify.cs Quiet.cs QuietVerify.cs LookVerify.cs DozeVerify.cs Activities.cs ActivityVerify.cs Settings.cs Verify.cs Live.cs Pacer.cs Duty.cs DutyLibrary.cs DutySettings.cs DutyVerify.cs RestVerify.cs Jog.cs JogVerify.cs Edge.cs EdgeVerify.cs ScaleVerify.cs
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
