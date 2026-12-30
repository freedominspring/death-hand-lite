param(
    [Parameter(Mandatory = $true)][string]$NdkRoot,
    [Parameter(Mandatory = $true)][string]$StageDirectory
)

$ErrorActionPreference = 'Stop'
$rustVersion = '1.99.0'
$androidApi = 26
$targetHashes = [ordered]@{
    'aarch64-linux-android' = '41201595138E99645AC1DB279719958AD3CA9D379F33576497F8CC644D885163'
    'x86_64-linux-android' = 'EACA047713CDD82B0A21DEA767A6A3A018FC4039AE4500EE55211EDD7CBA251C'
}
if ((rustc --version) -notmatch "^rustc $([regex]::Escape($rustVersion)) ") {
    throw "Use Rust $rustVersion with the verified target libraries."
}
$llvm = Join-Path (Resolve-Path -LiteralPath $NdkRoot).ProviderPath 'toolchains/llvm/prebuilt/windows-x86_64/bin'
$clang = Join-Path $llvm 'clang.exe'
$readElf = Join-Path $llvm 'llvm-readelf.exe'
if (!(Test-Path -LiteralPath $clang) -or !(Test-Path -LiteralPath $readElf)) {
    throw 'The Android NDK LLVM tools are missing.'
}
if (Test-Path -LiteralPath $StageDirectory) {
    throw 'Use a new staging directory to prevent overwriting existing test data.'
}
$stage = (New-Item -Path $StageDirectory -ItemType Directory).FullName
$previousTemp = $env:TEMP
$previousTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = $stage
    foreach ($target in $targetHashes.Keys) {
        $bundle = "rust-std-$rustVersion-$target"
        $archive = Join-Path $stage "$bundle.tar.xz"
        & curl.exe --fail --silent --show-error --location --max-time 240 --output $archive "https://static.rust-lang.org/dist/$bundle.tar.xz"
        if ($LASTEXITCODE -ne 0) { throw "Could not download $bundle." }
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $targetHashes[$target]) {
            throw "Unexpected SHA-256 for $bundle; stopping before extraction."
        }
        & tar.exe -xf $archive -C $stage
        if ($LASTEXITCODE -ne 0) { throw "Could not extract $bundle." }
        $sysroot = Join-Path $stage "$bundle/rust-std-$target"
        $source = Join-Path $PSScriptRoot 'src/lib.rs'
        $common = @('--edition=2024',
            '--target', $target, '--sysroot', $sysroot, '-C', "linker=$clang", '-C',
            "link-arg=--target=$target$androidApi")
        $portableTests = Join-Path $stage "$target-portable-tests"
        & rustc $source @common --crate-name death_hand_lite_shell --test -o $portableTests
        if ($LASTEXITCODE -ne 0) { throw "Portable unit tests did not link for $target." }
        $library = Join-Path $sysroot 'libdeath_hand_lite_shell.rlib'
        & rustc $source @common --crate-name death_hand_lite_shell --crate-type rlib -o $library
        if ($LASTEXITCODE -ne 0) { throw "Portable core did not compile for $target." }
        $parityTests = Join-Path $stage "$target-geometry-parity"
        & rustc (Join-Path $PSScriptRoot 'tests/windows_geometry.rs') @common --test --extern "death_hand_lite_shell=$library" -o $parityTests
        if ($LASTEXITCODE -ne 0) { throw "Geometry parity tests did not link for $target." }
        foreach ($output in @($portableTests, $parityTests)) {
            $header = & $readElf -h $output
            if ($LASTEXITCODE -ne 0) { throw "The $target output is not a readable ELF." }
            $architecture = if ($target -eq 'aarch64-linux-android') { 'AArch64' } else { 'X86-64' }
            if (!($header -match "Machine:.*$architecture") -or !($header -match 'Class:\s+ELF64')) {
                throw "Wrong binary architecture for $target."
            }
            $interpreter = & $readElf -l $output
            if ($LASTEXITCODE -ne 0 -or !($interpreter -match '/system/bin/linker64')) {
                throw "The $target output does not target the Android runtime linker."
            }
            $header | Select-String 'Class:|Machine:'
            Get-FileHash -LiteralPath $output -Algorithm SHA256
        }
    }
} finally {
    $env:TEMP = $previousTemp
    $env:TMP = $previousTmp
}
