# 릴리스

## v1.0.40 정식 릴리스 게시 완료

- 게시일 2027-01-02 (KST)
- 태그 및 배포 소스 `375f71970ba21be66ccf7cb98f9e982e337ca9ee`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.40)
- [Bough-v1.0.40-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.40/Bough-v1.0.40-win-x64.exe) · 104770613바이트 · GitHub digest `sha256:464cdd5ed8bcdbdbaa75c1844524b42ef2e266279f78f6fe1407d3a3e2356993`
- [Bough-v1.0.40-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.40/Bough-v1.0.40-osx-arm64.app.zip) · 44940886바이트 · GitHub digest `sha256:399e4f74e41250b104d6cb404c967fd5b06517478fa20bfc0a55cb489b6f9a0d`
- [Bough-v1.0.40-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.40/Bough-v1.0.40-osx-x64.app.zip) · 46959894바이트 · GitHub digest `sha256:2229523be097fae0d96e42d574bbf35fa2842096b22f00ca7286a0df21cc5d6a`

서브모듈까지 Pull할 때 서브모듈의 현재 커밋이 지정 커밋에 들어 있으면 그 커밋으로 옮긴다. 지정 커밋을 서브모듈의 원격에서 받을 수 없거나 옮길 수 없으면 커밋과 이유, 다음에 할 일을 알린다.

**현재 저장소만** Push했는데 지정한 서브모듈 커밋이 서브모듈의 원격에 없으면 막지 않고 결과에 알린다. 서브모듈을 열어 Push한 뒤 상위 저장소가 원격에 없는 커밋을 지정하고 있을 때도 알린다. 서브모듈에 원격이 여럿이면 `.gitmodules`에 적힌 주소의 원격을 기준으로 한다.

**Git LFS로 바꾸고 Push**가 멈추고 스테이징도 되돌리지 못했을 때, 그사이 직접 스테이징해 LFS 포인터로 들어간 파일과 정리 방법을 알린다. 스테이징한 뒤 다시 고친 파일은 처음 스테이징한 내용이 있는 위치를 함께 보여 준다. 원격 작업 창의 스크롤 막대는 글을 가리지 않는다.

커밋이 원격에 있는지는 마지막으로 Fetch한 상태로 판단한다. 읽을 수 없는 서브모듈이 있으면 **현재 저장소만** Push할 때의 안내를 생략한다. 경로에 쉼표가 있으면 LFS 규칙에 `?`로 적히고, 바꾸기가 끝날 무렵 다른 프로그램이 저장한 `.gitattributes` 수정은 사라질 수 있다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, GitHub로 보내는 실제 Push와 Git LFS 전송, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.39 정식 릴리스 게시 완료

- 게시일 2027-01-02 (KST)
- 태그 및 배포 소스 `f8d065b9dd68f558cb9c3764207d4983c7e56d87`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.39)
- [Bough-v1.0.39-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.39/Bough-v1.0.39-win-x64.exe) · 104746037바이트 · GitHub digest `sha256:6c62fa9fc30f0abca59dbd099d5027197971321e79919603ce331ca5541bf22e`
- [Bough-v1.0.39-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.39/Bough-v1.0.39-osx-arm64.app.zip) · 44928788바이트 · GitHub digest `sha256:574ed175cd2880d67015a450ebbd5ce2be067d8500b90f621a56e06048d3e17f`
- [Bough-v1.0.39-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.39/Bough-v1.0.39-osx-x64.app.zip) · 46940576바이트 · GitHub digest `sha256:a707068cdcc18cc1cfa2182d010e1945434b75d42a3d5e16f927956aa7a04bb1`

**Git LFS로 바꾸고 Push** 도중 브랜치를 옮기지 못했는데 다른 프로그램이 Git 인덱스를 잠그고 있어 스테이징까지 되돌리지 못하면, 처음 오류에 이어 스테이징에 남은 파일과 해제한 뒤 다시 Push하는 방법을 알린다. 작업을 중단한 경우에도 같다.

경로에 쉼표가 있으면 LFS 규칙에 `?`로 적히고, 바꾸기가 끝날 무렵 다른 프로그램이 저장한 `.gitattributes` 수정은 사라질 수 있다. 바꾸는 마지막 순간에 같은 큰 파일을 직접 스테이징했고 브랜치도 옮기지 못하면 그 파일은 LFS 포인터로 스테이징되어 있을 수 있다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, GitHub로 보내는 실제 Push와 Git LFS 전송, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.38 정식 릴리스 게시 완료

- 게시일 2027-01-02 (KST)
- 태그 및 배포 소스 `619450ffa3dbbf6b3cf342ce822d5906d7d3d69c`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.38)
- [Bough-v1.0.38-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.38/Bough-v1.0.38-win-x64.exe) · 104741941바이트 · GitHub digest `sha256:7028027ebc2bfc33f0d2596951a480e68caed67f754e7ed3195c4dac8fa0a753`
- [Bough-v1.0.38-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.38/Bough-v1.0.38-osx-arm64.app.zip) · 44928353바이트 · GitHub digest `sha256:3be9a1700171f5c703d04dbdd62c5a586b285b3c565034fbedecc78490878f69`
- [Bough-v1.0.38-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.38/Bough-v1.0.38-osx-x64.app.zip) · 46939404바이트 · GitHub digest `sha256:21cdd982053be067cc35fb5aa14f3891779f770ebd22c4c727a84cfb63b75a28`

**Git LFS로 바꾸고 Push**의 마지막 순간에 다른 프로그램이 커밋하면 큰 파일을 일반 파일로 되돌리는 변경이 스테이징된 채 남을 수 있던 문제를 고쳤다. 되돌리기 전에 현재 커밋과 스테이징 정보를 비교하고, 이미 같으면 `.gitattributes`만 맞춘다. 첫 Push가 도착한 뒤 Git을 실행하지 못해도 Push 실패로 표시하지 않고 upstream 연결 실패로 알린다.

경로에 쉼표가 있으면 LFS 규칙에 `?`로 적히고, 바꾸기가 끝날 무렵 다른 프로그램이 저장한 `.gitattributes` 수정은 사라질 수 있다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, GitHub로 보내는 실제 Push와 Git LFS 전송, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.37 정식 릴리스 게시 완료

- 게시일 2027-01-02 (KST)
- 태그 및 배포 소스 `21dcee125245f8d7a27fd54a423b2532c98a8de0`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.37)
- [Bough-v1.0.37-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.37/Bough-v1.0.37-win-x64.exe) · 104737845바이트 · GitHub digest `sha256:789855441f708d5f99079ee488ea40a87e74cf57550ad6912a43ae675d276f46`
- [Bough-v1.0.37-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.37/Bough-v1.0.37-osx-arm64.app.zip) · 44927805바이트 · GitHub digest `sha256:303cd047c1a31028763eeee6a596fdc81b18ac99e70915be80a20a9c0f180ab7`
- [Bough-v1.0.37-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.37/Bough-v1.0.37-osx-x64.app.zip) · 46938097바이트 · GitHub digest `sha256:c7b738e2a12422a78325072fc4a9861134c1685b68185c702a961e4c7980c5c5`

v1.0.36의 **Git LFS로 바꾸고 Push**는 바꾸는 동안 다른 프로그램이 그 큰 파일을 스테이징하면 스테이징을 풀어, 스테이징한 내용을 잃을 수 있었다. 이제 브랜치를 옮기기 전에 스테이징 정보를 비교하면서 바꾸고, 다르게 스테이징된 파일이 있거나 인덱스가 오래 잠겨 있으면 커밋을 바꾸지 않고 멈춘다. 첫 Push 뒤 upstream을 연결하지 못하면 Push 성공과 함께 그 사실과 이유를 알린다. 큰 파일 확인 창과 원격 작업 창의 배치를 정리했다.

경로에 쉼표가 있으면 LFS 규칙에 `?`로 적히고, 바꾸기가 끝날 무렵 다른 프로그램이 저장한 `.gitattributes` 수정은 사라질 수 있다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, GitHub로 보내는 실제 Push와 Git LFS 전송, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.36 정식 릴리스 게시 완료

- 게시일 2027-01-02 (KST)
- 태그 및 배포 소스 `20e3683eeddacc613fd27e45186d2f355c901bef`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.36)
- [Bough-v1.0.36-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.36/Bough-v1.0.36-win-x64.exe) · 104733749바이트 · GitHub digest `sha256:77e2927ecb3ce5e241be27f86323e143f97f64b8d0da1bfd60b1401a1ccdc919`
- [Bough-v1.0.36-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.36/Bough-v1.0.36-osx-arm64.app.zip) · 44927207바이트 · GitHub digest `sha256:c8ed888593abac0dc9593d6fc675d83af1a4102be555f1d819c8b018972415b9`
- [Bough-v1.0.36-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.36/Bough-v1.0.36-osx-x64.app.zip) · 46933702바이트 · GitHub digest `sha256:d79dc5e2898cf7dfe241ee67fc36716414cc6a0d1ba96f829824f06ea8aadf3c`

GitHub로 보낼 커밋에 100 MiB를 넘는 파일이 있으면 Push하기 전에 알리고, 사용자가 고르면 아직 보내지 않은 커밋을 Git LFS로 바꿔 보낸다. 바꾸는 동안 고치거나 스테이징한 내용은 남는다. 10 MiB 이상인 새 파일은 스테이징할 때 Git LFS를 고를 수 있다. 브랜치 Push는 브랜치 이름 대신 마지막으로 확인한 커밋 해시를 보낸다.

Push하기 전에 보낼 커밋이 쓰는 서브모듈 커밋 중 원격에 없는 것을 먼저 보내고, 보내지 못하면 현재 저장소도 보내지 않는다. 범위는 **설정 → 일반 → 기본 Push 범위**(초기값 서브모듈까지)에 저장하고, 상단 Push 화살표 메뉴에서 이번에만 바꿀 수 있다. 보낼 곳과 주소는 Push를 누른 때 정하고 보내기 직전에 달라졌으면 멈춘다. 브랜치·태그가 많은 저장소, 파일이 많은 커밋, 긴 diff는 화면에 보이는 줄만 만들고 그리며, 커밋 선택·스테이징·커밋·새로 고침의 Git 조회를 줄였다.

Git 설정 `push.recurseSubmodules`와 `submodule.recurse`는 브랜치 Push에 적용하지 않는다. 서브모듈 커밋이 원격에 있는지는 마지막으로 Fetch한 상태로 판단하며, 보낼 브랜치를 하나로 정할 수 없으면 멈춘다. 서브모듈만 따로 보내는 버튼은 없다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, GitHub로 보내는 실제 Push와 Git LFS 전송, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.35 정식 릴리스 게시 완료

- 게시일 2027-01-01 (KST)
- 태그 및 배포 소스 `d3e63468c8ee59ab2cae497082bc5f196c4f3256`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.35)
- [Bough-v1.0.35-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.35/Bough-v1.0.35-win-x64.exe) · 104606773바이트 · GitHub digest `sha256:38b4c6f13d8390b8091e47911ccab2448bd71b2a02a7e6364ba1b7c037a36de8`
- [Bough-v1.0.35-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.35/Bough-v1.0.35-osx-arm64.app.zip) · 44854804바이트 · GitHub digest `sha256:b7211896f21e069caa8e548dbed21efad6900ec7dada82517e94b0fe3c05412c`
- [Bough-v1.0.35-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.35/Bough-v1.0.35-osx-x64.app.zip) · 46860577바이트 · GitHub digest `sha256:df5b059db2df07a904bd1d684e0349e908fd57454965183fc3943d995f6beeb1`

상단 저장소 목록을 펼치면 스테이징된 변경이 있는 저장소의 행 오른쪽에 파란 점을 표시한다. 툴팁과 화면 낭독용 도움말에도 알린다. 목록을 펼칠 때 동시에 네 곳까지 백그라운드에서 읽으며 다른 저장소를 바꾸거나 원격에 접속하지 않는다. 병합 중에 준비된 메시지의 첫 줄이 비어 있으면 커밋 버튼을 켜지 않고, 이전 커밋 수정을 선택하면 수정할 수 없는 이유를 먼저 보여 준다.

목록을 펼쳐 둔 동안 바뀐 내용은 다시 펼쳐야 반영된다. 응답하지 않는 드라이브의 저장소는 점이 늦거나 나오지 않으며, 네 곳 이상이면 다른 저장소의 점도 늦어진다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.34 정식 릴리스 게시 완료

- 게시일 2027-01-01 (KST)
- 태그 및 배포 소스 `3bed10dd3635de4a9bf00837d1e8678f93bb0caf`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.34)
- [Bough-v1.0.34-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.34/Bough-v1.0.34-win-x64.exe) · 104598581바이트 · GitHub digest `sha256:c6a1b16a81a08b3db5358833162d1dd2090085224b390f729da718c97e65f179`
- [Bough-v1.0.34-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.34/Bough-v1.0.34-osx-arm64.app.zip) · 44855021바이트 · GitHub digest `sha256:8bc527f6b85afcc6bdd7a329851d447e64877681a5f9a6a1d8d9dc416320f322`
- [Bough-v1.0.34-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.34/Bough-v1.0.34-osx-x64.app.zip) · 46860556바이트 · GitHub digest `sha256:bca36d02ff3e075e50a1424d87b85b63d84501ad00ac22bb9f4f12425d5982df`

바뀐 파일이 0개인 병합도 로컬 변경의 커밋으로 끝낼 수 있다. 병합 메시지를 지웠으면 Git이 준비한 메시지를 쓴다. 병합이 끝나지 않았다는 안내를 메시지 칸 아래에 표시하고, 병합 중에는 이전 커밋 수정을 끄고 이유를 표시한다. 이전 병합이 끝나지 않았으면 Pull을 멈추고 이유를 알린다. 재배치로 Pull할 때 끝나지 않은 병합을 버리지 않도록 시작 전에 확인해 멈춘다. 커밋을 누른 때와 다른 병합은 끝내지 않는다.

병합을 취소하는 버튼은 없다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.33 정식 릴리스 게시 완료

- 게시일 2026-12-31 (KST)
- 태그 및 배포 소스 `db4e53458e3ccc50e59684ec463acb04995a3f81`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.33)
- [Bough-v1.0.33-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.33/Bough-v1.0.33-win-x64.exe) · 104590389바이트 · GitHub digest `sha256:fdf00d1a3a4fd08d8bc942c31792f4b7a58da43ad4a952d967eaefd89b3323ae`
- [Bough-v1.0.33-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.33/Bough-v1.0.33-osx-arm64.app.zip) · 44854035바이트 · GitHub digest `sha256:c53c58579319f7f561e0a0b0f1c68c568fb202f579341f8d2fcfbf01be21c05d`
- [Bough-v1.0.33-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.33/Bough-v1.0.33-osx-x64.app.zip) · 46862100바이트 · GitHub digest `sha256:1f6c5066f769f621382899137dc20964791907cce23daa4c818f0a93bd47e2d8`

로컬 변경과 Stash의 변경 내용 미리보기가 화면에 보이는 줄만 그린다. 확인한 PC에서 8 MiB에 가까운 변경을 불러오는 시간이 약 10초에서 1초 아래로 줄었고, 줄을 고르거나 스테이징할 때 창이 약 8초씩 멈추지 않는다. 앱이 쓰는 메모리는 최대 3.5GB에서 약 230MB로 줄었다. 1 MiB에 가까운 변경 내용을 자동으로 표시할 때의 2초쯤 멈춤도 없어졌다. 큰 변경 내용을 불러와도 먼저 떠 있던 다른 작업의 오류는 남는다.

Stash 미리보기의 우클릭 메뉴에는 복사만 있고 키보드로 선택을 옮기는 위치가 일부 다르다. 1 MiB 자동 표시 한도와 8 MiB 상한은 그대로다. 서로 다른 이모지가 천 개 넘게 있으면 표시할 때 1초 가까이 멈출 수 있다. 히스토리와 파일 히스토리의 표시는 바꾸지 않았다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.32 정식 릴리스 게시 완료

- 게시일 2026-12-31 (KST)
- 태그 및 배포 소스 `844dc393943d4681a312b89c6e767137dd6ffd8e`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.32)
- [Bough-v1.0.32-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.32/Bough-v1.0.32-win-x64.exe) · 104561717바이트 · GitHub digest `sha256:032f2975050647353504d40d8ac029c34b4ed93a2a13faec16f7e0c732e8f30a`
- [Bough-v1.0.32-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.32/Bough-v1.0.32-osx-arm64.app.zip) · 44836006바이트 · GitHub digest `sha256:054be3516f70a317661e06ce6e72311a37770d416f2346359694eb1ad6ab164b`
- [Bough-v1.0.32-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.32/Bough-v1.0.32-osx-x64.app.zip) · 46844254바이트 · GitHub digest `sha256:b6d142779c3d1d94efe6dd3f8847cab0c65d06eec085479348f6eb94956b2b04`

큰 텍스트 파일을 커밋할 때 쓰지 않는 변경 요약을 만들지 않아 시간이 줄었다. 로컬 변경과 Stash에서 1 MiB를 넘는 변경 내용은 자동으로 그리지 않고 안내와 **변경 내용 불러오기** 버튼을 보여 준다. 8MB 새 텍스트를 스테이징할 때 창이 10초 넘게 멈추던 문제가 없어졌다. 불러오지 못하면 오류와 함께 버튼이 다시 나온다. 8 MiB를 넘으면 그리는 데 드는 메모리 때문에 버튼 없이 안내만 보여 주며, 로컬 변경에서는 파일 단위 스테이징·커밋만 할 수 있다. 큰 변경 내용에서 줄을 고르는 시간을 줄였고, 이름만 바꾼 바이너리는 이름 변경으로 표시한다.

1 MiB에 가까운 변경 내용은 자동으로 표시하는 동안 창이 2초쯤 멈출 수 있다. 8 MiB에 가까운 변경 내용은 확인한 PC에서 불러올 때 약 10초, 줄을 고르거나 스테이징할 때마다 약 8초 멈췄고 메모리를 최대 3.5GB 썼다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로, 실제 창을 띄우지 않고 메인 화면을 메모리에 그려 확인했다. 실제 창, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.31 정식 릴리스 게시 완료

- 게시일 2026-12-31 (KST)
- 태그 및 배포 소스 `5f505647dd15cef23c5272a37ba00f77501c82c9`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.31)
- [Bough-v1.0.31-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.31/Bough-v1.0.31-win-x64.exe) · 104553525바이트 · GitHub digest `sha256:162745fe0bb33223f95f9dec8eb8cf0eed9cb13579e283be51f67601bf023c4d`
- [Bough-v1.0.31-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.31/Bough-v1.0.31-osx-arm64.app.zip) · 44826654바이트 · GitHub digest `sha256:b24b47d946831d3bf3c8bb3f8eba39d0acdbdda2fbcbc52b7a7774c0d64c525f`
- [Bough-v1.0.31-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.31/Bough-v1.0.31-osx-x64.app.zip) · 46846442바이트 · GitHub digest `sha256:533756034235fad3d0d0202187163b0fdd78896be4979a8c559e038e61ccc9e5`

Push·태그 Push·원격 브랜치와 태그 삭제를 기다리는 동안 원격 주소가 바뀌면 실행하지 않고 이유를 알린다. upstream으로 보내는 Push는 upstream이 바뀌어도 멈춘다. 커밋 후 자동 Push는 커밋하는 사이 대상이 바뀌었으면 커밋만 한다. 일반 Push와 자동 Push는 보내기 직전에 주소를 다시 확인하며, 그 뒤 전송을 시작하기까지의 짧은 사이에 바뀐 주소는 알아차리지 못한다. `push.followTags`를 켰어도 브랜치 Push에 현재 저장소의 태그를 함께 보내지 않으며, `push.recurseSubmodules`가 `only`여도 현재 저장소를 보낸다. 태그 전송에 실패하면 태그를 직접 다시 고른다. 여러 서버 중 일부에서만 브랜치가 삭제되면 서버별로 알린다. 읽지 못한 설정 파일은 사본을 만든 뒤에만 덮어쓰고, 업데이트에 실패한 뒤 앱을 다시 열지 못하면 앱 위치를 알림창으로 알린다.

서브모듈도 함께 보내도록 설정한 경우의 [알려진 제한](../Design/RemoteAndStash.md#push)이 두 가지 있다. 보낼 서브모듈 커밋이 있으면 자동 Push가 실패하므로 서브모듈 저장소에서 먼저 Push해야 하고(detached HEAD이면 새 브랜치를 만든 뒤), `push.followTags`도 켰으면 서브모듈 저장소의 태그가 함께 올라간다. 게시한 뒤 릴리스 설명에서 Push 대상 보장, upstream 변경 확인의 범위, 자동 Push 실패 때의 안내, LFS 파일 전송에 관한 문구를 바로잡았다. 배포 파일은 바꾸지 않았다.

세 플랫폼의 배포 파일을 제작했다. 이 버전 소스의 Windows 개발 빌드를 임시 저장소와 격리된 설정으로 실행해, 창 없는 확인과 실제 창에서 고친 내용과 기존 동작을 확인했다. 로그인이 필요한 실제 원격, 업데이트 실패 때의 실제 알림창, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.30 정식 릴리스 게시 완료

- 게시일 2026-12-30 (KST)
- 태그 및 배포 소스 `d230d539d1d22cff4c3ce59a9d353bceb55a3e4a`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.30)
- [Bough-v1.0.30-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.30/Bough-v1.0.30-win-x64.exe) · 104528949바이트 · GitHub digest `sha256:e5ab6731525e88f8362f06b629f22c18d4d56e22438d57df8c2d550f6c1c02fc`
- [Bough-v1.0.30-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.30/Bough-v1.0.30-osx-arm64.app.zip) · 44814158바이트 · GitHub digest `sha256:65d94cd0414f626567ac87c69006ff03deac29f68c2943199ada02b00733c455`
- [Bough-v1.0.30-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.30/Bough-v1.0.30-osx-x64.app.zip) · 46833335바이트 · GitHub digest `sha256:8b88ba82f47b92ee72bac5e227683b4dda57cd433470a5c0a76d86229300075d`

Git을 도중에 끝낼 때 딸린 프로그램까지 한꺼번에 종료해 `git`·`sh` 오류 창(0xc0000142)이 뜨지 않는다. Windows가 이 방식을 허용하지 않으면 이전 방식으로 종료하므로 오류 창이 뜰 수 있다. 종료 대상은 프로세스 번호뿐 아니라 부모와 시작 시각까지 확인해 고른다. 전체 코드 검수에서 찾은 문제도 함께 고쳤다. 읽지 못한 설정 파일을 보존하고, Reset 확인이 diff 프로그램 설정과 관계없이 내용 변경을 알아차린다. 첫 충돌 파일이 텍스트가 아니어도 다른 파일을 해결할 수 있고, `+` 메뉴의 브랜치·태그는 메뉴를 열 때 본 커밋에 만든다. 뒤이은 작업이나 저장소 전환에 가려지던 실패와 실행하지 않은 이유를 화면에 남긴다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 이 버전 소스의 Windows 개발 빌드에서 고친 내용과 기존 동작을 확인했다. 업데이트 실패 처리는 시험용 프로그램으로만 확인했다. 커밋의 파일을 다른 이름으로 저장하는 동작, 실제 원격 로그인 도중의 취소, 배포 파일 실행, macOS 실행, 실제 업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.29 정식 릴리스 게시 완료

- 게시일 2026-12-29 (KST)
- 태그 및 배포 소스 `00595e699643df34d1123f7fb8ba7de58ed25678`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.29)
- [Bough-v1.0.29-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.29/Bough-v1.0.29-win-x64.exe) · 104479797바이트 · GitHub digest `sha256:16f144c4bede7ec44b4a2256ce28e07504bcb7c09e8fd9ce712397073704bffd`
- [Bough-v1.0.29-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.29/Bough-v1.0.29-osx-arm64.app.zip) · 44789286바이트 · GitHub digest `sha256:e32adefc7f5144cb6d2b22f8672ecae1fe7514ef9175906eeac1ac67a0e78fdc`
- [Bough-v1.0.29-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.29/Bough-v1.0.29-osx-x64.app.zip) · 46801554바이트 · GitHub digest `sha256:ddd7e57abf9b76de68e3f3f49ae9b7edae729a7d0c9afe34c1fabe556a51bf33`

브랜치·커밋 전환, Pull(빠른 전진·Merge·Rebase), 커밋 되돌리기가 Git에 등록되지 않은 내 파일을 덮어쓰거나 지우게 되면 실행하지 않고 이름을 알린다. 심볼릭 링크와 정션은 링크 자체를 보호하며 Stash 적용에도 같은 기준을 쓴다. 덮어쓸 파일을 확인하지 못하면 Pull을 진행하지 않는다. 대소문자만 바꾼 이름 변경을 보관한 Stash를 적용해도 두 이름이 함께 등록되지 않고, 이전 이름의 정리만 실패하면 적용 실패와 구분해 알린다. Stash 적용 전 확인은 화면 스레드 밖에서 실행한다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 이전 소스의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.28 정식 릴리스 게시 완료

- 게시일 2026-12-29 (KST)
- 태그 및 배포 소스 `fd3cc2cd5cebc62e3d5889189589c8f5665dfcb5`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.28)
- [Bough-v1.0.28-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.28/Bough-v1.0.28-win-x64.exe) · 104451125바이트 · GitHub digest `sha256:77c0f2234c397a7d5adc6f8d7c2c0fec460c7f2dd1185efa41ee47b22ecee8bb`
- [Bough-v1.0.28-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.28/Bough-v1.0.28-osx-arm64.app.zip) · 44772519바이트 · GitHub digest `sha256:3c7c51476960261467f2d130be691a82a39676ac58f81457b2e620f51fde77be`
- [Bough-v1.0.28-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.28/Bough-v1.0.28-osx-x64.app.zip) · 46790440바이트 · GitHub digest `sha256:6422c07b812da21dc24c73c2df0da854a0d8c25d137dbecccd9fbb619bff17ed`

Stash가 만들 파일의 자리에 무시된 파일이나 그런 파일이 든 폴더가 있으면 덮어쓰지 않도록 적용을 시작하지 않고 이름을 알린다. 대소문자만 다른 경로도 저장소 설정에 따라 같은 파일로 본다. 새 파일이 든 Stash가 수정 중인 파일과 겹치거나 Stash가 지우는 파일의 자리에 다른 파일이 있으면 일부만 적용되지 않도록 시작하지 않는다. 충돌을 해결한 뒤에도 Stash 목록·미리보기 읽기 오류는 남긴다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 이전 소스의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.27 정식 릴리스 게시 완료

- 게시일 2026-12-29 (KST)
- 태그 및 배포 소스 `d7c5049ac7c8d36cc0bf3f3daf5f8a124c35b986`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.27)
- [Bough-v1.0.27-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.27/Bough-v1.0.27-win-x64.exe) · 104442933바이트 · GitHub digest `sha256:befce432fde71b7779687da80003587bf79835220e5184c10681c1800d27d171`
- [Bough-v1.0.27-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.27/Bough-v1.0.27-osx-arm64.app.zip) · 44768758바이트 · GitHub digest `sha256:c1c47729b567aac292fba998631c3b5590cad6fac6e50e88296594ed63b28362`
- [Bough-v1.0.27-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.27/Bough-v1.0.27-osx-x64.app.zip) · 46786445바이트 · GitHub digest `sha256:63737f07ff2b4136fc1c9b335434b18a5390ba9e815ac8ca8bf594a159ae1fa0`

왼쪽 하단 메시지를 자르지 않고 모두 표시하고 오류를 배경색과 닫기 버튼으로 구분한다. 닫으면 오류만 지우고 작업 결과는 남긴다. 다른 작업 폴더에서 열린 브랜치로 전환하지 못한 이유와 그 경로를 알린다. 서브모듈이 바뀐 저장소에서도 나머지 변경을 보관하고, 보관된 것이 없으면 실패로 알린다. Stash 적용이 충돌·겹치는 변경·새 파일 자리의 기존 파일이나 폴더 때문에 끝나지 않으면 이유와 항목 이름을 알리며, 새 파일 자리가 비어 있지 않으면 일부만 적용되지 않도록 시작하지 않는다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 이전 소스의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.26 정식 릴리스 게시 완료

- 게시일 2026-12-28 (KST)
- 태그 및 배포 소스 `d79083108d7cf155c43ccd408be08decb2a897b0`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.26)
- [Bough-v1.0.26-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.26/Bough-v1.0.26-win-x64.exe) · 104422453바이트 · GitHub digest `sha256:cdda4df228fb40fdb08910f485a35a46008a41ef45bada9b1661defa9cb37bc0`
- [Bough-v1.0.26-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.26/Bough-v1.0.26-osx-arm64.app.zip) · 44755316바이트 · GitHub digest `sha256:fdc00120c3dce940daac9a28117627f57fd7bc83043081619ff724d3d391afb3`
- [Bough-v1.0.26-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.26/Bough-v1.0.26-osx-x64.app.zip) · 46769815바이트 · GitHub digest `sha256:046a41e68c451af226ea7198dcb6df156474f7da07221ec15f208529c80b10a9`

참조 트리의 태그와 태그 Push 후보를 최신 버전이 위에 오도록 내림차순으로 표시한다. 숫자는 값으로 비교하고 하이픈이 붙은 버전은 정식 버전 아래에 둔다. 같은 커밋이 여러 번 등록된 Stash에서 하나를 Drop·Pop하거나 외부에서 지워도 남은 항목을 대신 선택하지 않는다. Stash 목록의 순번 계산이 항목마다 전체 목록을 다시 훑지 않게 했다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 v1.0.25의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.25 정식 릴리스 게시 완료

- 게시일 2026-12-28 (KST)
- 태그 및 배포 소스 `6b28569a8d323a0103ef2da1b8db52ee25f34de6`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.25)
- [Bough-v1.0.25-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.25/Bough-v1.0.25-win-x64.exe) · 104418357바이트 · GitHub digest `sha256:31ee2180e0397b9662aa85bc5f149afe1e232d4a4f7acc4b6c26be07d9fe82e3`
- [Bough-v1.0.25-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.25/Bough-v1.0.25-osx-arm64.app.zip) · 44753236바이트 · GitHub digest `sha256:a28c31aa380206e9523352b401be8b53e3efd9b5506c644465de5189e70aa121`
- [Bough-v1.0.25-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.25/Bough-v1.0.25-osx-x64.app.zip) · 46767246바이트 · GitHub digest `sha256:f5e9819d5aacb218690e9d5f6d136283d67df584a8ad5755cae31a4354023e1a`

v1.0.24 이후의 수정을 모았다. 참조 트리에서 누른 Stash를 목록을 읽기 전에 바로 선택해, 누른 직후의 Apply가 이전에 선택한 Stash에 적용되지 않는다. 같은 커밋이 여러 번 등록된 Stash도 누른 항목을 구분하고, 새로 고침이나 Stash 작업으로 중단된 미리보기는 다시 읽는다. 설정에서 지우거나 고친 GitHub 계정 이름과 충돌 스테이징·일괄 적용의 실패 이유를 새로 고침 뒤에도 유지한다. 하단의 작업 결과와 오류는 언어를 바꾸면 새 언어로 표시한다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 v1.0.24의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 동작을 확인했다. GitHub 계정 목록은 실제 계정 대신 시험용 명령으로 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.24 정식 릴리스 게시 완료

- 게시일 2026-12-28 (KST)
- 태그 및 배포 소스 `db2297c67881fcbe301ced6dc0795bbfaec87263`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.24)
- [Bough-v1.0.24-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.24/Bough-v1.0.24-win-x64.exe) · 104414261바이트 · GitHub digest `sha256:12b15892507f9a63e5741a4eac2670b1044c474ec50a7dc4127ee3d3984f0949`
- [Bough-v1.0.24-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.24/Bough-v1.0.24-osx-arm64.app.zip) · 44756308바이트 · GitHub digest `sha256:83c3fe51b79ef90c1f8f582ab7f7caa337d1bb78537b5e30509d466fd7b548cc`
- [Bough-v1.0.24-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.24/Bough-v1.0.24-osx-x64.app.zip) · 46760798바이트 · GitHub digest `sha256:31b3f78bf58760f129d6fe426bca2c56378a118564da94b3f483f34afb156bb5`

v1.0.23 이후의 수정을 모았다. 같은 저장소의 새로 고침이 겹쳐도 브랜치·태그 작업과 되돌리기의 결과, 설정 화면의 입력과 진행 중인 로그인을 유지한다. 새로 고침 중의 커밋과 Amend를 받고, 충돌 스테이징·브랜치 초기화·커밋 체크아웃 뒤에 새로 고침이 막히던 문제를 고쳤다. 새로 고침에서 읽지 못한 영역의 오류를 모두 하단에 표시하고, 읽지 못한 히스토리와 커밋 상세는 다음 새로 고침에서 다시 읽는다. Stash 작업, 커밋 후 자동 Push, 태그·Stash 선택도 같은 기준으로 바꿨으나 v1.0.23에서 문제가 재현되지 않아 릴리스 설명에는 넣지 않았다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 v1.0.23 등 이전 소스의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 동작을 확인했다. GitHub 로그인은 실제 계정 대신 시험용 명령으로 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.
## v1.0.23 정식 릴리스 게시 완료

- 게시일 2026-12-28 (KST)
- 태그 및 배포 소스 `a50ae4d5b4354b6e349c716a5c38de2eabe8c7be`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.23)
- [Bough-v1.0.23-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.23/Bough-v1.0.23-win-x64.exe) · 104406069바이트 · GitHub digest `sha256:27a96591093267273686a8f6259a74d4930e15ba2163439e68e3111b98761842`
- [Bough-v1.0.23-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.23/Bough-v1.0.23-osx-arm64.app.zip) · 44749077바이트 · GitHub digest `sha256:83389116fd64bfe84271ec123dc23d6a44459f73ac1d8ebdd91f90f70bc3e2c8`
- [Bough-v1.0.23-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.23/Bough-v1.0.23-osx-x64.app.zip) · 46752990바이트 · GitHub digest `sha256:e2dfb97df2a60b13fa268823bcc926752b97449604df06a523c9300176f31acb`

브랜치 전환·만들기는 끝났지만 화면을 읽지 못한 경우에도, 이후 새로 고침이 성공하면 작업 결과만 남긴다. v1.0.22는 이 경우에 실패 안내가 계속 남아 릴리스 설명과 달랐다. 작업 결과를 보여 주는 동안 새로 고침이 실패하면 새 오류를 앞에, 결과를 뒤에 함께 표시한다. 새로 고침 성공 여부는 이번 조회에서 새로 생긴 오류만 보고 판단하고, 읽지 못한 히스토리는 다른 화면을 보고 있어도 다시 읽는다. 태그 Push 결과도 새로 고침 뒤에 유지하며 언어를 바꾸면 번역을 갱신한다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 v1.0.22 소스의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.22 정식 릴리스 게시 완료

- 게시일 2026-12-28 (KST)
- 태그 및 배포 소스 `89570c8320df6e9775f6a6d38e39fdf17db71083`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.22)
- [Bough-v1.0.22-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.22/Bough-v1.0.22-win-x64.exe) · 104401973바이트 · GitHub digest `sha256:11f27c4f06216f0564f87cf88a39edcecb52ee3e342eef8f839a3310bc1fcf0d`
- [Bough-v1.0.22-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.22/Bough-v1.0.22-osx-arm64.app.zip) · 44748339바이트 · GitHub digest `sha256:4d2652facdaedf0bd4c7a69bcfffd4f138e48ec5f72cb4ea45fedd282d33bae1`
- [Bough-v1.0.22-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.22/Bough-v1.0.22-osx-x64.app.zip) · 46756482바이트 · GitHub digest `sha256:59cc0e1018b7a7434bda8210ef8069f4917362ef2aabd4f80ab8df261cef24b9`

커밋 되돌리기·브랜치 초기화·브랜치와 태그 만들기·파일 복원의 성공 안내를 새로 고침 뒤에도 유지한다. 왼쪽 참조 목록에서 실행한 전환·만들기·이름 변경·삭제의 결과도 같다. 작업은 끝났지만 화면을 다시 읽지 못했을 때는 이유를 함께 표시하고, 이후 새로 고침이 성공하면 작업 결과만 남긴다. Stash 목록을 모두 읽은 뒤 참조 트리에 한 번만 반영하고, 참조를 읽지 못해도 Stash 목록을 표시한다. 커밋 상세나 파일 diff를 읽는 중에 새로 고치면 불러오는 중 표시가 남거나 내용이 비던 문제를 고쳤다. 닫기를 기다릴 때 커밋 상세 조회의 진행과 오류도 확인한다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소에서 이 버전 소스의 Windows 개발 빌드로 위 변경과 되돌리기 계속·중단, 기존 자동 Push·복제·닫기 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.21 정식 릴리스 게시 완료

- 게시일 2026-12-27 (KST)
- 태그 및 배포 소스 `59963c27f153633dd467b279a0518a0c35179260`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.21)
- [Bough-v1.0.21-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.21/Bough-v1.0.21-win-x64.exe) · 104393781바이트 · GitHub digest `sha256:dcac1d88c57c078f6870c9d9d298fea960bc76312ffaa417a86eab079b602017`
- [Bough-v1.0.21-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.21/Bough-v1.0.21-osx-arm64.app.zip) · 44738161바이트 · GitHub digest `sha256:8b4bc3a6e35dc75338ef957d9a725dcc5301d9cb9b72ac1ac2f14b8c069c1f3f`
- [Bough-v1.0.21-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.21/Bough-v1.0.21-osx-x64.app.zip) · 46761828바이트 · GitHub digest `sha256:9ee79fc1d15c6815354e63872bd1a5b15945169403babf2d44109de43df7efef`

저장소를 열면 파일 상태를 읽은 뒤 백그라운드에서 Stash 목록을 한 번 읽어 참조 트리에 표시한다. 읽기 전이나 읽기에 실패했을 때는 빈 안내를 숨긴다. 닫기를 기다리는 동안 생긴 오류는 모든 화면에서 확인하고, 오류가 생기면 창을 유지한다. v1.0.20은 Stash 오류를 확인하지 않아 오류를 보여 주지 않고 닫힐 수 있었다. 커밋 되돌리기가 성공한 뒤 내부 오류 문구가 잠깐 나오던 문제도 고쳤다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 v1.0.20 소스의 Windows 개발 빌드에서 위 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것과 기존 자동 Push·복제·닫기 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.20 정식 릴리스 게시 완료

- 게시일 2026-12-27 (KST)
- 태그 및 배포 소스 `f8e027a275800f10564853fcdd110230e8d369ac`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.20)
- [Bough-v1.0.20-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.20/Bough-v1.0.20-win-x64.exe) · 104389685바이트 · GitHub digest `sha256:dc5e877330e36b8b25c1c8e89c9bef195c82acb19086f4fa82c56a41677c0f5a`
- [Bough-v1.0.20-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.20/Bough-v1.0.20-osx-arm64.app.zip) · 44734955바이트 · GitHub digest `sha256:eccfba5e54f1e47bd60d6973b2b1b9c2b03fb34abee00372aa46fe331636baef`
- [Bough-v1.0.20-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.20/Bough-v1.0.20-osx-x64.app.zip) · 46750154바이트 · GitHub digest `sha256:f8f6077bb7907c39ae9ed71446683feeb21a7b529d6ad9a64a6f54e566bec842`

커밋 후 자동 Push가 확인한 커밋만 보내도록 커밋 해시를 지정한다. v1.0.19는 브랜치 이름을 넘겨, 확인 직후 다른 Git 작업이 브랜치를 옮기면 새 커밋까지 함께 나갈 수 있었다. 기다리는 동안 브랜치가 바뀌어 보낼 커밋이 없어져도 이유를 안내한다. 작업 중에 메인 창을 닫으면 왼쪽 하단에 안내하고 작업이 끝난 뒤 자동으로 닫는다. README 화면 이미지 다섯 장을 최신 UI로 바꿨다.

세 플랫폼의 배포 파일을 제작했다. 격리된 프로필과 데모 저장소로 v1.0.19 소스의 Windows 개발 빌드에서 위 세 문제를 재현하고, 이 버전 소스의 개발 빌드에서 해결된 것을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.19 정식 릴리스 게시 완료

- 게시일 2026-12-27 (KST)
- 태그 및 배포 소스 `f151e916f67cd7387b355d39d16216162dabf33e`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.19)
- [Bough-v1.0.19-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.19/Bough-v1.0.19-win-x64.exe) · 104385589바이트 · GitHub digest `sha256:98ae26a1bdeb436cb38b41ef615ad07c82d5d2926913a4daa7833b9e8cb000fa`
- [Bough-v1.0.19-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.19/Bough-v1.0.19-osx-arm64.app.zip) · 44734338바이트 · GitHub digest `sha256:06432639942987b3e4d83f65a32b09a7930c727097bc18f9495a7149c5cc67d8`
- [Bough-v1.0.19-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.19/Bough-v1.0.19-osx-x64.app.zip) · 46745705바이트 · GitHub digest `sha256:00d5d45f51e2010ea22b18f97f42008685eb6f0a27f2f31b149128393c2815cb`

설정의 일반 탭에 **커밋 후 자동 Push**를 추가했다. 기본값은 꺼짐이며 켜면 로컬 변경에서 커밋한 뒤 현재 브랜치를 upstream으로 보낸다. 실행 직전에 브랜치의 끝 커밋을 다시 확인하고, 그사이 다른 커밋이 생겼으면 보내지 않는다. 화면 전반의 간격과 정렬, 좁은 창의 줄바꿈을 정리했고 복제 결과를 하단 버튼 위에 고정했다.

세 플랫폼의 배포 파일을 제작했다. 같은 소스의 Windows 개발 빌드를 격리된 프로필과 데모 저장소로 실행해 한국어·영어와 밝음·어두움 화면, 최소 창 크기, 자동 Push의 성공·중단·거부·upstream 없음·원격 없음 동작을 확인했다. 배포 파일 실행·macOS 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.18 정식 릴리스 게시 완료

- 게시일 2026-12-24 (KST)
- 태그 및 배포 소스 `b50c03267275427ad38ba3b3af712a197c4621ac`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.18)
- [Bough-v1.0.18-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.18/Bough-v1.0.18-win-x64.exe) · 104369205바이트 · GitHub digest `sha256:4d2374a3304c0a3c821ff680f0a35f0ba3bb3a75d05914dff0d8b2980c922437`
- [Bough-v1.0.18-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.18/Bough-v1.0.18-osx-arm64.app.zip) · 44728032바이트 · GitHub digest `sha256:b2bf8a362c93dc0bb3354979b18ce6876636cf257b5655bb35416ceeaa611098`
- [Bough-v1.0.18-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.18/Bough-v1.0.18-osx-x64.app.zip) · 46733717바이트 · GitHub digest `sha256:374de6b501750a3712a2b360bc50e7936f4f054c7631f45d3fe25071853d0844`

히스토리와 파일 히스토리의 diff에서 여러 줄을 드래그로 선택해 복사할 수 있다. 복사한 텍스트에는 줄 번호를 넣지 않으며 선택은 파일 하나의 diff 안에서만 이어진다. 히스토리 diff의 줄 간격은 로컬 변경 화면과 같은 22px로 넓혔다.

세 플랫폼의 배포 파일을 제작했다. 별도 테스트·앱 실행·실제 드래그 선택과 복사·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.17 정식 릴리스 게시 완료

- 게시일 2026-12-16 (KST)
- 태그 및 배포 소스 `b7c9dafe6b25c8521e5656d35739307d798118c0`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.17)
- [Bough-v1.0.17-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.17/Bough-v1.0.17-win-x64.exe) · 104365109바이트 · GitHub digest `sha256:5221428b0d3a10eb479e396725456416524365fe07f66cf8f67bead8fc271034`
- [Bough-v1.0.17-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.17/Bough-v1.0.17-osx-arm64.app.zip) · 44727005바이트 · GitHub digest `sha256:1eda13d5fee5382bbaced3e847606a9b8df5c579e2fa1dcc4e09de36134e8b58`
- [Bough-v1.0.17-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.17/Bough-v1.0.17-osx-x64.app.zip) · 46734867바이트 · GitHub digest `sha256:46b91cd0dd0918bee2d03fada4ec7565567e24291e12326b0f09ac3b2c034953`

상위 저장소만 먼저 Pull한 뒤 **서브모듈까지**로 다시 Pull하면 여러 단계 뒤처진 하위 커밋도 같은 경로의 과거 지정 이력에서 찾는다. 이 경우 하위 저장소가 깨끗한 detached HEAD 상태이고 현재 커밋이 지정 커밋의 조상일 때만 갱신한다.

세 플랫폼의 배포 파일을 제작했다. 별도 테스트·앱 실행·실제 서브모듈 Pull·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.16 정식 릴리스 게시 완료

- 게시일 2026-12-14 (KST)
- 태그 및 배포 소스 `0b736192c02f6f2f97bd6a5ee635e73d2d6531ed`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.16)
- [Bough-v1.0.16-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.16/Bough-v1.0.16-win-x64.exe) · 104361013바이트 · GitHub digest `sha256:8718d8b3a50659d77dcc42a4492603037e143505d0779d05664429fd12753365`
- [Bough-v1.0.16-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.16/Bough-v1.0.16-osx-arm64.app.zip) · 44725149바이트 · GitHub digest `sha256:5cd2687cf59f774691680b0110f65369f221859fa4bf9fdc4f7bac55649b6d11`
- [Bough-v1.0.16-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.16/Bough-v1.0.16-osx-x64.app.zip) · 46733008바이트 · GitHub digest `sha256:a22aedcd64a1b4c3c6d41602933887f51b74bab7523eb328f84784dd059e46fb`

저장소의 Excel→JSON 및 JSON→C# 변환 도구를 갱신했다. C# 생성 설정에 `Definition` 클래스 이름 접미사를 추가했다.

세 플랫폼의 배포 파일을 제작했다. 별도 테스트·앱 실행·업데이트 설치는 확인하지 않았다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.15 정식 릴리스 게시 완료

- 게시일 2026-12-06 (KST)
- 태그 및 배포 소스 `8e45edbd89e2158f599aa34c8beb3961a533a241`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.15)
- [Bough-v1.0.15-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.15/Bough-v1.0.15-win-x64.exe) · 104340533바이트 · GitHub digest `sha256:7e25fd8a18810dafb6cb588103f50c3944ae05571629f12a64e461c9b4cb4756`
- [Bough-v1.0.15-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.15/Bough-v1.0.15-osx-arm64.app.zip) · 44709721바이트 · GitHub digest `sha256:26d1bacfa162d2d6012300dee2f0fd46f6af6e78ebdb215d8ee9f5d193cdf63b`
- [Bough-v1.0.15-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.15/Bough-v1.0.15-osx-x64.app.zip) · 46694705바이트 · GitHub digest `sha256:1291134e6b93501c0d0435e39ada5cde79a9bce7efcf8af7ee2984ac23fd7712`

자동 원격 확인에 실패하면 Pull·Push 배지와 오른쪽 커밋 수를 숨긴다. 수동 Fetch를 안내하고 같은 upstream의 갱신된 상태를 적용한 뒤 커밋 수를 다시 표시한다.

세 플랫폼의 배포 파일을 제작했다. 별도 테스트·앱 실행·원격 작업·업데이트 설치 확인은 미실시다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.14 정식 릴리스 게시 완료

- 게시일 2026-12-04 (KST)
- 태그 및 배포 소스 `170955d2d103fb929772af49424258d512f1ba82`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.14)
- [Bough-v1.0.14-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.14/Bough-v1.0.14-win-x64.exe) · 104340533바이트 · GitHub digest `sha256:f10e7c7ec96eab695f870fe883fc2e52dcf9334dca49b8fb653d29d0a955a4c7`
- [Bough-v1.0.14-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.14/Bough-v1.0.14-osx-arm64.app.zip) · 44710763바이트 · GitHub digest `sha256:ade84c381934d5572ee930b8a7267b21cd1b1d128d8c47ca6cd1d35d4bd53969`
- [Bough-v1.0.14-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.14/Bough-v1.0.14-osx-x64.app.zip) · 46691019바이트 · GitHub digest `sha256:5d2bf6e655abb6d3fd87f8d59d6bdd705d950d3c5adae1720c60b8607baa1f6f`

툴바의 Pull 버튼은 받을 커밋 수를, Push 버튼은 보낼 커밋 수를 표시한다. 0개이거나 확인할 수 없는 경우 배지를 숨긴다.

세 플랫폼의 배포 파일을 제작했다. 별도 테스트·앱 실행·업데이트 설치 확인은 미실시다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.13 정식 릴리스 게시 완료

- 게시일 2026-11-27 (KST)
- 태그 및 배포 소스 `b072a9ead7d700f45f59f86d8cd3ce2f41d031f3`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.13)
- [Bough-v1.0.13-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.13/Bough-v1.0.13-win-x64.exe) · 104336437바이트 · GitHub digest `sha256:01491e01987e5933423d3c8102fbf7ee1e5ee7876a36b48f6f5d0c2a2dc5f75b`
- [Bough-v1.0.13-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.13/Bough-v1.0.13-osx-arm64.app.zip) · 44711054바이트 · GitHub digest `sha256:01941c430d0a70b1651135e9ef2802b8b99bed96956508cbf7782645eff6eeb0`
- [Bough-v1.0.13-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.13/Bough-v1.0.13-osx-x64.app.zip) · 46690678바이트 · GitHub digest `sha256:ca5d365f428e8932963fced46e961e802fcad80190a22c7e13eedebc8c3805c6`

히스토리의 커밋 정보와 변경 파일을 하나의 상세 화면에 배치했다. 현재 경로와 이름 변경 전 경로로 파일을 검색한다. 파일별 diff와 파일 메뉴는 같은 목록에서 열고, 전체 펼치기와 접기는 현재 검색 결과에 적용한다.

세 플랫폼의 배포 파일은 커밋 내용을 별도 소스 폴더에 풀어 제작했다. 별도 테스트·앱 실행·업데이트 설치 확인은 미실시다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.12 정식 릴리스 게시 완료

- 게시일 2026-11-22 (KST)
- 태그 및 배포 소스 `bd3b952805211e1eed1928cf3e8177bdccfee36f`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.12)
- [Bough-v1.0.12-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.12/Bough-v1.0.12-win-x64.exe) · 104027701바이트 · GitHub digest `sha256:a7295b74648e4cca74551ce684d5c8fc3948a4d2306644d47bbbc0ca6a20db4d`
- [Bough-v1.0.12-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.12/Bough-v1.0.12-osx-arm64.app.zip) · 44377497바이트 · GitHub digest `sha256:12e9d2501566fb4cfb996fc805f1d613f4ca824dd14d9d9b342eae2b6bfd0b51`
- [Bough-v1.0.12-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.12/Bough-v1.0.12-osx-x64.app.zip) · 46381964바이트 · GitHub digest `sha256:e0dabc8b2e5dde0f92356d7bf5e063c9955acbfef16b745495151d2ac2221ab2`

설정의 일반 탭에 기본 Pull 범위를 추가했다. Pull 버튼은 저장한 방식과 범위로 실행하고, 메뉴에서 이번 작업의 범위와 방식을 고를 수 있다. 서브모듈을 포함하면 상위 Pull 뒤 지정 커밋으로 맞출 수 있는 초기화된 서브모듈을 갱신하고, 건너뛴 항목과 실패를 결과에 표시한다.

세 플랫폼의 배포 파일을 제작했다. 별도 테스트·앱 실행·실제 Pull·업데이트 설치 확인은 미실시다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.11 정식 릴리스 게시 완료

- 게시일 2026-11-20 (KST)
- 태그 커밋 `8cd92c1e5af926d35cef35f8bc74cffeb4208837`
- 배포 파일 소스 `82ceb68f5ed413f7204e967b7c307a7f6e004835`
- Windows x64 자체 포함 EXE, macOS Apple Silicon·Intel 자체 포함 앱 ZIP
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.11)
- [Bough-v1.0.11-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.11/Bough-v1.0.11-win-x64.exe) · 103986741바이트 · GitHub digest `sha256:266b3fbd49319b83ed9fdd35c113735462455bd600837db0edad7f6d94ed91da`
- [Bough-v1.0.11-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.11/Bough-v1.0.11-osx-arm64.app.zip) · 44362419바이트 · GitHub digest `sha256:e789998a85484c84f3b6a1358e5ce1ff290568eb1a5ca8670ce12625f1bc769a`
- [Bough-v1.0.11-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.11/Bough-v1.0.11-osx-x64.app.zip) · 46359553바이트 · GitHub digest `sha256:8cc49a04e0d483ad0f64f822f12c48d76429c10f0f961f2518ea74596a426107`

설정은 일반·Git·앱 업데이트 세 탭으로 구성한다. 기본 Pull과 원격 변경 자동 확인은 일반에 있다. Git 탭에서 실행 파일, 커밋 작성자, 원격 주소와 인증을 한 화면에서 볼 수 있다.

원격 카드에 공통 주소를 한 번 표시한다. 별도 pushurl과 재작성 출처가 있으면 원격 주소 상세에서 확인할 수 있다. 공용 Git 설정에 직접 지정된 단일 pushurl은 제거 후 대상이 확실할 때 변경 전후를 확인하고 제거할 수 있다.

세 플랫폼의 배포 파일을 제작했다. 별도 테스트·앱 실행·자동 업데이트 설치 확인은 미실시다. macOS 파일은 Developer ID 서명·Apple 공증 없이 게시했다.

## v1.0.10 정식 릴리스 게시 완료

- 생성·배포일: 2026-11-15 (KST)
- 소스 커밋: `645583d8a3d1dfa02c18f0a3a5b86d3d2514c537`
- 대상: Windows x64 자체 포함 exe, macOS arm64/x64 자체 포함 `.app.zip`
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.10)
- [Bough-v1.0.10-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.10/Bough-v1.0.10-win-x64.exe): 103945781바이트; GitHub digest `sha256:19bcc21897c7679f44818a4ae4f05b6405fb3a088ab04637782cff032e344329`
- [Bough-v1.0.10-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.10/Bough-v1.0.10-osx-arm64.app.zip): 44358374바이트; GitHub digest `sha256:10e26b924f32b874ee2034c496e13eff103b7f58fb943ea25333b9c34ee44120`
- [Bough-v1.0.10-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.10/Bough-v1.0.10-osx-x64.app.zip): 46338781바이트; GitHub digest `sha256:10c7b32a22d9f527f3f142c98692c13d3df6759533f1c5f3e448e880c11a81e1`

충돌 일괄 제거에 적용 범위와 파일 삭제 가능성 확인을 추가했다. 개별 구간 선택으로 직접 편집을 덮기 전에 확인한다. 저장·스테이징 시 경로를 문자 그대로 지정하고 인덱스·작업 파일 변경을 다시 확인한다. 파일 변경 후 스테이징에 실패하면 원래 오류와 파일 상태를 표시하고, 일괄 처리 후에도 현재 파일이 미해결이면 기존 구간 탐색을 유지한다.

같은 소스의 격리된 Windows 개발 빌드에서 일반 텍스트 병합 충돌 버튼 11개와 인덱스 잠금으로 스테이징이 실패한 뒤의 구간 탐색을 확인했다. 게시용 파일은 플랫폼별 dotnet publish로 만들었다. 리베이스·삭제/수정 충돌, 게시 파일 실행·업데이트 설치/복원은 이번 확인에 포함되지 않았다. Mac Developer ID 서명·Apple 공증은 없다. 크기·digest는 GitHub 게시 메타데이터다.

## v1.0.9 정식 릴리스 게시 완료

- 생성·배포일: 2026-11-05 (KST)
- 소스 커밋: `e95645c1932082931b69e027ca9dade352f7d3f4`
- 대상: Windows x64 자체 포함 exe, macOS arm64/x64 자체 포함 `.app.zip`
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.9)
- [Bough-v1.0.9-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.9/Bough-v1.0.9-win-x64.exe): 103933481바이트; GitHub digest `sha256:5e0ffce47cd6167a97c03b9bafb67fa5465e7459f00e29db744ba0f4db73508e`
- [Bough-v1.0.9-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.9/Bough-v1.0.9-osx-arm64.app.zip): 44353798바이트; GitHub digest `sha256:0dadc2e4a3aff1d38710d4799f9ed6110d91c1cc37f6d05fd06665594a5c0c17`
- [Bough-v1.0.9-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.9/Bough-v1.0.9-osx-x64.app.zip): 46338062바이트; GitHub digest `sha256:7ee235ddf469dcb890d09f9c8404fba6a44cf9b057acd0e9004d65635153c3a2`

원격 동기화 상태를 보낼·받을 커밋 수로 풀어 14px 강조 글씨로 표시하고 좁은 폭에서 줄바꿈한다. 별도 원격 작업 세션의 최종 결과를 현재 메인 툴바에 전달하며 성공·부분 성공·취소·후속 조회 실패를 구분한다. 결과는 다음 수동 요청 또는 저장소 전환 때 해제하며, 늦은 자동 조회가 현재 수동 결과를 덮지 않도록 연결했다.

Stash 목록·서브모듈 헤더에 16px 단색 벡터 아이콘을 연결했다. Stash 삭제 확인은 고정 너비·동일 비율 열을 자연 폭의 버튼 행으로 바꾸고 글자를 한 줄로 유지한다. 좁은 폭에서는 버튼 전체를 다음 줄로 배치한다. 기존 명령·삭제 확인·지역화·접근성과 위험 스타일은 유지했다.

위 소스를 Version 1.0.9 및 SourceCommit/RepositoryCommit/SourceRevisionId에 고정해 플랫폼별 dotnet publish로 제작했다. Mac ZIP의 앱 번들·버전·실행 권한·기존 분기 아이콘을 포함한다. 별도 .NET 설치는 필요 없고 Git은 별도로 설치한다. 기존 Windows/Mac 업데이트와 이전 릴리스는 보존했다.

Mac Developer ID 서명·Apple 공증은 없으며 보안 정책에 따라 실행이 차단될 수 있다. 배포 파일 제작 외 별도 테스트·앱/UI 실행·실제 원격 Git·Windows/Mac 업데이트 설치·복원 검증은 수행하지 않았다. 크기와 digest는 GitHub 게시 메타데이터이며 로컬 해시 비교 결과가 아니다. 한영 설명과 세 파일을 draft에 업로드한 뒤 정식으로 게시했다.

## v1.0.8 정식 릴리스 게시 완료

- 생성·배포일: 2026-11-03 (KST)
- 소스 커밋: `a64e526f8930d7aca1f5a98cbff0f413b35e9417`
- 대상: Windows x64 자체 포함 exe, macOS arm64/x64 자체 포함 `.app.zip`
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.8)
- [Bough-v1.0.8-win-x64.exe](https://github.com/EomTaeWook/Bough/releases/download/v1.0.8/Bough-v1.0.8-win-x64.exe): 103925289바이트; GitHub digest `sha256:1757a4f179f682eff7d808f0450e3f6250b6b6d202e02dec88a62ae0e9b1d32b`
- [Bough-v1.0.8-osx-arm64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.8/Bough-v1.0.8-osx-arm64.app.zip): 44346610바이트; GitHub digest `sha256:ae0eb83ffb50ca72d2f58846dd5fb7c1683c4ba8beb9b2186d5eee8ff4048f5b`
- [Bough-v1.0.8-osx-x64.app.zip](https://github.com/EomTaeWook/Bough/releases/download/v1.0.8/Bough-v1.0.8-osx-x64.app.zip): 46339042바이트; GitHub digest `sha256:edab1a7fb2100ef142bd1c77aec44ee400ee4a052ce548d9985e97babdeae37d`

OS별 설치 구현을 App DI에서 선택한다. 정식 릴리스 조회·버전 비교·다운로드·digest 확인은 공통이며 Windows는 기존 exe 교체, Mac은 실행 중인 아키텍처의 `.app` 전체 교체·복구를 맡는다. 시작 조회·사용자 요청 다운로드·취소·정상 종료와 Git 작업/충돌 초안 보호는 기존 흐름을 유지한다.

위 소스를 Version 1.0.8 및 SourceCommit/RepositoryCommit/SourceRevisionId에 고정하고 플랫폼별 dotnet publish로 제작했다. Mac ZIP에는 Bough.app의 Info.plist·기존 분기 아이콘의 ICNS·실행 권한을 포함한다. Bundle ID는 io.github.eomtaewook.bough, 대상은 macOS 14 이상이다. 별도 .NET 설치는 필요 없고 Git은 별도로 설치한다.

Mac Developer ID 서명·Apple 공증은 하지 않았으며 보안 정책에 따라 실행이 차단될 수 있다. 실제 Mac 실행과 Windows/Mac 업데이트 설치·복원은 미확인이다. 배포 제작 외 테스트·앱 실행·UI·별도 검증을 수행하지 않았다. 크기와 digest는 GitHub 응답 메타데이터이며 로컬 해시 비교 결과가 아니다. 한영 설명과 세 파일을 draft에 업로드한 뒤 정식으로 게시하며 v1.0.7과 이전 배포는 보존했다.

## v1.0.7 정식 릴리스 게시 완료

- 생성·배포일: 2026-11-03 (KST)
- 소스 커밋: `fa95c90b9fa1387903aeeafcf91dc29909da1ad3`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.7-win-x64.exe`
- 상태: 소스 main·v1.0.7 태그 및 GitHub 최신 정식 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.7) · [단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.7/Bough-v1.0.7-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.7/Bough-v1.0.7-win-x64.exe`
- GitHub 게시 크기: 103,900,713바이트
- GitHub 제공 SHA-256: `sha256:c7e8929051c3d4b225fd709bc24151d052c0a423601960400e5c01c2a47298bc`

Local Changes의 기존 부분 스테이징 경로를 선택한 추가·삭제 줄 기준으로 바꿨다. 클릭·Shift·드래그에 닿는 전체 줄을 대상으로 하고 문맥만 선택하면 비활성화한다. 미리보기 머리글의 고정 액션으로 반복 구간 버튼을 대체했으며 미선택 변경·작업 파일과 기존 파일/전체 작업은 보존한다. 인덱스 적용 성공과 후속 조회 실패를 구분한다. 추적 중인 일반 텍스트 수정·손실 없는 UTF-8 patch가 대상이며 기존 제외 종류는 파일 단위 동작을 사용한다.

파란 둥근 바탕과 흰 분기 심벌의 새 Bough 아이콘을 적용했다. 앱 시작 업데이트 확인을 마지막 저장소 열기와 병렬로 연결하고 창 종료 시 시작 조회에 취소를 요청한다. 자동 다운로드·설치는 추가하지 않는다.

사용자가 만든 테스트 커밋은 남은 기획·실행 계약 문서를 포함해 amend했다. 위 SHA의 Version 1.0.7·win-x64·자체 포함·단일 파일·네이티브 포함·비트리밍 산출물을 요청된 dotnet publish 1회로 생성했다. SourceCommit/RepositoryCommit/SourceRevisionId를 위 SHA에 고정했다. 별도 .NET·DLL·Datas 설치는 필요 없고 Git은 별도로 설치한다.

한국어·영어 설명과 exe를 draft에 올린 뒤 정식으로 게시했다. 크기·digest는 GitHub 게시 응답의 메타데이터이며 로컬 해시 대조 결과가 아니다. 릴리스 제작 외 별도 빌드 검증·테스트·앱 실행·UI/실제 Git 회귀·업데이트 다운로드/설치/복원 검증은 수행하지 않았다. README의 다운로드·포함 변경과 기존 이미지의 범위를 갱신했고 이전 릴리스·사용자 데이터는 보존했다.

## v1.0.6 정식 패치 릴리스 게시 완료

- 생성·배포일: 2026-11-01 (KST)
- 소스 커밋: `e4fb2dd183d522f8f3145d64b8dda124e90bce0e`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.6-win-x64.exe`
- 상태: v1.0.6 태그 푸시·GitHub 최신 정식 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.6) · [단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.6/Bough-v1.0.6-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.6/Bough-v1.0.6-win-x64.exe`
- GitHub 게시 크기: 105,399,849바이트
- GitHub 제공 SHA-256: `sha256:9c5e307d35a4e1e5f036d92896cca9ef0a18f2b56b52ad408a52a7c99b934b77`

제품명·제작자 마크를 담은 평면 AppIcon을 적용했다. 앱 시작 시 정식 업데이트를 한 번 비동기로 조회하고 창 종료 시 취소하며, 종료 뒤 늦은 취소·오류가 표시 상태를 덮지 않도록 보완했다. 조회는 초기 화면·저장소 열기를 기다리게 하지 않으며 자동 다운로드·설치를 추가하지 않는다. 상단 오른쪽은 열기 → 콘솔 → 구분선 → 설정 순서로 옮겼고 업데이트 취소는 다운로드 용량 옆에 둔다.

AppIcon 커밋의 작성일·커밋일은 2026-10-31 11:37:42(KST)로 유지했다. 릴리스 제작·게시와 이 문서의 배포일은 2026-11-01이다. 요청된 `dotnet publish` 제작 1회가 exit 0으로 끝났으며 Version 1.0.6·win-x64·자체 포함·단일 파일·네이티브 포함·비트리밍과 SourceCommit/RepositoryCommit/SourceRevisionId를 위 SHA에 고정했다. 별도 .NET·DLL·Datas 설치는 필요 없고 Git은 별도로 설치한다.

한국어·영어 설명과 exe를 draft에 업로드한 뒤 정식으로 게시했다. 크기·digest는 GitHub 게시 응답 메타데이터이며 로컬 해시 대조 결과가 아니다. 릴리스 제작 외 별도 테스트·앱 실행·UI·실제 Git 작업·업데이트 설치/복원 검증은 수행하지 않았다. README 다운로드 링크·포함 변경과 기존 이미지의 촬영 범위를 갱신했으며 기존 릴리스와 사용자 데이터는 보존했다.

## v1.0.5 정식 패치 릴리스 게시 완료

- 생성·배포일: 2026-10-29
- 소스 커밋: `e194d6fa459c4b5894d80c65810d9b35ac312265`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.5-win-x64.exe`
- 상태: 소스 main 푸시·GitHub v1.0.5 최신 정식 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.5) · [단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.5/Bough-v1.0.5-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.5/Bough-v1.0.5-win-x64.exe`
- GitHub 게시 크기: 103,826,985바이트
- GitHub 제공 SHA-256: `sha256:0aba16f9ccc37d214825e4a2cefc5c2f2f9ae76c644aba95c6dfae1e11414ece`

무시 확인창에서 선택 파일의 기본 규칙을 표시하고 Git 표준 패턴을 직접 입력하도록 반영했다. 폴더·와일드카드·재포함·주석 등 원문 의미와 기존 저장소/로컬 적용 위치를 유지하며, 빈 입력은 기존 선택 파일 집합을 사용한다. 정규식 입력이나 일치 파일 목록 미리보기는 제공하지 않는다. 히스토리 작성자·날짜·SHA·부모 SHA와 복사 동작의 정렬, 설정 섹션·언어 선택 간격과 상단 설정 버튼의 세로 정렬도 정돈했다. 기존 색상과 글씨 크기는 유지했다.

요청된 `dotnet publish` 제작 1회가 exit 0으로 끝났다. Version 1.0.5·win-x64·자체 포함·단일 파일·네이티브 포함·비트리밍이며 SourceCommit/RepositoryCommit/SourceRevisionId를 위 SHA에 고정했다. 별도 .NET·DLL·Datas 설치는 필요 없고 Git은 별도로 설치한다.

한국어·영어 설명과 exe를 draft에 업로드한 뒤 정식으로 게시했다. 크기·digest는 GitHub 게시 응답 메타데이터이며 로컬 해시 대조 결과가 아니다. 릴리스 파일 제작 외 별도 테스트·앱 실행·UI·실제 Git 작업·업데이트 설치/복원 검증은 수행하지 않았다. 한영 README의 다운로드 링크·포함 변경과 기존 이미지의 촬영 범위를 갱신했다. 기존 릴리스와 사용자 데이터는 보존했다.

## v1.0.4 정식 패치 릴리스 게시 완료

- 생성·배포일: 2026-10-26
- 소스 커밋: `34e15d365bd90314a26db4a70694568a367f2662`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.4-win-x64.exe`
- 상태: GitHub v1.0.4 최신 정식 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.4) · [단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.4/Bough-v1.0.4-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.4/Bough-v1.0.4-win-x64.exe`
- GitHub 게시 크기: 103,810,601바이트
- GitHub 제공 SHA-256: `8231115d70024cf6a7c59cd40324f6c1f47ecd2bacb4e181444ce5b1a12c3232`

Dignus.Log 3.0.0과 실제 의존 Dignus 1.4.3, 해당 내장 라이선스 경로를 반영했다. 기본 로그 설정을 하나의 Async 로거가 콘솔·파일 target을 참조하는 새 형식으로 맞췄으며 기존 로그 레벨·파일 경로·일 단위 보관 설정은 유지했다. 저장소 선택 버튼의 마우스 강조에 기존 선택 배경을 적용했고 Avalonia 12.1.4는 유지했다.

요청된 `dotnet publish` 제작 1회가 exit 0으로 끝났다. Version 1.0.4·win-x64·자체 포함·단일 파일·네이티브 포함·비트리밍이며 SourceCommit/RepositoryCommit/SourceRevisionId를 위 SHA에 고정했다. 별도 .NET·DLL·Datas 설치는 필요 없고 Git은 별도로 설치한다.

한국어·영어 설명과 exe를 draft에 업로드한 뒤 정식으로 게시했다. 크기·digest는 GitHub 게시 응답 메타데이터이며 로컬 해시 대조 결과가 아니다. 로그 연결의 소스·패키지 계약 읽기와 기존 패키지 복원 외에 별도 테스트·앱 실행·실제 로그 출력·보관·UI·실제 원격 Git·업데이트 설치/복원 검증은 수행하지 않았다. 기존 릴리스와 사용자 데이터는 보존했다. 사용자 승인에 따라 한영 README의 다운로드 안내와 릴리스 기록을 함께 갱신했다.

## v1.0.3 정식 패치 릴리스 게시 완료

- 생성·배포일: 2026-10-20
- 소스 커밋: `41a1a5a59b635b50c13a600b0da6668289f51739`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.3-win-x64.exe`
- 상태: 코드 main 푸시·GitHub v1.0.3 최신 정식 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.3) · [단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.3/Bough-v1.0.3-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.3/Bough-v1.0.3-win-x64.exe`
- GitHub 게시 크기: 103,814,697바이트
- GitHub 제공 SHA-256: `c086b7220c1b34a195b9e88d0862be955f5cb2ce01fd2c52a84165d4d6416f1f`

중립 배경·히스토리 탭·참조 트리·헤더·여백과 좌하단 단일 진행 표시를 반영했다. Commit/Amend의 원래 HEAD·인덱스 고정, Stash의 FIFO 내 상위 완료, 일반 종료 보호, 충돌 저장 후 오류 표시, 브랜치 성공·원래 root 통지, 계정 저장/조회 오류 분리, 원격 준비 오류 전파, 복사 오류 수명, Git 바이트 stderr 완료를 보완했다.

기존 작업자 3의 `dotnet publish` 제작 1회가 exit 0으로 끝났다. Version 1.0.3·win-x64·자체 포함·단일 파일·네이티브 포함·비트리밍이며 SourceCommit/RepositoryCommit/SourceRevisionId를 위 SHA에 고정했다. 별도 .NET·DLL·Datas 설치는 필요 없고 Git은 별도로 설치한다.

한국어·영어 설명과 exe를 GitHub draft에 업로드한 뒤 정식으로 게시했다. 크기·digest는 게시 응답 메타데이터이며 로컬 해시 대조 결과가 아니다. 별도 테스트·앱 실행·UI·실제 원격 Git·업데이트 설치/복원 검증은 수행하지 않았다. 기존 릴리스와 사용자 데이터는 보존했다. 이번 문서 변경은 사용자의 지시에 따라 커밋·푸시하지 않는다.

## v1.0.2 정식 패치 릴리스 게시 완료

- 생성·배포일: 2026-10-20
- 소스 커밋: `464dd6f58451f1238bf029c79169cefada583c97`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.2-win-x64.exe`
- 상태: v1.0.2 태그 전송·GitHub 최신 정식 릴리스 게시 완료
- 릴리스 설명: 한국어·English 병기
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.2)
- [Windows x64 단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.2/Bough-v1.0.2-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.2/Bough-v1.0.2-win-x64.exe`
- GitHub 게시 크기: 103,802,409바이트
- GitHub 제공 SHA-256: `28bef53b848036e6dc8c5e76b197366eb48d6def34d3c9cd379b030576d78884`

Local Changes·History 탐색을 사이드바 맨 위의 높이 40px 두 행으로 옮겼다. 미추적 메뉴의 파일 삭제·무시 순서를 정리하고, 업데이트 릴리스 링크는 설정의 재시작 옆 GitHub 아이콘으로 표시하며 좌하단에는 기존 진행 막대만 둔다. Dignus.Log 2.0.1·실제 Dignus 1.4.1과 라이선스 참조를 반영했고 Avalonia 12.1.4는 유지했다.

기존 작업자 3명이 Blueprints 공통 UI·일반 앱 규칙을 기준으로 확인한 조회 준비·해석의 백그라운드 경계, Stash 대체 결과 차단, HEAD 조회 오류, Main·원격 View 구독 해제와 업데이트 helper 원본 예외 보존을 포함한다. 새 계층·큐·API·문자열은 추가하지 않았다.

요청된 아래 `dotnet publish` 제작 1회가 종료 코드 0으로 완료됐다. .NET 런타임·네이티브 라이브러리·필수 데이터·기본 로그 설정을 단일 exe에 포함하며 Git은 별도로 설치한다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=1.0.2 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v1.0.2\build\ -o D:\Source\Bough\.codex-build\release-v1.0.2\win-x64\
```

GitHub 게시 응답은 draft=false·prerelease=false이며 크기와 digest는 그 응답의 배포 메타데이터다. 별도 해시 대조·앱 실행·테스트·UI·회귀·업데이트 설치·복원 검증은 수행하지 않았다. 기존 v1.0.1·v1.0.0·베타 파일과 태그, 사용자 설정·등록 저장소·기존 앱은 보존했다.

## v1.0.1 정식 패치 릴리스 게시 완료

- 생성·배포일: 2026-10-19
- 소스 커밋: `d7c56d044f3c9304bceca4434a4df3674dfd8608`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.1-win-x64.exe`
- 상태: v1.0.1 태그 전송·GitHub 최신 정식 릴리스 게시 완료
- 릴리스 설명: 한국어·English 병기 반영 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.1)
- [Windows x64 단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.1/Bough-v1.0.1-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.1/Bough-v1.0.1-win-x64.exe`
- GitHub 게시 크기: 103,790,121바이트
- GitHub 제공 SHA-256: `4fcc8a94f17a9fb8422deb506b43bd08fd93392104d6b510ae7433c7b20ee214`

하단 상태 메시지를 최대 두 줄과 자세히 버튼으로 표시한다. 상세 창에서 전체 메시지를 스크롤하고 마우스 드래그·Ctrl+A/C로 선택·복사할 수 있다. 하단과 상세 창의 별도 복사 버튼을 제거했으며 상세 창에는 닫기만 제공한다. 기존 Git 조회·오류 집계·진행과 사용자 설정·최근 저장소·로그 저장 정책을 유지한다.

요청된 아래 `dotnet publish`가 종료 코드 0으로 완료됐다. .NET 런타임·네이티브 라이브러리·필수 데이터·기본 로그 설정을 단일 exe에 포함하며 Git은 별도로 설치한다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=1.0.1 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v1.0.1\build\ -o D:\Source\Bough\.codex-build\release-v1.0.1\win-x64\
```

GitHub 게시 응답은 draft=false·prerelease=false이며 위 크기와 digest는 그 응답의 배포 메타데이터다. 별도 해시 대조·앱 실행·테스트·UI·회귀 검증·업데이트 설치·복원 검증은 수행하지 않았다. 기존 v1.0.0과 베타 파일·태그는 보존했다.

## v1.0.0 정식 릴리스 게시 완료

- 생성·배포일: 2026-10-16
- 소스 커밋: `1d619371eae5e732fde8433520af2d6fa29b154c`
- 대상: Windows x64 자체 포함 단일 `Bough-v1.0.0-win-x64.exe`
- 상태: v1.0.0 태그 전송·GitHub 최신 정식 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v1.0.0)
- [Windows x64 단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v1.0.0/Bough-v1.0.0-win-x64.exe)
- 생성 위치: `.codex-build/release-v1.0.0/Bough-v1.0.0-win-x64.exe`
- GitHub 게시 크기: 103,786,025바이트
- GitHub 제공 SHA-256: `64cc916f1622c13185a7741aecfd7513281dbb7fbcb4c80ae381fe682e6d61f9`

사용자 최종 지정에 따라 첫 정식 버전을 1.0.0으로 게시했다. 저장소 열기·복제, Local Changes와 Stash, 커밋·파일 히스토리, 브랜치·태그, Fetch/Pull/Push, 원격 자동 확인, 서브모듈 저장소 열기, 충돌 해결·일괄 저장/스테이징, Revert, 설정과 정식 릴리스 기반 앱 업데이트를 포함한다.

beta.8 이후 변경은 업데이트 좌하단 진행과 릴리스 페이지 버튼, 확인·닫기 버튼 대비, 태그 Push 후보 조회와 상단 활성 조건, Staged의 Ctrl/Shift 다중 선택과 선택 집합 일괄 해제다. Dignus.Log 2.0.0·Dignus 1.4.0·Avalonia 12.1.4를 사용하고 해당 Dignus 라이선스 임베딩 경로도 맞췄다.

요청된 아래 `dotnet publish`가 종료 코드 0으로 완료됐다. .NET 런타임·네이티브 라이브러리·필수 데이터·기본 로그 설정을 단일 exe에 포함하며 Git은 별도로 설치한다. 기존 사용자 설정·최근 저장소·앱 프로세스는 변경하지 않았다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=1.0.0 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v1.0.0\build\ -o D:\Source\Bough\.codex-build\release-v1.0.0\win-x64\
```

GitHub 게시 응답은 draft=false·prerelease=false이며 위 크기와 digest는 그 응답의 배포 메타데이터다. 별도 해시 대조·앱 실행·테스트·UI·회귀 검증·설치·복원 검증은 수행하지 않았다. 제품 업데이트는 공식 정식 릴리스만 사용하는 정책을 유지한다. 기존 베타 파일과 태그는 보존했다.

## 앱 업데이트 테스트 범위 정정

제품은 공식 정식 릴리스만 업데이트한다. 베타 허용은 사용자가 승인한 이번 격리 테스트 사본에 한정한다. 관련 소스·기존 문구 5키·문서는 정식 전용 정책을 유지한다. 베타 허용을 제품 정책으로 바꾼 배포본은 생성·게시하지 않았다.

격리 사본의 7개 결과에는 버전 선택과 실제 공식 beta.8 조회·다운로드·digest 확인이 포함된다. 이 7개 결과는 실제 제품 UI·정상 닫기·exe 교체·재시작 확인을 포함하지 않는다. 이후 별도로 승인된 격리 수동 시험에서 사용자 입력에 의한 beta.7 정상 종료·같은 경로 교체·beta.8 재시작과 정상 종료를 기록했다. 설치 시험은 로컬 후보 응답을 사용했으며 공식 HTTP 다운로드와 연속한 한 번의 시험이나 제품 1.0.0·실패 복원 확인은 아니다.

## v0.1.0-beta.8 게시 완료

- 생성·배포일: 2026-10-11
- 소스 커밋: `4ef9e148d5b52e56f6e894394804119f587bdf78`
- 대상: Windows x64 자체 포함 단일 `Bough-v0.1.0-beta.8-win-x64.exe`
- 상태: GitHub 사전 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.8)
- [Windows x64 단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v0.1.0-beta.8/Bough-v0.1.0-beta.8-win-x64.exe)
- 생성 위치: `.codex-build/release-v0.1.0-beta.8-current/Bough-v0.1.0-beta.8-win-x64.exe`

게시된 beta.7 다음 베타로 최신 소스에서 새 실행 파일을 생성했다. 기존 미게시 로컬 beta.8 파일은 보관하고 새 출력을 별도 폴더에 생성했다. 처음 생성 중 드러난 서브모듈 열기 오류 안내의 private setter 접근을 기존 Main 상태 표시 메서드 호출 한 줄로 수정·커밋한 뒤 생성을 완료했다.

원격 자동 확인 설정과 받을 커밋 수 안내, 서브모듈 저장소 열기, 자동 확인 수명·비동기 설정 저장·참조 갱신 보완과 앱 업데이트의 App 배포 인프라 이동을 포함한다. 자동 확인은 기본 꺼짐·5분이고 자동 Pull·병합하지 않는다. 서브모듈은 열린 저장소에서 기존 Fetch·Pull·Push를 사용하며 자동 초기화·함께 받기/올리기는 추가하지 않았다. beta.7의 기존 수정도 포함한다.

이 베타는 앱 내부 업데이트 후보에서 제외하며 공식 정식 릴리스만 확인하는 기존 정책을 유지한다. .NET 런타임·네이티브 라이브러리·필수 데이터·로그 기본 설정을 포함하고 Git은 별도로 설치한다. 기존 사용자 설정·최근 저장소 목록·앱 프로세스는 변경하지 않았다.

요청된 다음 `dotnet publish`가 종료 코드 0으로 완료됐다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.8 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.8-current\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.8-current\win-x64\
```

beta.8 게시 당시에는 소스 태그를 전송하고 단일 exe를 업로드했으며 main 브랜치는 푸시하지 않았다. 이후 사용자 요청으로 README·게시 기록과 완료 소스를 main에 반영했다. 별도 테스트·UI 실행·실제 Git 작업·업데이트 설치/복원·하네스·정적 검사·diff check·리소스/해시/출력 대조는 수행하지 않았다.

## v0.1.0-beta.7 게시 완료

- 생성·배포일: 2026-10-09
- 소스 커밋: `57051ce8fd32c0a33869a3f73f19d2f8cdba3587`
- 대상: Windows x64 자체 포함 단일 `Bough-v0.1.0-beta.7-win-x64.exe`
- 상태: GitHub 사전 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.7)
- [Windows x64 단일 실행 파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v0.1.0-beta.7/Bough-v0.1.0-beta.7-win-x64.exe)
- 생성 위치: `.codex-build/release-v0.1.0-beta.7-current/Bough-v0.1.0-beta.7-win-x64.exe`

GitHub의 이전 게시본 beta.6 다음 버전으로 사용자가 beta.7을 지정했다. 현재 소스에서 실제 버전을 beta.7로 지정해 새로 생성했으며 기존 로컬 beta.7·beta.8 파일은 보관했다. 기존 파일의 이름만 바꾸거나 이전 beta.7 파일을 업로드하지 않았다.

설정의 정식 릴리스 앱 업데이트와 누적 수정이 포함된다. 앱 내부 업데이트는 공식 정식 릴리스만 후보로 사용하며 이 베타·사전 릴리스·초안은 제외한다. Unstaged 범위 선택 스테이징, Pull 보호 중단 안내, 마커 없는 삭제/수정 충돌, 기존 선택을 보존하는 전체 충돌 파일 일괄 적용·저장·스테이징과 미리보기·설정·참조·원격 완료 처리 보완을 함께 포함한다.

아래 요청된 `dotnet publish`가 종료 코드 0으로 완료됐다. .NET 런타임·네이티브 라이브러리·필수 데이터·기본 로그 설정을 단일 exe에 포함하며 Git은 별도로 설치한다. 기존 사용자 설정·저장소 목록·앱 프로세스는 변경하지 않았다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.7 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.7-current\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.7-current\win-x64\
```

소스 커밋을 가리키는 beta.7 태그를 원격에 푸시하고 exe를 사전 릴리스로 업로드·게시했다. 이번 요청에서는 main 브랜치를 푸시하지 않았으며 한영 README와 게시 기록은 로컬 커밋으로 보관한다. 별도 테스트·UI 실행·업데이트 설치/복원·Git 재현·하네스·정적 검증·diff check·리소스/해시/출력 대조는 수행하지 않았다.

## v0.1.0-beta.8 최초 로컬 생성 (미게시)

- 생성일: 2026-10-09
- 소스 커밋: `15c65a070b0cde5d6fcc3cb80778b10be3a69719`
- 대상: Windows x64 자체 포함 단일 `Bough-v0.1.0-beta.8-win-x64.exe`
- 상태: 로컬 배포 파일 생성 완료, GitHub 릴리스 미게시
- 생성 위치: `.codex-build/release-v0.1.0-beta.8/Bough-v0.1.0-beta.8-win-x64.exe`

beta.7의 범위 스테이징·Pull 보호 중단 안내·삭제/수정 충돌과 전체 파일 일괄 처리 등 수정에 정식 릴리스 기반 앱 업데이트를 추가했다. 설정에서 현재 버전과 공식 정식 릴리스를 확인하고 다운로드 진행·취소·정상 종료 뒤 단일 exe 교체·복원·재시작을 연결한다. 이 배포는 베타이며 앱 내부 업데이트 후보는 계속 정식 릴리스만 사용한다. 베타·사전 릴리스·초안은 후보에서 제외한다.

현재 커밋의 재사용 규칙·응용프로그램 아키텍처 문서 정리도 포함한다. 배포 형식·사용자 설정·최근 저장소 목록·로그 저장 정책을 유지하며 Git은 별도로 설치한다.

아래 요청된 `dotnet publish`가 종료 코드 0으로 완료됐다. 출력 `Bough.exe`를 버전이 포함된 이름으로 복사했으며 배포 파일 생성 이후 앱 실행·실제 조회/다운로드·exe 교체·테스트·UI·하네스·정적 분석·diff check·리소스/해시/출력 대조를 수행하지 않았다. 생성 완료를 업데이트의 실제 설치·복원 동작 확인으로 보고하지 않는다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.8 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.8\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.8\win-x64\
```

이 단계는 로컬 베타 배포 파일 생성이었다. 당시 소스 푸시·태그 생성·GitHub 업로드는 하지 않았으며 README의 게시된 beta.6 다운로드 링크를 유지했다. 이후 사용자가 게시 버전을 beta.7로 지정해 현재 소스로 다시 생성·게시했으며 이 로컬 beta.8 파일은 미게시 상태로 보관한다.

## v0.1.0-beta.7 최초 로컬 생성 (미게시)

- 생성일: 2026-10-09
- 소스 커밋: `2be15111c7d3dae917a026d0218d69d1d669c570`
- 대상: Windows x64 자체 포함 단일 `Bough-v0.1.0-beta.7-win-x64.exe`
- 상태: 로컬 배포 파일 생성·소스 main 푸시 완료, GitHub 릴리스 미게시
- 생성 위치: `.codex-build/release-v0.1.0-beta.7/Bough-v0.1.0-beta.7-win-x64.exe`

beta.6 이후 수정한 Unstaged 범위 선택 스테이징, Pull의 로컬 변경 보호 중단 안내, 삭제/수정 등 마커 없는 충돌의 파일 전체 비교를 포함한다. 충돌 일괄 처리는 모든 파일의 남은 구간을 적용·저장·스테이징하며 기존 개별 선택을 보존한다. 분리할 수 없는 수동 편집은 제외 이유를 표시하고 파일별 완료·실패·제외 결과를 유지한다. 병합 커밋·Rebase·Revert 계속은 직접 실행한다.

Local Changes·Stash 미리보기 수명과 취소, 작성자 설정 초안, 현재 언어 오류 표시, 참조 변경 완료와 원격 필수 조회 처리를 보완했다. 같은 원격 실행의 진행 막대 중복 표시와 Clone 준비도 정리했다. 충돌 저장과 필요한 완료 조회는 같은 기존 FIFO에서 기다리며 새 범용 완료 계층·큐·재시도 UI는 추가하지 않았다.

아래 `dotnet publish`가 종료 코드 0으로 완료됐다. 출력 `Bough.exe`를 버전이 포함된 파일명으로 복사했으며 .NET 런타임·네이티브 라이브러리·필수 JSON·기본 로그 설정을 포함한다. Git은 별도로 설치하고 기존 사용자 설정·최근 저장소 목록을 유지한다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.7 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.7\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.7\win-x64\
```

별도 빌드 검증·테스트·Git 재현·UI 실행·캡처·하네스·diff check·리소스 대조·정적 검증은 수행하지 않았다. 배포 파일 생성과 실제 화면·Git 동작 확인을 구분한다. 이 최초 생성의 소스는 후속 사용자 요청으로 main에 푸시했다. 당시 README의 다운로드는 beta.6을 유지했으며 이 최초 실행 파일은 게시하지 않았다. 위 beta.7 게시 기록의 새 파일에는 앱 업데이트까지 포함된다.

## v0.1.0-beta.6

- 생성·배포일: 2026-10-07
- 소스 커밋: `3493e259c78c47810ebda0204094cf0855dd735a`
- 대상: Windows x64 자체 포함 단일 `Bough-v0.1.0-beta.6-win-x64.exe`
- 상태: GitHub 사전 릴리스 게시 완료
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.6)
- [Windows x64 단일 실행파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v0.1.0-beta.6/Bough-v0.1.0-beta.6-win-x64.exe)
- 원격 실행·Revert 완료·충돌 파일 조회의 Presenter 분리 및 완료 재조회 호출 보완까지 포함한 최신 파일을 생성했다.

선택 커밋 취소(Revert)를 추가했다. History 메뉴에서 고정 저장소·HEAD·대상을 확인하고 새 커밋을 만들며 병합 커밋은 기준 부모를 직접 선택한다. 기존 저장소 FIFO에서 실행 직전에 상태를 다시 검사한다. 충돌 시 기존 해결 창에서 저장·스테이징한 뒤 계속하거나 영향 확인 후 중단한다. 저장소 재진입에도 진행 상태를 읽으며 미저장 초안을 보호한다.

전용 파일 히스토리, 커밋 파일의 기본 연결 프로그램 열기, 순차 백그라운드 History 미리보기와 파일 메뉴 대상 전달, 상세·이동 상태를 포함한다. 충돌 초안·늦은 저장소 응답 보호, Git 성공과 후속 조회 실패 구분, Stash 완료 처리 및 원격 영역 툴팁 제거도 반영했다. 원격 후속 조회 오류의 별도 진행창 반환·재시도 UI는 포함하지 않는다.

다음 명령으로 배포 파일을 생성했다. 이전 생성의 메뉴 클릭 연결 수정에 이어, 최신 Presenter 분리 소스로 다시 생성했다. 이번 생성에서 드러난 충돌 완료 재조회 호출을 새 Load Presenter로 연결한 뒤 생성을 완료했다. 별도 테스트·UI 실행·하네스·diff check·리소스 대조는 수행하지 않았다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.6 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.6\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.6\win-x64\
```

실행 파일에 .NET 런타임·필수 JSON·기본 로그 설정·네이티브 라이브러리를 포함한다. Git은 별도로 설치하며 기존 설정·최근 저장소 목록은 유지한다. macOS/Linux 배포 파일은 제공하지 않는다.

## v0.1.0-beta.5

- 배포일: 2026-10-03
- 소스 커밋: `6cf89ca`
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.5)
- [Windows x64 단일 실행파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v0.1.0-beta.5/Bough-v0.1.0-beta.5-win-x64.exe)

저장소 열기·복제를 상단 `+` 메뉴로 옮기고 현재 저장소 헤더에서 최근 목록을 선택한다. 작업·상태 아이콘, 글씨 크기, 버튼 간격과 테마 색상을 정리했다. 설정에서 한국어·영어를 선택하면 즉시 적용하고 다음 실행에도 유지하며 OS UI 언어 감지는 제거했다. 파일 트리 진입 메뉴를 제거하고 명령·인터페이스·저장·UI 큐 보조 코드를 역할별 폴더로 분리했다. 한영 README의 실행 안내와 History·Local Changes·충돌 해결 이미지를 갱신했다.

다음 명령으로 배포 파일을 생성했다. README 이미지는 임시 프로필과 데모 저장소의 실제 앱 화면을 Avalonia 렌더링으로 저장했다. 별도 테스트·기능 및 회귀 검증은 수행하지 않았다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.5 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.5\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.5\win-x64\
```

출력 `Bough.exe`를 버전이 포함된 이름으로 게시했다. .NET 런타임·필수 JSON·기본 로그 설정·네이티브 라이브러리를 포함하며 Git은 별도로 설치한다. 기존 사용자 설정·최근 저장소 목록·로그 저장 정책과 이전 릴리스는 유지한다. macOS 배포 파일은 포함하지 않는다.

## v0.1.0-beta.4

- 배포일: 2026-10-03
- 소스 커밋: `ad5f414`
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.4)
- [Windows x64 단일 실행파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v0.1.0-beta.4/Bough-v0.1.0-beta.4-win-x64.exe)

복제 실패의 종료 코드와 함께 Git 진단에서 식별한 인증·접근·연결·저장공간·파일 쓰기·목적지 충돌 원인을 표시한다. 원인을 식별하지 못한 경우에는 일반 실패 문구를 사용한다. 민감한 stderr·원격 주소·헤더는 표시·로그·예외 인수에 전달하지 않는다. 목적지 상태는 없음·빈 폴더·내용 남음·조회 실패로 구분하며 빈 폴더는 실패 원인을 해결한 뒤 같은 경로로 다시 시도할 수 있다고 안내한다. 자동 삭제는 하지 않는다.

배포 파일은 다음 명령으로 생성했다. 별도 테스트·복제 재현·UI 동작 검증은 수행하지 않았으며 제보된 종료 코드 128의 실제 원인은 미확정이다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.4 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.4\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.4\win-x64\
```

출력 `Bough.exe`를 버전이 포함된 이름으로 게시했으며 이전 릴리스도 보존한다. .NET 런타임은 포함하며 Git은 별도로 설치한다. macOS 배포 파일은 포함하지 않는다.

## v0.1.0-beta.3

- 배포일: 2026-10-02
- 소스 커밋: `c23b0bb`
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.3)
- [Windows x64 단일 실행파일 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v0.1.0-beta.3/Bough-v0.1.0-beta.3-win-x64.exe)
- 다운로드한 실행파일을 바로 실행한다. 압축 해제·별도 .NET 설치는 필요 없으며 Git은 별도로 설치한다.

자체 포함 단일 실행파일, JSON·로그 기본 설정 임베딩, UI 간격과 대화상자 배치 통일, 저장소 목록 아래의 열기·복제 직접 진입을 포함한다. [공통 릴리스 정책](ReusableArchitecture/ReleasePolicy.md)을 적용한다. 기존 사용자 설정·저장소 목록·로그 저장 위치는 유지하며 이전 ZIP 릴리스도 보존한다. 이번 배포를 위한 별도 테스트·UI 동작 검증은 수행하지 않았다.

다음 명령으로 배포 파일을 생성했다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false -p:Version=0.1.0-beta.3 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.3\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.3\win-x64\
```

출력 `Bough.exe`를 `Bough-v0.1.0-beta.3-win-x64.exe` 이름으로 게시했다. 실행 시 네이티브 라이브러리의 내부 추출은 런타임이 처리한다. macOS 배포 파일은 포함하지 않는다.

## v0.1.0-beta.2

- 배포일: 2026-10-02
- 소스 커밋: `13ee7a5`
- [릴리스 정보](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.2)
- [Windows x64 ZIP 다운로드](https://github.com/EomTaeWook/Bough/releases/download/v0.1.0-beta.2/Bough-v0.1.0-beta.2-win-x64.zip)
- 압축 해제 후 `Bough.exe` 실행. .NET 런타임은 포함하며 Git은 별도로 설치한다.

태그 삭제 메뉴·창 통합, 로컬 브랜치·태그 이름 변경, History 참조 배지 갱신, 복제 목적지 폴더 직접 지정과 사이드바·폴더 열기 개선을 포함한다. 이번 배포를 위한 별도 테스트·UI 검증은 수행하지 않았다.

배포물은 다음 명령으로 생성했다. 이 명령은 패키지 생성용이며 별도 테스트를 실행하지 않는다.

```powershell
dotnet publish Bough.App/Bough.App.csproj -c Release -r win-x64 --self-contained true -m:1 -nr:false -p:Version=0.1.0-beta.2 -p:PublishSingleFile=false -p:PublishTrimmed=false -p:OutputPath=D:\Source\Bough\.codex-build\release-v0.1.0-beta.2\build\ -o D:\Source\Bough\.codex-build\release-v0.1.0-beta.2\win-x64\
```

배포 ZIP에는 자체 포함 실행 파일과 런타임, `Datas` 문자열 데이터, 로그 설정, 라이선스와 한영 README·릴리스 노트를 넣었다. macOS 배포 파일은 포함하지 않는다.

## v0.1.0-beta.1

- [첫 Windows x64 베타 릴리스](https://github.com/EomTaeWook/Bough/releases/tag/v0.1.0-beta.1)
- 기존 ZIP 실행 파일명은 `Bough.App.exe`이다.
