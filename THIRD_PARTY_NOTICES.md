# Third-party notices

## SpaceSwipe 소스

`src/`, `tests/`, `scripts/`, 문서 등 이 저장소의 SpaceSwipe 코드는 [MIT License](LICENSE)를 따릅니다.

## VirtualDesktopAccessor

가상 데스크톱 번호 읽기, 전환, 창 옮기기에 씁니다. `lib/VirtualDesktopAccessor.dll`로 저장소에 들어 있고, 릴리즈 exe 안에도 담깁니다.

- 라이선스: MIT ([lib/LICENSE-VirtualDesktopAccessor.txt](lib/LICENSE-VirtualDesktopAccessor.txt))
- 저작권: Jari Otto Oskari Pennanen
- 소스: <https://github.com/Ciantic/VirtualDesktopAccessor>
- 사용한 바이너리: 커밋 [`ceb6488`](https://github.com/Ciantic/VirtualDesktopAccessor/commit/ceb648849dcc5760a7f4ed223308ffe3de0b51c6)을
  Rust 1.100.1 (`x86_64-pc-windows-gnu`)로 직접 빌드 (SHA-256 `61572e5126beb76a062c9822f5d163d3b0f96958b2944889a39f0dbeb1f4bf73`).
  공개 릴리즈(2024-12-16)에는 데스크톱 순서 바꾸기가 빠져 있어서입니다. [`scripts/build-vda.ps1`](scripts/build-vda.ps1)로 다시 만들 수 있습니다.
- 이 DLL에는 Rust 표준 라이브러리(MIT/Apache-2.0)와, GNU 툴체인이 링크하는 MinGW-w64 런타임 시작 코드(공개 도메인/ZPL) 및
  libgcc(GPL-3.0 + GCC Runtime Library Exception)가 들어 있습니다. 런타임 예외에 따라 이 DLL의 라이선스에는 영향이 없습니다.

## .NET 런타임 (`SpaceSwipe.exe`에 포함)

설치 없이 실행되는 `SpaceSwipe.exe`에는 .NET 10 런타임과 Windows Forms가 들어 있습니다. `SpaceSwipe-lite.exe`에는 들어 있지 않고, 설치된 .NET 데스크톱 런타임을 씁니다.

- 라이선스: MIT
- 저작권: .NET Foundation 및 기여자들
- 소스: <https://github.com/dotnet/runtime>, <https://github.com/dotnet/winforms>
- .NET에 포함된 제3자 구성 요소의 고지: <https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT>, <https://github.com/dotnet/winforms/blob/main/THIRD-PARTY-NOTICES.TXT>
