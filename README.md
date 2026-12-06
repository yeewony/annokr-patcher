# 아노 시리즈 한글패치 패처

아노 시리즈 유저 한글화(한글패치)를 설치하고 제거하는 프로그램입니다. 파일 하나(`AnnoKR-Patcher.exe`)로 실행하며, 따로 설치할 것은 없습니다(Windows 10·11).

## 지원하는 게임

| 게임 | 상태 |
| --- | --- |
| Anno 1404 History Edition | 설치할 수 있습니다 (Ubisoft Connect판 4.00.4253에서 확인) |
| Anno 2070 | 설치할 수 있습니다 (Steam판 3.0.8051에서 확인) |
| Anno 2205 | 설치할 수 있습니다 (Ubisoft Connect판에서 확인) |

## 설치

1. 배포 사이트에서 `AnnoKR-Patcher.exe`를 받습니다.
2. 게임을 끈 상태에서 실행합니다. 왼쪽 목록에서 게임을 고릅니다.
3. 게임 폴더는 Ubisoft Connect, Steam 등에서 알아서 찾습니다. 찾지 못하면 **[폴더 선택]**, 다른 폴더로 바꾸려면 **[변경]**을 눌러 직접 고릅니다.
4. **[설치]**를 누릅니다.
5. 게임 언어를 **English**로 맞춥니다. 한글은 영어 문장 자리에 들어갑니다.

패치 파일은 이 프로그램이 내 PC에 있는 게임 원본으로 만듭니다. 게임 파일은 내려받지 않습니다.

번역은 프로그램 안에 들어 있어 인터넷 없이도 설치할 수 있습니다. 인터넷이 연결되어 있으면 켤 때 [번역 저장소](https://github.com/yeewony/annokr-db)의 최신 릴리즈에 새 번역이 있는지 확인하고, 있으면 **[번역 업데이트]**로 번역 데이터만 받을 수 있습니다(실행 파일은 받지 않습니다).

## 다른 한글패치가 깔려 있는 경우

게임 파일이 알려진 원본과 다르면(다른 한글패치, 다른 게임 버전) "원본이 아님"으로 나옵니다. 런처의 파일 확인으로 원본을 되돌린 뒤 설치하는 것이 가장 깔끔하고, **[그래도 설치]**를 누르면 지금 파일 위에 덮어씁니다. 이때는 지금 파일을 백업해 두므로 제거하면 지금 상태로 돌아갑니다.

Anno 2070에 커뮤니티 한글패치 1.6이 깔려 있으면, 그 패치가 남긴 원본 백업(`.bak`)을 알아보고 그 원본으로 설치합니다.

## 제거

같은 프로그램을 실행해 **[제거]**를 누르면 원본으로 돌아갑니다. 설치할 때 바뀌는 원본 파일은 게임 폴더의 `_annokr_backup`에 보관해 두었다가 되돌립니다.

## 이전 설치기로 설치한 경우

1404 설치기(v1, v2)로 설치한 게임도 이 프로그램이 알아봅니다. 그대로 **[업데이트]**나 **[제거]**를 할 수 있습니다.

## 실행할 때 Windows 경고가 뜨면

이 프로그램에는 코드 서명이 없어서 Windows SmartScreen이 "PC를 보호했습니다"라고 알릴 수 있습니다. **추가 정보**를 누른 뒤 **실행**을 누르면 됩니다. 받은 파일이 맞는지는 배포 사이트에 적어 둔 SHA256 값과 VirusTotal 검사 결과 링크로 확인할 수 있습니다.

## 크레딧과 라이선스

번역 출처, 글꼴, 사용한 코드와 상표 안내는 [CREDITS.md](CREDITS.md)에 있습니다. 변경 내용은 [CHANGELOG.md](CHANGELOG.md)에 있습니다. 이 저장소의 코드는 [MIT 라이선스](LICENSE)입니다.

## 직접 빌드

.NET SDK가 필요합니다.

```
sh build.sh N
```

N은 패처 버전(정수)입니다. 배포용은 1 이상, 0은 개발 빌드입니다. 결과는 `src/AnnoKR.Patcher/bin/Release/net48/AnnoKR-Patcher.exe`에 나옵니다. 테스트는 `dotnet test AnnoKR.sln`으로 돌립니다.

화면용 그림(`src/AnnoKR.Patcher/Assets/<게임>/icon.png`, `hero.jpg`, `logo.png`)은 사이트 저장소(`annokr-site/public`)와 `games/shared-ui/mockup/img`에서 그대로 복사한 것입니다. 사이트의 그림이 바뀌면 다시 복사해야 합니다. 글꼴 IBM Plex Sans KR(SIL OFL 1.1, `Assets/fonts/IBMPlexSansKR-OFL.txt`)도 함께 들어 있습니다. 상점 버튼 로고(`Assets/stores/*.png`)는 `games/shared-ui/mockup/img/stores`의 SVG를 2배 크기 투명 PNG로 옮긴 것입니다(출처는 CREDITS.md).

사이트 주소(`src/AnnoKR.Patcher/SiteLinks.cs`의 `Home`)는 자리값 `https://annokr.vercel.app`입니다. 주소가 정해지면 바꿉니다. 번역 오류 제보는 `Home + "/report?game=<게임 ID>"`로 엽니다.

개발 빌드(`sh build.sh 0`)에서만 쓸 수 있는 명령줄은 다음과 같습니다.

- `AnnoKR-Patcher.exe --dry-run --title anno1404 [--game <폴더>] [--out <폴더>]`: 게임 파일을 바꾸지 않고 패치를 만들어 보고서(`report.txt`)를 씁니다.
- `AnnoKR-Patcher.exe --locate`: 찾은 게임 폴더를 `게임 ID<TAB>출처<TAB>폴더`로 한 줄씩 씁니다. 지원하지 않는 판(예: History Edition이 아닌 1404)의 폴더면 넷째 칸에 그 안내(`History Edition만 지원합니다.`)를 덧붙입니다.
- `AnnoKR-Patcher.exe --select anno2070`: 창을 열 때 그 게임을 먼저 고릅니다(화면 확인용).

---

© 2026 ANNO KR 기여자 · 비공식 한글화 프로젝트  
ANNO는 Ubisoft Entertainment의 상표입니다. 게임 로고와 이미지의 권리는 각 권리자에게 있습니다.
