$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Exe = Join-Path $Root "DeathHandLite.exe"
if (!(Test-Path $Exe)) {
  & (Join-Path $Root "build_local.ps1")
}
Start-Process -FilePath $Exe
