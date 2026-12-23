# SOOP 게임 후원 연동

SOOP 방송의 후원에 맞춰 PC 게임 안의 효과를 실행하는 모드 모음입니다. 게임마다 효과표와 게임 모드만 다릅니다.

| 게임 | 폴더 | 연동 방식 |
| --- | --- | --- |
| Potato Please | [`potato-please`](potato-please) | 공식 Chat SDK(승인 대기), 비공식 공개 채팅 읽기(임시) |
| Carrot Planet | [`carrot-planet`](carrot-planet) | 비공식 공개 채팅 읽기(임시) |

비공식 방식은 공식 Chat SDK 승인 전까지 쓰는 임시 방식입니다.

## 빌드

.NET SDK 10, 게임, [MelonLoader](https://github.com/LavaGang/MelonLoader)가 필요합니다. 게임을 MelonLoader와 함께 한 번 실행한 뒤 빌드하세요.

```powershell
dotnet build potato-please -c Release -p:GameDir="게임 폴더 경로"
dotnet build carrot-planet/CarrotDonation.csproj -c Release -p:GameDir="게임 폴더 경로"
```

Potato Please는 빌드하면 게임의 `Mods` 폴더에 모드가 복사됩니다. 설치와 사용 방법은 각 폴더의 `dist/README.txt`에 있습니다.

## 참고

- 게임 파일과 인증 키는 이 저장소에 들어 있지 않습니다.
- 게임 제작사나 SOOP이 만들거나 보증하는 프로젝트가 아닙니다.
