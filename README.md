# 아노 시리즈 한글패치 통합 패처

아노 시리즈 한글패치 통합 패처 (작업 중)

## 직접 빌드

```
sh build.sh N
```

N은 패처 버전(정수)이다.

화면용 그림(`src/AnnoKR.Patcher/Assets/<게임>/icon.png`, `hero.jpg`, `logo.png`)은 사이트 저장소(`annokr-site/public`)와 `games/shared-ui/mockup/img`에서 그대로 복사한 것이다. 사이트의 그림이 바뀌면 다시 복사해야 한다. 글꼴 프리텐다드(SIL OFL 1.1, `Assets/fonts/OFL.txt`)도 함께 들어 있다.

사이트 주소(`src/AnnoKR.Patcher/SiteLinks.cs`의 `Home`)는 자리값 `https://annokr.vercel.app`이다. 주소가 정해지면 바꾼다. 번역 오류 제보는 `Home + "/report?game=<게임 ID>"`로 연다.

개발 빌드(`sh build.sh 0`)에서만 되는 명령줄:

- `AnnoKR-Patcher.exe --dry-run --title anno1404 [--game <폴더>] [--out <폴더>]`: 게임 파일을 바꾸지 않고 패치를 만들어 보고서(`report.txt`)를 쓴다.
- `AnnoKR-Patcher.exe --locate`: 찾은 게임 폴더를 `게임 ID<TAB>출처<TAB>폴더`로 한 줄씩 쓴다.
- `AnnoKR-Patcher.exe --select anno2070`: 창을 열 때 그 게임을 먼저 고른다(화면 확인용).
