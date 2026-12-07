# SpaceSwipe 빌드: 테스트 → dist/ 에 exe 두 가지, 라이선스, SHA256SUMS.txt, VERSION
#   SpaceSwipe.exe       설치 없이 바로 실행 (.NET 런타임 포함 단일 파일). 압축하지 않는다:
#                        압축하면 파일은 절반이 되지만 실행 중 어셈블리를 메모리에 풀어 두어 상주 메모리가 약 4.5배(11→50 MB)
#   SpaceSwipe-lite.exe  작은 파일, .NET 10 데스크톱 런타임 필요
# 두 exe 모두 VirtualDesktopAccessor.dll을 안에 담고 있다 (첫 실행 때 %TEMP%\.net 아래로 풀림).
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$src  = Join-Path $root 'src\SpaceSwipe.csproj'
$test = Join-Path $root 'tests\SpaceSwipe.Tests\SpaceSwipe.Tests.csproj'
$out  = Join-Path $root 'obj\publish'
$dist = Join-Path $root 'dist'

$cmd = Get-Command dotnet -ErrorAction SilentlyContinue
if ($cmd) {
    $dotnet = $cmd.Source
} else {
    $dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'      # 사용자 폴더에 설치한 SDK
    $env:DOTNET_ROOT = Split-Path $dotnet
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

function Invoke-Dotnet {
    & $dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') failed ($LASTEXITCODE)" }
}

$version = ([xml](Get-Content $src -Raw -Encoding UTF8)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'Version not found in src/SpaceSwipe.csproj' }

# 1) 테스트
Invoke-Dotnet test $test -c Release

# 2) 게시
$common = @('-c', 'Release', '-r', 'win-x64', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=none')
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
Invoke-Dotnet publish $src @common --self-contained true -o (Join-Path $out 'standalone')
Invoke-Dotnet publish $src @common --self-contained false -o (Join-Path $out 'lite')

# 단일 파일이어야 한다: exe 말고 다른 파일이 나오면 배포물에서 빠지는 것이 있다는 뜻
foreach ($kind in 'standalone', 'lite') {
    $extra = Get-ChildItem (Join-Path $out $kind) | Where-Object { $_.Name -ne 'SpaceSwipe.exe' }
    if ($extra) { throw "$kind publish produced extra files: $($extra.Name -join ', ')" }
}

# 3) dist
Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $dist | Out-Null
Copy-Item (Join-Path $out 'standalone\SpaceSwipe.exe') (Join-Path $dist 'SpaceSwipe.exe')
Copy-Item (Join-Path $out 'lite\SpaceSwipe.exe') (Join-Path $dist 'SpaceSwipe-lite.exe')
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $dist 'LICENSE.txt')
Copy-Item (Join-Path $root 'THIRD_PARTY_NOTICES.md') $dist
Copy-Item (Join-Path $root 'lib\LICENSE-VirtualDesktopAccessor.txt') $dist
Set-Content -Path (Join-Path $dist 'VERSION') -Value $version -NoNewline -Encoding ascii

# VERSION은 CI가 태그와 맞춰 보는 내부 파일이라 릴리즈에 올리지 않으므로 목록에서도 뺀다 (sha256sum -c가 깨끗하게 통과하도록)
$sums = Get-ChildItem $dist -File | Where-Object { $_.Name -notin 'SHA256SUMS.txt', 'VERSION' } | Sort-Object Name | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
}
Set-Content -Path (Join-Path $dist 'SHA256SUMS.txt') -Value $sums -Encoding ascii

Get-ChildItem $dist | Format-Table Name, Length -AutoSize | Out-String | Write-Host
Write-Host "SpaceSwipe $version built"
