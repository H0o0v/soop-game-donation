# SOOP 게임 후원 연동

SOOP 방송의 후원에 맞춰 PC 게임 안의 효과를 실행하는 모드 모음입니다. SOOP 공식 Chat SDK를 쓰며, 게임마다 효과표와 게임 모드만 다릅니다.

| 폴더 | 내용 |
| --- | --- |
| [`shared`](shared) | SOOP 연동 페이지와 게임 사이의 연결(모든 게임 공통) |
| [`potato-please`](potato-please) | Potato Please 모드 |
| [`carrot-planet`](carrot-planet) | Carrot Planet 모드 |
| [`quadrillion-carrots`](quadrillion-carrots) | Quadrillion Carrots 모드 |
| [`checks`](checks) | 게임 없이 돌리는 자동 확인 |

SOOP Chat SDK 사용 승인을 기다리는 중이라, 실제 SOOP 계정으로는 아직 시험하지 못했습니다.

## 동작 방식

1. 모드가 방송인 PC에만 연동 페이지(`http://localhost:8787/`)를 엽니다. 외부 서버는 없습니다.
2. 방송인이 SOOP 공식 인증 화면에서 로그인하고 동의합니다.
3. 별풍선과 도전미션의 **개수**, 지정 단어가 채팅에 나왔다는 **신호**만 게임에 전달합니다.
4. 개수가 게임별 효과표와 일치하면 효과를 실행합니다.

## 정보 보호

- 필요한 권한은 "채팅 메시지 조회 및 보내기" 하나이며, 메시지를 보내지 않습니다.
- 닉네임은 연동 페이지에 표시만 하고, 채팅 내용과 함께 게임에 전달하거나 파일로 저장하지 않습니다.
- [연동 해제]를 누르면 PC에 저장된 로그인 정보를 즉시 삭제합니다. SOOP 계정에 남은 앱 연결은 SOOP에서 따로 해제해야 합니다.
- 지급 기록에는 시각, 개수, 효과만 남기고, 3일이 지나면 모드가 실행될 때 삭제합니다.
- 연동 페이지는 게임에서 연 브라우저에만 열립니다. 앱 키는 방송인 PC의 설정 파일에만 있습니다.

## 빌드

.NET SDK 10, 게임, [MelonLoader](https://github.com/LavaGang/MelonLoader)가 필요합니다. 게임을 MelonLoader와 함께 한 번 실행한 뒤 빌드하세요.

```powershell
dotnet build potato-please -c Release -p:GameDir="게임 폴더 경로"
dotnet build carrot-planet/CarrotDonation.csproj -c Release -p:GameDir="게임 폴더 경로"
dotnet build quadrillion-carrots -c Release -p:GameDir="게임 폴더 경로"
```

`dotnet run --project checks`로 효과표, 기록 삭제, 연동 페이지 보안을 확인할 수 있습니다. 설치와 사용 방법은 각 폴더의 `dist/README.txt`에 있습니다.

## 참고

- 게임 파일과 인증 키는 이 저장소에 들어 있지 않습니다.
- 게임 제작사나 SOOP이 만들거나 보증하는 프로젝트가 아닙니다.
