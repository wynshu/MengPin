param(
    [string]$Gxx = ""
)

$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$native = Split-Path -Parent $here
$root = Split-Path -Parent $native
$build = Join-Path $native "build"

if (-not $Gxx) {
    $cmd = Get-Command g++ -ErrorAction SilentlyContinue
    if ($cmd) {
        $Gxx = $cmd.Source
    } else {
        foreach ($c in @("D:\1benke\DevTools\msys2\mingw64\bin\g++.exe", "C:\msys64\mingw64\bin\g++.exe")) {
            if (Test-Path $c) { $Gxx = $c; break }
        }
    }
}
if (-not $Gxx -or -not (Test-Path $Gxx)) { throw "g++ not found; pass -Gxx <path>" }

New-Item -ItemType Directory -Force $build | Out-Null

$core = Get-ChildItem (Join-Path $native "core") -Filter "*.cpp" | ForEach-Object { $_.FullName }
$out = Join-Path $build "MengPinTsf.dll"

& $Gxx -shared -O2 -s -std=c++17 -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0601 `
    -finput-charset=UTF-8 -fexec-charset=UTF-8 -fwide-exec-charset=UTF-16LE -fno-exceptions `
    -o $out `
    (Join-Path $here "MengPinTsf.cpp") `
    (Join-Path $here "CandidateWindow.cpp") `
    $core `
    (Join-Path $here "MengPinTsf.def") `
    -luuid -lole32 -loleaut32 -ladvapi32 -luser32 -lgdi32 -lmsimg32 -static-libgcc -static-libstdc++
if ($LASTEXITCODE -ne 0) { throw "build failed: $LASTEXITCODE" }

Copy-Item (Join-Path $root "src\LocalIME.App\Assets\app.ico") (Join-Path $build "MengPinTsf.ico") -Force
"built: $out"
