<div align="center">

# SpaceSwipe

**맥북처럼, 세 손가락으로 데스크톱 넘기기.**<br>
화면이 손가락을 따라오는 Windows 가상 데스크톱 제스처

[![Release](https://img.shields.io/github/v/release/minigold92/spaceswipe?style=flat-square&label=release)](https://github.com/minigold92/spaceswipe/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/minigold92/spaceswipe/build.yml?branch=main&style=flat-square)](https://github.com/minigold92/spaceswipe/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](LICENSE)
![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?style=flat-square)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)

<img src="docs/hero.svg" alt="터치패드에서 세 손가락을 왼쪽으로 밀면 데스크톱 1이 왼쪽으로 밀려나고 데스크톱 2가 따라 들어온다" width="840">

</div>

Windows도 세 손가락으로 가상 데스크톱을 바꿀 수 있지만, 손을 다 밀고 나서야 화면이 한 번에 넘어갑니다. SpaceSwipe는 맥처럼 미는 동안 화면이 손가락을 그대로 따라오고, 놓으면 스프링처럼 자리를 잡습니다. 반쯤 밀어 보다가 돌아오는 것도 됩니다.

## 특징

- **손가락을 따라오는 화면**: 민 만큼 옆 데스크톱이 실제 창 그대로 드러납니다. 반 넘게 끌었거나 빠르게 튕겼으면 넘어가고, 아니면 제자리로 돌아갑니다.
- **넘어가는 중에 다시 잡기**: 화면이 미끄러지는 동안 손가락을 대면 그 자리에서 멈춥니다. 이어 밀면 한 칸 더, 되돌리면 원래 자리로. 연달아 휙휙 넘길 수 있습니다.
- **창을 데리고 넘어가기**: 창을 끌면서 세 손가락으로 밀거나, 창을 화면 왼쪽/오른쪽 끝에 잠깐 대고 있으면 그 창이 옆 데스크톱으로 같이 갑니다.
- **끝에서는 고무줄처럼**: 첫/마지막 데스크톱에서 더 밀면 버티다가 돌아옵니다.
- **위/아래는 Windows 방식 그대로**: 올리면 작업 보기, 내리면 닫히고 보던 창으로, 더 내리면 바탕 화면. 손을 떼지 않고 이어서 해도 됩니다.
- **엄지와 세 손가락으로 오므리기/벌리기**: 맥처럼 오므리면 Launchpad(시작 메뉴), 벌리면 바탕 화면.
- **기다림 없는 전환**: 애니메이션은 SpaceSwipe가 그리고, 실제 데스크톱 전환은 그 뒤에서 순식간에 끝납니다.
- **투명하게**: 키보드 입력은 읽지 않고 네트워크를 쓰지 않습니다.

## 시작하기

### 1. 내려받기

[Releases](https://github.com/minigold92/spaceswipe/releases/latest)에서 하나를 받습니다.

| 파일 | 크기 | 설명 |
|---|---|---|
| `SpaceSwipe.exe` | 약 110 MB | **추천.** 설치 없이 바로 실행됩니다 (.NET 포함). |
| `SpaceSwipe-lite.exe` | 약 1.5 MB | [.NET 10 데스크톱 런타임](https://dotnet.microsoft.com/download/dotnet/10.0)이 있어야 합니다. 없으면 Windows가 설치를 안내합니다. |

둘 다 하나로 끝나는 exe입니다. 받은 파일이 맞는지는 같은 릴리즈의 `SHA256SUMS.txt`와 비교해 확인할 수 있습니다.

```powershell
Get-FileHash .\SpaceSwipe.exe -Algorithm SHA256
```

자동 실행을 켤 거라면 exe를 계속 둘 폴더(예: `%LOCALAPPDATA%\Programs\SpaceSwipe`)에 먼저 옮겨 두세요.

### 2. Windows 세 손가락 제스처 끄기 (필수)

**설정 → 블루투스 및 장치 → 터치패드 → 세 손가락 제스처 → 살짝 밀기: `없음`**

켜 두면 Windows도 같은 동작으로 데스크톱을 넘겨서, 두 가지가 겹쳐 화면이 엉킵니다. 이 설정은 프로그램이 대신 바꿀 수 없어서(레지스트리를 바꿔도 Windows가 반영하지 않습니다) 직접 바꿔야 합니다. 처음 실행할 때 알림으로 안내하고, 알림을 누르면 이 설정 화면이 열립니다. 쓰다가 겹치는 것을 발견하면 다시 알려 줍니다.

엄지와 세 손가락으로 오므리기/벌리기를 쓰려면 같은 화면의 **네 손가락 제스처 → 탭**과 **살짝 밀기**도 `없음`으로 바꿔 주세요. 손가락 네 개를 댔다 떼는 동작이라, 켜 두면 Windows가 네 손가락 탭(기본: 알림 센터)으로 보고 방금 연 시작 메뉴를 닫거나 네 손가락 밀기로 데스크톱을 넘깁니다.

### 3. 실행

exe를 실행하면 트레이에 아이콘이 생깁니다. 서명되지 않은 exe라 처음에 SmartScreen이 "Windows의 PC 보호" 창을 띄울 수 있습니다. **추가 정보 → 실행**을 누르면 됩니다.

## 사용법

| 손가락 | 동작 |
|---|---|
| 세 손가락 왼쪽 / 오른쪽 | 화면이 손가락을 따라 움직이고, 놓으면 옆 데스크톱으로 넘어가거나 제자리로. 미끄러지는 중에 다시 대면 잡힘 |
| 세 손가락 위 | 작업 보기 (바탕 화면을 보고 있었다면 창을 되돌림) |
| 세 손가락 아래 | 작업 보기를 닫고 보던 창으로, 그 상태에서 아래 = 바탕 화면 보기 |
| 엄지 + 세 손가락 오므리기 | 시작 메뉴 (맥의 Launchpad). 바탕 화면을 보고 있었다면 창을 되돌림 |
| 엄지 + 세 손가락 벌리기 | 바탕 화면 보기. 시작 메뉴가 열려 있었다면 닫음 |
| 창을 끌면서 세 손가락 좌우 | 그 창을 데리고 옆 데스크톱으로 |
| 창을 끌어 화면 끝에 0.6초 | 그 창을 데리고 그쪽 데스크톱으로 (계속 대고 있으면 한 칸씩 더) |

최대화된 창을 끌면 Windows가 최대화를 풀지만, 그 창을 다른 데스크톱으로 데려갔다면 놓을 때 다시 최대화합니다.

가상 데스크톱이 하나뿐이면 좌우로 밀어도 고무줄처럼 돌아오기만 합니다. 데스크톱은 작업 보기(세 손가락 위)에서 추가하세요.

### 트레이 메뉴

| 메뉴 | 동작 |
|---|---|
| SpaceSwipe vX.Y.Z | 이 페이지 열기 |
| 세 손가락으로 데스크톱 전환 | 켜기/끄기 (아이콘 더블클릭도 같음) |
| 시작 시 자동 실행 | 로그인할 때 실행 (`HKCU\...\Run`에 등록하거나 지움) |
| Windows 터치패드 설정 열기 | 위 2단계의 설정 화면 |
| 설정 파일 열기 | 설정 파일을 메모장으로 열기 |
| SpaceSwipe 제거… | 아래 [제거](#제거) 참고 |
| 종료 | |

## 설정

설정 파일은 `%APPDATA%\SpaceSwipe\settings.json`입니다. 트레이 메뉴의 **설정 파일 열기**로 열고, 저장하면 바로 적용됩니다.

```jsonc
{
  // 세 손가락 제스처 사용
  "Enabled": true,
  // 터치패드 폭만큼 밀었을 때 화면 몇 개만큼 움직일지 (0.5~6)
  "Gain": 2.0,
  // 제스처마다 판정 기록을 SpaceSwipe.log에 남김 (손가락 좌표는 남기지 않음)
  "Debug": false
}
```

주석(`//`)을 달아도 됩니다. 파일 형식이 잘못되면 이전 설정을 그대로 쓰고 알림으로 알려 줍니다.

## 개인정보

SpaceSwipe는 화면과 입력을 다루는 프로그램이라, 무엇을 읽고 쓰는지 분명히 적어 둡니다.

- **읽는 것**: 정밀 터치패드의 손가락 위치(Raw Input). 그리고 창을 화면 끝으로 끄는지 보려고 마우스 왼쪽 버튼이 눌렸을 때만 커서 위치와 끌고 있는 창을 확인합니다. 키보드 입력은 읽지 않습니다.
- **화면**: 미는 동안 데스크톱과 창의 실시간 미리보기(DWM 썸네일)를 화면에 그리기만 합니다. 화면을 캡처하거나 저장하지 않습니다.
- **보내는 키**: 위/아래, 오므리기/벌리기 때 `Win+Tab`, `Win+D`, `Win`(시작 메뉴), `Esc`를 보냅니다.
- **네트워크**: 쓰지 않습니다. 트레이 메뉴에서 이 페이지나 설정을 열 때만 브라우저나 설정 앱이 실행됩니다.
- **남기는 파일**: `%APPDATA%\SpaceSwipe`의 설정 파일과 로그(오류, 또는 `Debug`를 켰을 때의 제스처 판정), 자동 실행을 켰을 때의 레지스트리 값 하나, 실행할 때 .NET이 풀어 두는 `%TEMP%\.net\SpaceSwipe`(lite는 `SpaceSwipe-lite`, 가상 데스크톱 제어 DLL 하나).

`--record`, `--touch-log` 같은 개발용 옵션은 명령줄에서 직접 실행할 때만 동작합니다.

## 지원 환경과 알려진 제한

- **Windows 11**, **정밀 터치패드**(Precision Touchpad)용입니다. Windows 11 25H2(빌드 26200)에서 테스트했습니다. Windows 10은 지원하지 않습니다.
- 가상 데스크톱 전환은 [VirtualDesktopAccessor](https://github.com/Ciantic/VirtualDesktopAccessor)를 씁니다. Windows가 공개하지 않은 인터페이스라서 큰 Windows 업데이트 뒤에 동작하지 않을 수 있습니다.
- 화면이 따라오는 애니메이션은 **주 모니터**에만 보입니다. 다른 모니터는 넘어가는 순간 바뀝니다.
- **관리자 권한으로 실행된 창**이 앞에 있으면 위/아래 제스처가 동작하지 않습니다. Windows가 일반 권한 프로그램의 키 입력을 관리자 창에 보내지 못하게 막기 때문입니다(UIPI).
- Windows **애니메이션 효과**가 켜져 있으면, 넘긴 뒤 Windows 자체 전환 애니메이션이 끝날 때까지 0.5초쯤 더 기다립니다. **설정 → 접근성 → 시각 효과 → 애니메이션 효과**를 끄면 바로 끝납니다.
- 맥처럼 마지막 데스크톱 너머에 새 데스크톱을 만들지는 않습니다.

## 제거

트레이 메뉴의 **SpaceSwipe 제거…**를 누르면 다음을 한 번에 합니다.

1. 시작 시 자동 실행 등록과 설정 폴더(`%APPDATA%\SpaceSwipe`)를 지웁니다.
2. Windows 터치패드 설정을 엽니다. **세 손가락 제스처 → 살짝 밀기**를 원래대로(예: `데스크톱 전환 및 바탕 화면 표시`) 골라 주세요.
3. SpaceSwipe를 종료하고 exe가 있는 폴더를 엽니다. exe 파일을 지우면 끝입니다.

남은 것은 실행할 때 .NET이 풀어 둔 `%TEMP%\.net\SpaceSwipe` 폴더(lite는 `SpaceSwipe-lite`, 약 1 MB)뿐이고, 지워도 됩니다.

트레이 메뉴 없이 exe를 먼저 지웠다면, 자동 실행 등록은 PowerShell에서 이렇게 지웁니다.

```powershell
Remove-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -Name SpaceSwipe -ErrorAction SilentlyContinue
Remove-Item "$env:APPDATA\SpaceSwipe", "$env:TEMP\.net\SpaceSwipe", "$env:TEMP\.net\SpaceSwipe-lite" -Recurse -ErrorAction SilentlyContinue
```

## 동작 원리

<details>
<summary>펼쳐 보기</summary>

- 정밀 터치패드의 HID 보고서를 Raw Input으로 직접 읽어 손가락 위치를 얻습니다. 손가락 하나가 먼저 떨어져도 화면이 튀지 않도록, 손가락별 이동량의 평균을 씁니다.
- 세 손가락이 닿는 순간 모든 데스크톱의 바탕 화면과 창을 DWM 실시간 썸네일로 한 줄로 준비해 둡니다. 좌우로 움직이기 시작하면 주 모니터 작업 영역 위에 오버레이를 띄우고, 화면 합성 주기마다 썸네일 위치를 손가락에 맞춰 옮깁니다.
- 놓으면 위치와 속도로 넘길지 정하고, 놓을 때의 속도를 이어받는 임계 감쇠 스프링으로 움직입니다. 움직이는 동안 손가락이 닿으면 그 자리에서 잡고, 그때 가장 가까운 데스크톱을 기준으로 다시 판정합니다. 손을 다 뗀 뒤 오버레이 뒤에서 실제 데스크톱을 한 번 바꾸고, 새 화면이 그려진 뒤 오버레이를 걷습니다.
- 창을 끄는 중이면(창의 이동 루프) 그 창은 미끄러지지 않게 제자리에 그리고, 전환할 때 그 창도 새 데스크톱으로 옮깁니다.
- 손가락 네 개 이상이 닿으면 손가락들이 무게중심에서 떨어진 평균 거리로 오므리기/벌리기를 봅니다.
- 손을 뗀 보고가 오지 않으면(보고 누락, 잠금 등) 1초 뒤 그 자리에서 놓은 것으로 처리해, 오버레이가 화면에 남지 않게 합니다.

</details>

## 문제 제보

[Issues](https://github.com/minigold92/spaceswipe/issues)에 다음 내용을 적어 주시면 원인을 찾기 쉽습니다.

- Windows 버전(`winver`), SpaceSwipe 버전(트레이 메뉴 맨 위), 노트북/터치패드 모델
- 재현 순서
- 설정에서 `"Debug": true`로 바꾼 뒤 재현한 `%APPDATA%\SpaceSwipe\SpaceSwipe.log` (판정 기록만 있고 손가락 좌표나 화면 내용은 없습니다)

## 개발

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)가 필요합니다.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
```

테스트를 돌린 뒤 `dist\`에 `SpaceSwipe.exe`, `SpaceSwipe-lite.exe`, `SHA256SUMS.txt`, 라이선스 파일을 만듭니다. 테스트만 돌리려면 `dotnet test tests\SpaceSwipe.Tests`입니다.

실제 손 없이 확인할 수 있는 개발용 모드가 있습니다.

```text
SpaceSwipe.exe --simulate <left|right|cancel-left|flick-left|edge-right|external|stall|up|down|two-finger> <결과파일> [스크린샷.png | 폴더\]
SpaceSwipe.exe --simulate <catch-back|tap-catch|chain|pinch-spread|spread-pinch|wait> <결과파일>   다시 잡기, 오므리기/벌리기, 대기
SpaceSwipe.exe --simulate v:<세로 경로>  <결과파일>   예: v:-0.12,0.2 = 올렸다가 이어서 내리기
SpaceSwipe.exe --touch-log <파일> [초]     터치패드 원시 좌표 기록
SpaceSwipe.exe --record <폴더> [초]        화면 연속 캡처 (실제 제스처를 프레임 단위로 확인)
```

`--simulate`는 실제로 데스크톱을 넘기고 작업 보기를 엽니다.

릴리즈는 `src/SpaceSwipe.csproj`의 `Version`을 올리고 같은 버전의 태그(`v1.2.3`)를 푸시하면 GitHub Actions가 빌드해 Releases에 올립니다. 태그와 `Version`이 다르면 실패합니다.

## 라이선스

[MIT](LICENSE). 함께 배포되는 구성 요소의 라이선스는 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)에 있습니다.
