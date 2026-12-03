$proj = "C:\Users\leyen\projects\prize-hunter\goliath-2026\My project"
$unity = "C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe"
$log = "C:\Users\leyen\projects\prize-hunter\goliath-2026\upm-diag-unity.log"

Write-Host "== adapters up =="
Get-NetAdapter | Format-Table Name, InterfaceDescription, Status -AutoSize

Write-Host "== recent app crashes mentioning UnityPackageManager =="
try {
    Get-WinEvent -FilterHashtable @{LogName='Application'; Level=2} -MaxEvents 50 -ErrorAction Stop |
      Where-Object { $_.Message -match 'UnityPackageManager' } |
      Select-Object TimeCreated, Id, @{n='Msg';e={$_.Message.Substring(0,[Math]::Min(300,$_.Message.Length))}} | Format-List
} catch { Write-Host "event query failed: $($_.Exception.Message)" }

Write-Host "== launching Unity batch, watching for UPM server =="
$proc = Start-Process -FilePath $unity -ArgumentList @('-batchmode','-quit','-buildTarget','Android','-projectPath',"`"$proj`"",'-logFile',"`"$log`"") -PassThru -NoNewWindow
$seen = @{}
$sw = [Diagnostics.Stopwatch]::StartNew()
while (-not $proc.HasExited -and $sw.Elapsed.TotalSeconds -lt 120) {
    $upms = Get-CimInstance Win32Process -Filter "Name='UnityPackageManager.exe'" -ErrorAction SilentlyContinue
    foreach ($u in $upms) {
        if (-not $seen.ContainsKey($u.ProcessId)) {
            $seen[$u.ProcessId] = $true
            Write-Host ("UPM SPAWNED pid={0} at {1:F1}s" -f $u.ProcessId, $sw.Elapsed.TotalSeconds)
            Write-Host ("  cmd: " + $u.CommandLine)
        }
    }
    Start-Sleep -Milliseconds 400
}
foreach ($id in $seen.Keys) {
    $alive = Get-Process -Id $id -ErrorAction SilentlyContinue
    Write-Host ("UPM pid={0} alive at end: {1}" -f $id, [bool]$alive)
}
if ($proc.HasExited) { Write-Host ("Unity exited code=" + $proc.ExitCode) }
else { Stop-Process -Id $proc.Id -Force; Write-Host "unity killed by diag (still running at 120s)" }
Write-Host "== tail of unity log =="
if (Test-Path $log) { Get-Content $log -Tail 8 }
