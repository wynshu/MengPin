$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$root = Split-Path -Parent $here
$gxx = Get-Command g++ -ErrorAction SilentlyContinue
if (-not $gxx) {
    $fallback = "D:\1benke\DevTools\msys2\mingw64\bin\g++.exe"
    if (Test-Path $fallback) {
        $env:PATH = (Split-Path $fallback) + ";" + $env:PATH
        $gxx = $fallback
    } else {
        throw "g++ not found"
    }
}
& $gxx -shared -O2 -s -std=c++17 -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0601 `
    -o (Join-Path $here "MengPinTsf.dll") `
    (Join-Path $here "MengPinTsf.cpp") `
    (Join-Path $here "MengPinTsf.def") `
    -luuid -lole32 -loleaut32 -ladvapi32 -luser32 -static-libgcc -static-libstdc++
if ($LASTEXITCODE -ne 0) { throw "build failed: $LASTEXITCODE" }
Copy-Item (Join-Path $root "src\LocalIME.App\Assets\app.ico") (Join-Path $here "MengPinTsf.ico") -Force
"built: $(Join-Path $here 'MengPinTsf.dll')"
