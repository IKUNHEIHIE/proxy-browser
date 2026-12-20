param([string]$Tag)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = (Get-Content -Raw -LiteralPath "$root/package.json" | ConvertFrom-Json).version
if ($version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
    throw "Expected a stable major.minor.patch version, got '$version'."
}
if ($Tag -and $Tag -cne "v$version") {
    throw "Tag '$Tag' does not match package.json (v$version)."
}
$lock = Get-Content -Raw -LiteralPath "$root/package-lock.json" | ConvertFrom-Json -AsHashtable
if ($lock.version -ne $version -or $lock.packages[''].version -ne $version) {
    throw 'Update the package-lock.json root version before packaging.'
}

$binary = Get-Item -LiteralPath "$root/dist/Proxy Browser.exe"
$info = $binary.VersionInfo
if ($info.ProductName -cne 'Proxy Browser' -or $info.FileVersion -ne "$version.0" -or
    [Reflection.AssemblyName]::GetAssemblyName($binary.FullName).Version.ToString() -ne "$version.0") {
    throw "Expected Proxy Browser file and assembly versions $version.0. Check src/App.cs and rebuild."
}

$out = New-Item -ItemType Directory -Path "$root/dist/release" -Force
$exe = "Proxy-Browser-$version-win-x64.exe"
Copy-Item -LiteralPath $binary.FullName -Destination "$out/$exe"
$notices = foreach ($file in 'NOTICE', 'LICENSE', 'THIRD_PARTY.md') {
    Get-Content -LiteralPath "$root/$file" -Encoding utf8 -Raw
}
[IO.File]::WriteAllText("$out/LICENSES.txt", ($notices -join "`n`n"))

# GNU sha256sum format, UTF-8 without BOM and LF even on Windows.
$lines = foreach ($file in $exe, 'LICENSES.txt') {
    $hash = (Get-FileHash -LiteralPath "$out/$file" -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $file"
}
[IO.File]::WriteAllText("$out/SHA256SUMS.txt", ($lines -join "`n") + "`n")
$lines
