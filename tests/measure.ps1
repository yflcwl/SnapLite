param([int]$Seconds=300,[int]$MonitorId=0)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
if(!$MonitorId -and (Get-Process SnapLite -ErrorAction SilentlyContinue)){throw "SnapLite already running"}
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Probe {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(IntPtr cls,string title);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr w,uint msg,IntPtr a,IntPtr b,uint flags,uint timeout,out IntPtr result);
}
'@
$dir=New-Item -ItemType Directory -Path ("build/perf-"+[DateTime]::Now.ToString("yyyyMMddHHmmss"))
$timer=[Diagnostics.Stopwatch]::StartNew()
if($MonitorId){
    $process=Get-Process -Id $MonitorId
    if($process.ProcessName -ne 'SnapLite'){throw 'Expected SnapLite'}
    $startup=$null
}else{
Copy-Item dist/SnapLite/SnapLite.exe,dist/SnapLite/zxing.dll -Destination $dir
Set-Content -LiteralPath "$dir/config.ini" -Value @("tips=0","history=0","key.snip=0","key.paste=0","key.toggle=0","key.ocr=0","key.top=0","key.history=0") -Encoding ascii
$app="$dir/SnapLite.exe"
$options=[Diagnostics.ProcessStartInfo]::new($app)
$options.UseShellExecute=$false
$options.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
$timer.Restart()
$process=[Diagnostics.Process]::Start($options)
}
try{
    if(!$MonitorId){
    do{
        Start-Sleep -Milliseconds 8
        $hwnd=[Probe]::FindWindow([IntPtr]::Zero,'SnapLite.MessageWindow')
        if($process.HasExited -or $timer.ElapsedMilliseconds -gt 5000){throw 'Startup failed'}
    }until($hwnd -ne 0)
    $process.WaitForInputIdle(5000) | Out-Null
    $r=[IntPtr]::Zero
    if([Probe]::SendMessageTimeout($hwnd,0,[IntPtr]::Zero,[IntPtr]::Zero,2,5000,[ref]$r) -eq 0){throw 'Window not responding'}
    $startup=$timer.ElapsedMilliseconds
    Write-Output "Ready in $startup ms"
    }
    Start-Sleep -Seconds 3
    $timer.Restart()
    $rows=do{
        $data=Get-CimInstance Win32_PerfRawData_PerfProc_Process -Filter "IDProcess=$($process.Id) OR Name='Snipaste'"
        foreach($entry in $data){
            [pscustomobject]@{App=$entry.Name;Seconds=$timer.Elapsed.TotalSeconds;PrivateWS=$entry.WorkingSetPrivate/1MB;WS=$entry.WorkingSet/1MB;Commit=$entry.PrivateBytes/1MB;CPU=$entry.PercentProcessorTime;Handles=$entry.HandleCount}
        }
        if($timer.Elapsed.TotalSeconds -ge ($Seconds+2)){break}
        Start-Sleep -Milliseconds 4500
    }while(!$process.HasExited)
    $rows | Export-Csv "$dir/samples.csv" -NoTypeInformation
    $rows | Group-Object App | ForEach-Object {
        $last=$_.Group[-1];$first=$_.Group[0]
        $ws=$_.Group | Measure-Object PrivateWS -Minimum -Average -Maximum
        [pscustomobject]@{App=$_.Name;StartupMs=$(if($_.Name -eq 'SnapLite'){$startup});Samples=$_.Count;DurationSec=$last.Seconds-$first.Seconds;AveragePrivateWS=$ws.Average;MinMiB=$ws.Minimum;MaxMiB=$ws.Maximum;AverageWS=($_.Group | Measure-Object WS -Average).Average;AverageCPU=100*($last.CPU-$first.CPU)/10000000/($last.Seconds-$first.Seconds)/[Environment]::ProcessorCount}
    } | ConvertTo-Json | Tee-Object -FilePath "$dir/result.json"
}finally{
    if(!$MonitorId -and !$process.HasExited){
        Start-Process -FilePath $app -ArgumentList quit -WindowStyle Hidden -Wait
        if(!$process.WaitForExit(5000)){throw "SnapLite did not exit"}
    }
}
