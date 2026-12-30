#Requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Launcher,
      [Parameter(Mandatory=$true)][string]$Engine,
      [Parameter(Mandatory=$true)][string]$Fixture)
$ErrorActionPreference = 'Stop'
$Out = "$Fixture.stdout.txt"
$Err = "$Fixture.stderr.txt"
# A Windows GUI-subsystem EXE needs an explicit wait and redirected streams.
$Process = Start-Process -FilePath $Launcher -PassThru -Wait `
    -ArgumentList "--smoke-game `"$Engine`" `"$Fixture`"" `
    -RedirectStandardOutput $Out -RedirectStandardError $Err
Get-Content -LiteralPath $Out,$Err
if ($Process.ExitCode -ne 0) { throw "Lite smoke failed with exit code $($Process.ExitCode)." }
if (!(Select-String -LiteralPath $Out -Pattern 'Rust OpenGL gameplay PASS:' -SimpleMatch -Quiet)) {
    throw 'Lite smoke exited without a completion record.'
}
