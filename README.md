# AFM Reforge

알비온 온라인에서 **직접 조회한 시장 데이터**를 모아, **암시장(블랙마켓)에 팔 무기의 제작 수익**과 차익을 계산하는 Windows 프로그램입니다.

게임에서 연 시장 화면의 데이터만 읽습니다. 게임에 요청을 보내거나 게임을 조작하지 않으며, 외부로 시장 주문을 업로드하지 않습니다.

> **주의**
> - 게임 데이터를 읽는 프로그램은 게임 약관에 걸릴 수 있습니다. 사용에 따른 계정 책임은 사용자에게 있습니다.
> - 아직 개발 중입니다. 표시되는 수익은 추정치이니 거래 전에 게임에서 가격을 확인하세요.

## 주요 기능

| 화면 | 내용 |
|---|---|
| 제작 후보 | 무기별 제작 원가와 암시장 수익, 팔 수 있는 개수, 합계 수익 |
| 제작 계산 | 한 무기의 재료, 반환율, 제작 경로 비교 |
| 암시장 차익 탐색 | 도시에서 완성품을 사서 암시장에 파는 거래 |
| 도시 간 거래 | 한 도시에서 사서 다른 도시에 팔기 |
| 장바구니 | 암시장(완제품)·제작(재료) 목록, 도시별 구매 수량, 최소 판매가 |
| 확인 추천 | 한쪽 가격만 있어도 게임에서 조회해 볼 품목 |
| 수익 알림 | 양쪽을 조회한 품목에 이익이 생기면 팝업, 알림음, Windows 알림 |
| 외부 시세 (선택) | Albion Online Data Project 가격. 기본은 꺼짐 |

프로그램 창에서 게임 수집, 외부 시세, Windows 시작 시 실행을 켜고 끌 수 있습니다.

## 설치와 실행

**필요한 것:** Windows 10/11 (64비트), [Npcap](https://npcap.com)

1. 배포받은 `AFM-Reforge-Setup.exe` 를 실행합니다. 서명이 없어 경고가 뜨면 "추가 정보 → 실행"을 누릅니다.
2. 바탕화면의 **AFM Reforge** 를 실행하면 프로그램 창과 브라우저 화면(`http://localhost:5180`)이 열립니다.
3. 게임에서 암시장과 사는 도시의 시장을 열어 조회합니다.

수집 데이터는 `%LOCALAPPDATA%\AFM Reforge\afm-reforge.db` 에 저장되며, 새 버전을 설치하거나 삭제해도 남습니다.

## 알아둘 점

- 게임 시장은 검색 한 번에 최대 20페이지(1,000건)만 보여줍니다. 검색어를 좁혀 조회하세요.
- 알림은 브라우저 화면이 열려 있어야 옵니다.
- 가격은 조회한 시점의 값입니다. 오래된 값은 화면에 "오래됨"으로 표시됩니다.

## 개발

```text
git clone --recursive https://github.com/ian1104/AFM-reforge
cd AFM-reforge
dotnet test
dotnet publish src/AFMReforge.App -c Release -r win-x64 --self-contained true
```

- .NET 10, ASP.NET Core Minimal API, SQLite, SharpPcap
- 설치 파일: 게시 결과를 `installer\app` 에 복사하고 `LICENSE.txt` 를 함께 둔 뒤 `makensis installer\setup.nsi`
- 환경 변수: `AFM_REFORGE_DB` (DB 경로), `AFM_REFORGE_DEMO=1` (가상 데이터, 수집 안 함)
- PC방에서의 실행 검증 절차: [README-PC-CAFE.md](README-PC-CAFE.md)

## 라이선스와 출처

시장 수집은 [AFMDataClientCore](https://github.com/JPCodeCraft/AFMDataClientCore)를 사용하며, 그 [라이선스](https://github.com/JPCodeCraft/AFMDataClientCore/blob/HEAD/LICENSE)를 따릅니다. **상업적 이용과 유료 배포는 금지**되며, 다시 배포할 때는 전체 소스와 라이선스를 함께 공개해야 합니다.

- 원본: https://github.com/JPCodeCraft/AlbionDataAvalonia
- 모바일 클라이언트: https://github.com/JPCodeCraft/AFMDataClientMaui
- 아이템 이름과 제작법: [ao-data/ao-bin-dumps](https://github.com/ao-data/ao-bin-dumps)
