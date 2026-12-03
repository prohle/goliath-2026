$args = @(
  '-batchmode','-quit','-buildTarget','Android',
  '-projectPath','"C:\Users\leyen\projects\prize-hunter\goliath-2026\My project"',
  '-logFile','"C:\Users\leyen\projects\prize-hunter\goliath-2026\goliath-compile.log"'
)
$p = Start-Process -FilePath 'C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe' -ArgumentList $args -Wait -PassThru -NoNewWindow
Write-Host "Unity exited $($p.ExitCode)"
