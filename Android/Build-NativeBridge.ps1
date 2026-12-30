# Use javac -h output from the same compilation as classes.jar, never a cached header.
param(
    [Parameter(Mandatory)][string]$Llvm,
    [Parameter(Mandatory)][ValidateSet('aarch64-linux-android','x86_64-linux-android')][string]$Target,
    [Parameter(Mandatory)][string]$Headers,
    [Parameter(Mandatory)][string]$RustLibrary,
    [Parameter(Mandatory)][string]$OutputLibrary
)
$ErrorActionPreference = 'Stop'
$source = Split-Path -Parent $PSScriptRoot
if (Test-Path -LiteralPath $OutputLibrary) { throw "Use a fresh output: $OutputLibrary" }
$includes = @()
$declared = @(
    foreach ($header in (Get-ChildItem -LiteralPath $Headers -File -Filter '*.h' | Sort-Object Name)) {
        $includes += @('-include', $header.FullName)
        $text = [IO.File]::ReadAllText($header.FullName)
        foreach ($entry in [regex]::Matches($text, '\bJNICALL\s+(Java_\w+)\s*\(')) {
            $entry.Groups[1].Value
        }
    }
)
if ($declared -cnotcontains 'Java_com_melodiumhouse_deathhandlite_MainActivity_nativeLoad') {
    throw 'Missing Lite JNI declarations. Generate fresh headers with javac -h.'
}

# Clang checks parameter types and return types. Also check the final dynamic
# symbols: a declaration with no definition can otherwise link successfully.
$flags = @("--target=${Target}26","-ffile-prefix-map=$source=/death-hand-lite",'-O2','-Wall','-Werror','-fPIC','-shared',
    '-Wl,--exclude-libs,ALL','-Wl,-z,max-page-size=16384','-Wl,--no-undefined','-Wl,-soname,libdeath_hand_lite.so')
& (Join-Path $Llvm 'clang.exe') @flags @includes (Join-Path $PSScriptRoot 'native/bridge.c') $RustLibrary -lGLESv3 -llog -ldl -lm -o $OutputLibrary
if ($LASTEXITCODE) { throw "JNI compilation or link failed for $Target." }
& (Join-Path $Llvm 'llvm-strip.exe') --strip-debug $OutputLibrary
if ($LASTEXITCODE) { throw "Cannot strip $Target." }
$symbols = & (Join-Path $Llvm 'llvm-readelf.exe') --dyn-syms --wide $OutputLibrary
if ($LASTEXITCODE) { throw "Cannot read $Target exports." }
$exported = @(
    foreach ($line in $symbols) {
        if ($line -cmatch '\bFUNC\s+GLOBAL\s+DEFAULT\s+\d+\s+(Java_\w+)\s*$') { $Matches[1] }
    }
)
$difference = Compare-Object $declared $exported -CaseSensitive
if ($difference) {
    throw "JNI declarations and exports differ for $Target : $($difference.InputObject -join ', ')"
}
Write-Host "$Target : $($declared.Count) JNI signatures and exports verified."
