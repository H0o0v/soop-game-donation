# 감자 후원 연동 모드 자동 설치
# 1) Steam에서 Potato Please 폴더 찾기  2) MelonLoader 0.7.3 없으면 공식 GitHub에서 받아 설치(해시 확인)  3) 모드 DLL 복사
param([string]$GameDir, [switch]$NoPause)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$AppId = '5266240'
$MlUrl = 'https://github.com/LavaGang/MelonLoader/releases/download/v0.7.3/MelonLoader.x64.zip'
$MlSha256 = '5B2B2F3D1CD42B59EC886C5BDC2663EDAE87A0097A4F4A8F58C0965A99DDA416'
$ModDll = Join-Path $PSScriptRoot 'PotatoDonation.dll'

function Find-Game {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $libs = @()
    if ($steam) {
        $libs += $steam
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            $libs += Select-String -Path $vdf -Pattern '"path"\s+"([^"]+)"' -AllMatches |
                ForEach-Object { $_.Matches } | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' }
        }
    }
    foreach ($lib in ($libs | Select-Object -Unique)) {
        $acf = Join-Path $lib "steamapps\appmanifest_$AppId.acf"
        if (Test-Path $acf) {
            $dir = (Select-String -Path $acf -Pattern '"installdir"\s+"([^"]+)"').Matches[0].Groups[1].Value
            $p = Join-Path $lib "steamapps\common\$dir"
            if (Test-Path (Join-Path $p 'PotatoPlease.exe')) { return $p }
        }
    }
    return $null
}

try {
    Write-Host ''
    Write-Host '=== 감자 후원 연동 모드 설치 ===' -ForegroundColor Yellow
    if (-not (Test-Path $ModDll)) { throw "PotatoDonation.dll이 설치 파일과 같은 폴더에 없어요. zip을 먼저 압축 해제하세요." }

    if (-not $GameDir) { $GameDir = Find-Game }
    while (-not $GameDir -or -not (Test-Path (Join-Path $GameDir 'PotatoPlease.exe'))) {
        Write-Host 'Potato Please 게임 폴더를 자동으로 못 찾았어요.'
        Write-Host '(Steam > 라이브러리 > Potato Please 우클릭 > 관리 > 로컬 파일 보기 에서 주소창 경로를 복사)'
        $GameDir = (Read-Host '게임 폴더 경로를 붙여넣고 Enter').Trim('"', ' ')
    }
    Write-Host "게임 폴더: $GameDir"

    # 이 게임 폴더의 게임이 켜져 있으면 파일이 잠겨 있어 복사가 안 됨
    while (Get-Process PotatoPlease -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($GameDir, 'OrdinalIgnoreCase') }) {
        if ($NoPause) { throw '게임이 켜져 있어요. 게임을 끄고 다시 실행하세요.' }
        Read-Host '게임이 켜져 있어요. 게임을 끈 뒤 Enter를 누르세요' | Out-Null
    }

    $ml = Join-Path $GameDir 'MelonLoader\net6\MelonLoader.dll'
    if ((Test-Path (Join-Path $GameDir 'version.dll')) -and (Test-Path $ml)) {
        Write-Host "MelonLoader 이미 설치됨 (버전 $((Get-Item $ml).VersionInfo.FileVersion)) - 건너뜀"
    } else {
        Write-Host 'MelonLoader 0.7.3 내려받는 중 (공식 GitHub, 약 20MB)...'
        $zip = Join-Path $env:TEMP 'MelonLoader.x64.0.7.3.zip'
        Invoke-WebRequest -Uri $MlUrl -OutFile $zip -UseBasicParsing
        $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
        if ($hash -ne $MlSha256) { Remove-Item $zip -Force; throw "내려받은 MelonLoader 파일이 공식 파일과 달라요 (해시 불일치). 설치를 멈췄어요." }
        Expand-Archive -Path $zip -DestinationPath $GameDir -Force
        Remove-Item $zip -Force
        Write-Host 'MelonLoader 설치 완료' -ForegroundColor Green
    }

    $mods = Join-Path $GameDir 'Mods'
    New-Item -ItemType Directory -Force -Path $mods | Out-Null
    Copy-Item $ModDll (Join-Path $mods 'PotatoDonation.dll') -Force
    Write-Host '모드 설치 완료' -ForegroundColor Green

    Write-Host ''
    Write-Host '다음 단계:' -ForegroundColor Yellow
    Write-Host ' 1. Steam에서 게임을 실행하세요. 처음 한 번은 MelonLoader 준비 때문에 몇 분 걸려요.'
    Write-Host ' 2. 게임에 들어가면 연동 창이 자동으로 떠요 (F9로 다시 열기).'
    Write-Host ' 3. README.txt의 [연동 준비]대로 앱 키를 넣고, F9 > F10에서 SOOP에 로그인하세요.'
    Write-Host ' 4. 후원이 누락되면 F7 누락 지급 메뉴를 쓰세요.'
} catch {
    Write-Host ''
    Write-Host ('설치 실패: ' + $_.Exception.Message) -ForegroundColor Red
}
Write-Host ''
if (-not $NoPause) { Read-Host '창을 닫으려면 Enter' | Out-Null }
