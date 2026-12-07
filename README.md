# SpaceSwipe

맥처럼 세 손가락으로 가상 데스크톱을 넘깁니다. 화면이 손가락을 1:1로 따라오고, 놓으면 스프링처럼 자리를 잡습니다.

| 동작 | 결과 |
| --- | --- |
| 세 손가락 좌우 | 화면이 손가락을 따라 움직임. 반 넘게 끌거나 빠르게 튕기면 옆 데스크톱으로, 아니면 제자리 |
| 세 손가락 위 | 작업 보기 (Win+Tab) |
| 세 손가락 아래 | 바탕 화면 보기 (Win+D) |

첫/마지막 데스크톱에서 더 밀면 고무줄처럼 버팁니다.

## 설치 전 설정 (필수)

**설정 → 블루투스 및 장치 → 터치패드 → 세 손가락 제스처 → 살짝 밀기: "없음"**

켜 두면 Windows도 같은 동작으로 데스크톱을 넘깁니다. 레지스트리(`ThreeFingerSlideEnabled`)를 바꾸는 방법은 Windows 11 25H2에서 반영되지 않아서 설정 화면에서 직접 바꿔야 합니다. 제스처 도중 Windows가 끼어들면 SpaceSwipe가 화면을 즉시 정리하고 트레이 알림으로 알려 줍니다.

## 빌드 / 설치

.NET 8 SDK 필요.

```powershell
cd src
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false -o "$env:LOCALAPPDATA\Programs\SpaceSwipe"
```

트레이 아이콘 메뉴: 켜기/끄기(아이콘 더블클릭도 됨), 시작 시 자동 실행(HKCU Run), Windows 터치패드 설정 열기, 설정 폴더 열기.

## 설정

`%APPDATA%\SpaceSwipe\settings.json`

| 키 | 기본값 | 뜻 |
| --- | --- | --- |
| `Enabled` | `true` | 제스처 사용 |
| `Gain` | `2.0` | 터치패드 폭 대비 화면 이동 배율 |
| `Debug` | `false` | `SpaceSwipe.log`에 기록 |

## 동작 방식

- Raw Input(Precision Touchpad HID)으로 손가락 좌표를 직접 읽습니다.
- 손가락 세 개가 닿으면 현재/양옆 데스크톱의 바탕 화면과 창을 DWM 라이브 썸네일로 준비하고, 좌우로 움직이기 시작하면 주 모니터 작업 영역 위에 최상위 오버레이로 띄워 손가락을 따라 움직입니다.
- 놓으면 위치와 속도로 넘길지 정하고, 스프링 애니메이션이 끝나면 오버레이 뒤에서 실제 데스크톱을 바꾼 뒤(VirtualDesktopAccessor) 오버레이를 걷습니다. Windows 애니메이션 효과를 끄면 이 전환이 거의 즉시 끝납니다.

## 개발용 모드

```text
SpaceSwipe.exe --simulate <left|right|cancel-left|flick-left|edge-right|external|up|down|two-finger> <결과파일> [스크린샷.png | 폴더\]
SpaceSwipe.exe --touch-log <파일> [초]     터치패드 원시 좌표 기록
SpaceSwipe.exe --record <폴더> [초]        화면 연속 캡처 (실제 제스처를 프레임 단위로 확인)
```

테스트: `cd tests\SpaceSwipe.Tests; dotnet test`

## 라이선스

`lib/VirtualDesktopAccessor.dll`: [Ciantic/VirtualDesktopAccessor](https://github.com/Ciantic/VirtualDesktopAccessor) (MIT, `lib/LICENSE-VirtualDesktopAccessor.txt`).
