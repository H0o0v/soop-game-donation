# 당근 후원 연동 모드 자동 설치
# 1) Steam에서 Carrot Planet 폴더 찾기  2) .NET 6 확인  3) MelonLoader 0.7.5 확인/설치(공식 GitHub, 해시 확인)  4) 모드 DLL 복사
param([string]$GameDir, [switch]$NoPause)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # PowerShell 5.1은 진행률 표시가 다운로드를 크게 늦춤
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$AppId = '5520870'
$MlVersion = [version]'0.7.5'
$MlUrl = 'https://github.com/LavaGang/MelonLoader/releases/download/v0.7.5/MelonLoader.x64.zip'
$MlSha256 = 'D9907A43F57B8301E5564273E06C143B2ACFF10DF1DFA3722F07EF7AD628E9FC'
$NetUrl = 'https://builds.dotnet.microsoft.com/dotnet/Runtime/6.0.36/dotnet-runtime-6.0.36-win-x64.exe'
$NetSha512 = 'a8e493587d741dfc5ab3aeb548e8abae1bc180dfa28cc0aa4ddaf159bdd990644a97d5e987a17e25def1a41947938b0fabcfe35cf9d81df29b2619b54ec3a86c'
$ModDll = Join-Path $PSScriptRoot 'CarrotDonation.dll'

function Find-Game {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $libs = @()
    if ($steam) {
        $libs += $steam
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            $libs += Select-String -LiteralPath $vdf -Pattern '"path"\s+"([^"]+)"' -AllMatches |
                ForEach-Object { $_.Matches } | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' }
        }
    }
    foreach ($lib in ($libs | Select-Object -Unique)) {
        $acf = Join-Path $lib "steamapps\appmanifest_$AppId.acf"
        if (Test-Path -LiteralPath $acf) {
            $dir = (Select-String -LiteralPath $acf -Pattern '"installdir"\s+"([^"]+)"').Matches[0].Groups[1].Value
            $p = Join-Path $lib "steamapps\common\$dir"
            if (Test-Game $p) { return $p }
        }
    }
    return $null
}

# Game.exe는 흔한 이름이라 이 게임의 파일인지 app.info로 한 번 더 확인
function Test-Game([string]$dir) {
    if (-not $dir) { return $false }
    $info = Join-Path $dir 'Game_Data\app.info'
    return (Test-Path -LiteralPath (Join-Path $dir 'Game.exe')) -and (Test-Path -LiteralPath $info) -and
        ((Get-Content -LiteralPath $info -Raw) -match 'Carrot Planet')
}

function Get-Verified([string]$url, [string]$file, [string]$algo, [string]$expected) {
    Invoke-WebRequest -Uri $url -OutFile $file -UseBasicParsing
    if ((Get-FileHash -LiteralPath $file -Algorithm $algo).Hash -ne $expected) {
        Remove-Item -LiteralPath $file -Force
        throw '내려받은 파일이 공식 파일과 달라요 (해시 불일치). 설치를 멈췄어요.'
    }
}

try {
    Write-Host ''
    Write-Host '=== 당근 후원 연동 모드 설치 ===' -ForegroundColor Yellow
    if (-not (Test-Path -LiteralPath $ModDll)) { throw 'CarrotDonation.dll이 설치 파일과 같은 폴더에 없어요. zip을 먼저 압축 해제하세요.' }

    if (-not $GameDir) { $GameDir = Find-Game }
    while (-not (Test-Game $GameDir)) {
        if ($NoPause) { throw 'Carrot Planet 게임 폴더를 못 찾았어요.' }
        Write-Host 'Carrot Planet 게임 폴더를 자동으로 못 찾았어요.'
        Write-Host '(Steam > 라이브러리 > Carrot Planet 우클릭 > 관리 > 로컬 파일 보기 에서 주소창 경로를 복사)'
        $GameDir = (Read-Host '게임 폴더 경로를 붙여넣고 Enter').Trim('"', ' ')
    }
    Write-Host "게임 폴더: $GameDir"

    # 이 게임 폴더의 게임이 켜져 있으면 파일이 잠겨 있어 복사가 안 됨
    while (Get-Process Game -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($GameDir, 'OrdinalIgnoreCase') }) {
        if ($NoPause) { throw '게임이 켜져 있어요. 게임을 끄고 다시 실행하세요.' }
        Read-Host '게임이 켜져 있어요. 게임을 끈 뒤 Enter를 누르세요' | Out-Null
    }

    if (Test-Path "$env:ProgramFiles\dotnet\shared\Microsoft.NETCore.App\6.0.*") {
        Write-Host '.NET 6 런타임 있음 - 건너뜀'
    } else {
        Write-Host '.NET 6 런타임이 필요해요 (MelonLoader가 사용). Microsoft 공식 설치 파일을 받아 설치할게요.' -ForegroundColor Yellow
        if ($NoPause) { throw '.NET 6 런타임이 없어요.' }
        if ((Read-Host '설치하려면 Y를 치고 Enter') -notmatch '^[yY]') { throw '.NET 6 런타임 설치를 취소했어요.' }
        $exe = Join-Path $env:TEMP 'dotnet-runtime-6.0-win-x64.exe'
        Write-Host '.NET 6 내려받는 중 (약 30MB)...'
        Get-Verified $NetUrl $exe 'SHA512' $NetSha512
        Write-Host '"이 앱이 변경하도록 허용" 창이 뜨면 [예]를 누르세요.'
        $code = (Start-Process -FilePath $exe -ArgumentList '/install', '/passive', '/norestart' -Verb RunAs -Wait -PassThru).ExitCode
        Remove-Item -LiteralPath $exe -Force -ErrorAction SilentlyContinue
        if ($code -notin 0, 3010, 1638) { throw ".NET 6 설치에 실패했어요 (코드 $code)." }
        Write-Host '.NET 6 설치 완료' -ForegroundColor Green
    }

    $ml = Join-Path $GameDir 'MelonLoader\net6\MelonLoader.dll'
    $have = $null
    if (Test-Path -LiteralPath $ml) { $have = [version](Get-Item -LiteralPath $ml).VersionInfo.FileVersion }
    if ($have -and $have -ge $MlVersion -and (Test-Path -LiteralPath (Join-Path $GameDir 'winhttp.dll'))) {
        Write-Host "MelonLoader 이미 설치됨 (버전 $have) - 건너뜀"
    } else {
        Write-Host 'MelonLoader 0.7.5 내려받는 중 (공식 GitHub, 약 23MB)...'
        $zip = Join-Path $env:TEMP 'MelonLoader.x64.0.7.5.zip'
        Get-Verified $MlUrl $zip 'SHA256' $MlSha256
        # 구버전 로더의 version.dll이 남으면 로더가 두 번 뜰 수 있음
        $old = Join-Path $GameDir 'version.dll'
        if ($have -and (Test-Path -LiteralPath $old)) { Move-Item -LiteralPath $old "$old.bak" -Force }
        Expand-Archive -LiteralPath $zip -DestinationPath $GameDir -Force
        Remove-Item -LiteralPath $zip -Force
        Write-Host 'MelonLoader 설치 완료' -ForegroundColor Green
    }

    $mods = Join-Path $GameDir 'Mods'
    New-Item -ItemType Directory -Force -Path $mods | Out-Null
    Copy-Item -LiteralPath $ModDll (Join-Path $mods 'CarrotDonation.dll') -Force
    Write-Host '모드 설치 완료' -ForegroundColor Green

    Write-Host ''
    Write-Host '다음 단계:' -ForegroundColor Yellow
    Write-Host ' 1. Steam에서 게임을 실행하세요. 처음 한 번은 MelonLoader 준비 때문에 오래 걸려요. (인터넷 필요)'
    Write-Host ' 2. 행성에 들어가면 연동 창이 자동으로 떠요 (F9로 다시 열기).'
    Write-Host ' 3. README.txt의 [연동 준비]대로 앱 키를 넣고, F9 > F10에서 SOOP에 로그인하세요.'
} catch {
    Write-Host ''
    Write-Host ('설치 실패: ' + $_.Exception.Message) -ForegroundColor Red
    $failed = $true
}
Write-Host ''
if (-not $NoPause) { Read-Host '창을 닫으려면 Enter' | Out-Null }
if ($failed) { exit 1 }
