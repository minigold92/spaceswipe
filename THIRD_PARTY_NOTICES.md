# Third-party notices

## SpaceSwipe 소스

`src/`, `tests/`, `scripts/`, 문서 등 이 저장소의 SpaceSwipe 코드는 [MIT License](LICENSE)를 따릅니다.

## VirtualDesktopAccessor

가상 데스크톱 번호 읽기와 전환에 씁니다. `lib/VirtualDesktopAccessor.dll`로 저장소에 들어 있고, 릴리즈 exe 안에도 담깁니다.

- 라이선스: MIT ([lib/LICENSE-VirtualDesktopAccessor.txt](lib/LICENSE-VirtualDesktopAccessor.txt))
- 저작권: Jari Otto Oskari Pennanen
- 소스: <https://github.com/Ciantic/VirtualDesktopAccessor>
- 사용한 바이너리: <https://github.com/Ciantic/VirtualDesktopAccessor/releases/tag/2024-12-16-windows11> 의 `VirtualDesktopAccessor.dll`
  (SHA-256 `8740c572a1c000e3b87ffeb1e4c397eae9af3bd4a2abdc3bcffacab4493f8ff5`)

## .NET 런타임 (`SpaceSwipe.exe`에 포함)

설치 없이 실행되는 `SpaceSwipe.exe`에는 .NET 10 런타임과 Windows Forms가 들어 있습니다. `SpaceSwipe-lite.exe`에는 들어 있지 않고, 설치된 .NET 데스크톱 런타임을 씁니다.

- 라이선스: MIT
- 저작권: .NET Foundation 및 기여자들
- 소스: <https://github.com/dotnet/runtime>, <https://github.com/dotnet/winforms>
- .NET에 포함된 제3자 구성 요소의 고지: <https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT>, <https://github.com/dotnet/winforms/blob/main/THIRD-PARTY-NOTICES.TXT>
