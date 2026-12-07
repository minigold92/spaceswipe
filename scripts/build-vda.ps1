# VirtualDesktopAccessor.dll 빌드: 공개 릴리즈(2024-12-16)에는 데스크톱 순서 바꾸기(MoveDesktop)가 빠져 있어 소스에서 만든다.
# 고정한 커밋을 받아 Rust GNU 툴체인으로 빌드하고 lib/에 넣는다. GNU 툴체인은 링커를 함께 가져와 Visual Studio가 필요 없고,
# 결과 DLL은 Windows 기본 msvcrt.dll만 써서 Visual C++ 재배포 패키지도 필요 없다.
# 필요: git, rustup (https://rustup.rs, 예: rustup-init.exe -y --default-host x86_64-pc-windows-gnu --profile minimal)
$ErrorActionPreference = 'Stop'

$Commit    = 'ceb648849dcc5760a7f4ed223308ffe3de0b51c6'
$Toolchain = '1.100.1-x86_64-pc-windows-gnu'
$Repo      = 'https://github.com/Ciantic/VirtualDesktopAccessor.git'

$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root 'obj\vda-src'
$cargo = Join-Path $env:USERPROFILE '.cargo\bin\cargo.exe'
$rustup = Join-Path $env:USERPROFILE '.cargo\bin\rustup.exe'

function Invoke-Native {
    & $args[0] @($args | Select-Object -Skip 1)
    if ($LASTEXITCODE -ne 0) { throw "$($args -join ' ') failed ($LASTEXITCODE)" }
}

if (-not (Test-Path $work)) { Invoke-Native git clone -q $Repo $work }
Invoke-Native git -C $work fetch -q origin
Invoke-Native git -C $work checkout -q $Commit
Invoke-Native $rustup toolchain install $Toolchain --profile minimal

$env:CARGO_PROFILE_RELEASE_STRIP = 'symbols'
Push-Location (Join-Path $work 'dll')
try { Invoke-Native $cargo "+$Toolchain" build --release --locked } finally { Pop-Location }

$dll = Join-Path $work 'target\release\VirtualDesktopAccessor.dll'
Copy-Item $dll (Join-Path $root 'lib\VirtualDesktopAccessor.dll')
Copy-Item (Join-Path $work 'LICENSE.txt') (Join-Path $root 'lib\LICENSE-VirtualDesktopAccessor.txt')
Write-Host ("VirtualDesktopAccessor.dll {0}  (commit {1}, {2})" -f (Get-FileHash $dll -Algorithm SHA256).Hash.ToLower(), $Commit, $Toolchain)
