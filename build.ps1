param([switch]$Test,[switch]$Core,[switch]$Package)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$folder=if($Test -or $Core){"build/tests"}else{"dist/SnapLite"}
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$flags=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/utf8output','/unsafe','/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Xml.dll','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll')
if($Core){
    $files=@('tests/CoreTests.cs','src/Storage.cs','src/WebP.cs','src/Hotkeys.cs','src/Window/NativeMethods.cs','src/Window/MessageWindow.cs')
}else{
    $sdk=Get-ChildItem -Path 'C:\Program Files (x86)\Windows Kits\10\UnionMetadata\10.*\Windows.winmd' | Sort-Object FullName -Descending | Select-Object -First 1
    if(!$sdk){throw 'Install the Windows 11 SDK first.'}
    $flags+='/resource:src\Recognition\PaddleWorker.py,SnapLite.PaddleWorker.py'
    $flags+=@("/r:$($sdk.FullName)",'/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Collections.dll','/r:vendor\recognition\zxing.dll')
    $wpf=Join-Path (Split-Path $compiler) WPF
    $flags+=@("/r:$wpf\UIAutomationClient.dll","/r:$wpf\UIAutomationTypes.dll","/r:$wpf\WindowsBase.dll")
    Copy-Item -Path 'vendor/recognition/*' -Destination $folder -Include '*.dll','*.txt'
    $files=@(Get-ChildItem -Recurse -File -Path src -Filter '*.cs' | ForEach-Object FullName)
}
if($Test -or $Core){
    $out="$folder/Test.exe"
    if($Test){$files+=@(Get-ChildItem tests -Filter '*.cs' | ForEach-Object FullName)}
    $flags+=@('/target:exe','/main:SnapLite.CoreTests','/win32icon:src\SnapLite.ico')
    if($Core){$flags+='/define:CORE'}
}else{
    $out="$folder/SnapLite.exe"
    $flags+=@('/target:winexe','/main:SnapLite.Program','/win32icon:src\SnapLite.ico')
}
$files=@($files | ForEach-Object { (Resolve-Path -LiteralPath $_).Path })
& $compiler @flags "/out:$PSScriptRoot\$($out.Replace('/','\'))" @files
if($LASTEXITCODE){throw 'Compilation failed'}
if($Test -or $Core){
    & $out
    if($LASTEXITCODE){throw 'Tests failed'}
}else{
    Write-Output (Resolve-Path -LiteralPath $out)
    if($Package){
        $payload=Get-ChildItem $folder -File | Where-Object Name -in 'SnapLite.exe','zxing.dll','ZXing.LICENSE.txt','ZXing.NOTICE.txt'
        Compress-Archive -LiteralPath ($payload.FullName + @("$PSScriptRoot\README.md")) -DestinationPath 'dist/SnapLite-win-x64.zip' -Force
    }
}
