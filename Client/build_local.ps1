param([string]$TestOutputDirectory)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $Csc)) {
  $Csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (!(Test-Path $Csc)) {
  throw "Could not find the built-in Windows C# compiler."
}

$GameExe = Join-Path $Root "DeathHandLite.exe"
$TestExe = Join-Path $Root "DeathHandLiteTest.exe"
$EngineExe = Join-Path $Root "DeathHandLiteEngine.exe"
$IconPath = Join-Path $Root "assets\dead_signal.ico"
$IconArgs = @()
if (Test-Path $IconPath) {
  $IconArgs += "/win32icon:$IconPath"
}
$History = Join-Path (Split-Path $Root -Parent) 'PATCH_NOTES.md'
$LatestWindows = Select-String -LiteralPath $History -Pattern '^# Windows Lite ' | Select-Object -First 1
if (!$LatestWindows -or !$LatestWindows.Line.Contains((Get-Content -LiteralPath (Join-Path $Root 'buildnumber.txt') -Raw).Trim())) {
  throw 'Add the current Windows build to PATCH_NOTES.md before packaging.'
}
$Sources = @(
  Get-ChildItem -LiteralPath $Root -Filter "*.cs" -File
  Get-ChildItem -LiteralPath (Join-Path $Root 'Renderer') -Filter "*.cs" -File -Recurse
) |
  Sort-Object FullName |
  ForEach-Object { $_.FullName }

# Response files avoid the Windows process command-line limit as source modules grow.
function Build-ClientExecutable([string]$Target, [string]$Output) {
  $Response = [IO.Path]::GetTempFileName()
  try {
    $Arguments = @('/nologo', '/optimize+', '/debug:pdbonly', "/target:$Target", '/platform:x64',
      ('/out:"' + $Output + '"'),
      ('/resource:"' + $History + '",Lite.PatchNotes'),
      '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
      '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll', '/r:System.Security.dll')
    foreach ($IconArg in $IconArgs) {
      $Arguments += ('/win32icon:"' + $IconPath + '"')
    }
    $Arguments += @($Sources | ForEach-Object { '"' + $_ + '"' })
    [IO.File]::WriteAllLines($Response, [string[]]$Arguments, (New-Object Text.UTF8Encoding($false)))
    & $Csc ("@" + $Response)
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile $Output." }
  } finally {
    Remove-Item -LiteralPath $Response -Force -ErrorAction SilentlyContinue
  }
}
if ($TestOutputDirectory) {
  $TestOutputDirectory = (Resolve-Path -LiteralPath $TestOutputDirectory).ProviderPath
  Build-ClientExecutable 'exe' (Join-Path $TestOutputDirectory 'DeathHandLiteTest.exe')
  return
}

Build-ClientExecutable 'winexe' $GameExe
Build-ClientExecutable 'exe' $TestExe
Copy-Item -LiteralPath $TestExe -Destination $EngineExe -Force

$SymbolFolder = Join-Path $Root 'assets/crash_symbols'
New-Item -ItemType Directory -Path $SymbolFolder -Force | Out-Null
Copy-Item -LiteralPath ([IO.Path]::ChangeExtension($GameExe, '.pdb')) -Destination $SymbolFolder -Force
Write-Host "Built Client\DeathHandLite.exe"
