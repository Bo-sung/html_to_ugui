# html-to-ugui

> English docs: **[README.md](README.md)**

렌더링된 HTML/CSS/JS 디자인을 **Unity UGUI 프리팹**으로 변환합니다 — 스프라이트,
TMP 폰트, 색상, 그리고 (선택적으로) 반복 요소를 위한 **재사용 중첩 프리팹**까지
함께 생성합니다. 임의의 웹사이트를 픽셀 단위로 옮기는 도구가 아니라, HTML/“디자인
툴” HUD 목업을 편집 가능한 UGUI 계층으로 만드는 데 초점을 둡니다.

이 도구는 HTML→C# 컴파일러가 **아닙니다**. 헤드리스 Chromium이 페이지를 렌더링하고
(JS를 실행하므로 React/Vue/Svelte 결과물도 캡처됩니다), 최종 DOM + 계산된 스타일 +
리소스를 중간 표현(IR)으로 스냅샷한 뒤, Unity 에디터 임포터가 그 IR을 프리팹으로
만듭니다.

| 원본 페이지 (브라우저 렌더) | 생성된 Unity 프리팹 |
|:---:|:---:|
| ![source](docs/images/hud-source.png) | ![prefab](docs/images/hud-prefab.png) |

*(`examples/hud-demo.html` → `HudDemo.prefab`. 12개 카드는 자동 추출된 단일 `Unit`
프리팹의 인스턴스로 임포트됩니다.)*

---

## 목차
- [동작 방식](#동작-방식)
- [주요 기능](#주요-기능)
- [요구 사항](#요구-사항)
- [빠른 시작](#빠른-시작)
- [사용법](#사용법)
- [재사용 컴포넌트](#재사용-컴포넌트)
- [출력 구조](#출력-구조)
- [지원 / 미지원](#지원--미지원)
- [문제 해결](#문제-해결)
- [저장소 구조 & 빌드](#저장소-구조--빌드)

## 동작 방식

```
HTML / URL
   │   .NET CLI  (PuppeteerSharp → 헤드리스 Chromium)         ./cli
   ▼
{Page}.ir.json + {Page}.assetManifest.json + 변환된 에셋   ("페이지 폴더")
   │   Unity 에디터 임포터 (C#)                  ./unity/com.htmltougui.importer
   ▼
{Page}.prefab  (+ Sprites/ Fonts/ Styles/ Components/ Scripts/)
```

파일 기반 계약(*페이지 폴더*)으로 연결된 두 부분:

- **`cli/`** — Unity가 *필요 없는* 모든 작업(렌더, 추출, 이미지/SVG/폰트 변환)을
  처리하는 독립 **.NET 8 CLI**. Node·Python·네이티브 이미지 라이브러리 없음 —
  이미지/SVG는 브라우저에서 래스터화하고, 폰트는 Google `&text` API에서 TTF로 받습니다.
- **`unity/com.htmltougui.importer/`** — 페이지 폴더를 읽어 프리팹 + 에셋을 만드는
  **Unity UPM 패키지**. CLI를 직접 호출하는 원클릭(“HTML/URL에서 변환 & 임포트”)도 제공합니다.

## 주요 기능

- JS 실행 후의 최종 DOM 캡처 (React/Vue/Svelte, 로컬 `.jsx` 등)
- `div/span/p/h1–h6/img/svg/button/input/textarea/select` → UGUI 컴포넌트
- 절대 좌표 `RectTransform` 레이아웃 (anchor/pivot `(0,1)`, `pos (x,-y)`, `size (w,h)`)
- 색상, `border-radius`(RoundedImage), 배경, `<img>` / background-image
- 인라인·외부 **SVG**: 단색 아이콘은 틴팅 가능한 흰색 실루엣으로 변환
  (`Image.color`로 재색상), 다색 아이콘은 색을 유지
- Google Fonts 및 **CJK(한글)** 포함 **폰트** (`&text` 서브셋, Python 불필요)
- CSS 색상 토큰 → `StyleMap` 에셋 생성
- `onclick` → C# 핸들러 스텁; `overflow: scroll` → `ScrollRect`
- **재사용 컴포넌트**: 반복 구조를 자동 감지해 인스턴스별 override를 가진 중첩 프리팹으로 추출
- 로컬 HTML은 루프백 HTTP로 자동 서빙 → `.jsx`를 fetch하는 React/Babel 페이지도 서버 없이 동작

## 요구 사항

- **.NET 8 SDK**(또는 런타임) — CLI 빌드/실행용
- **Chrome 또는 Edge** 설치 (CLI가 사용). 둘 다 없으면 Chromium을 자동 다운로드합니다.
  `H2U_CHROMIUM` 환경 변수로 직접 지정 가능.
- **Unity 6 (6000.x)** + 다음:
  - `com.unity.ugui`(UGUI + TextMeshPro), `com.unity.nuget.newtonsoft-json` —
    패키지가 의존성으로 선언하므로 자동 설치됩니다
  - **TMP Essential Resources**를 프로젝트당 1회 임포트

> 현재 **Windows**에서 개발/테스트되었습니다. CLI는 크로스플랫폼 .NET이지만
> 시스템 브라우저 경로와 번들 `.exe`는 Windows 기준입니다.

## 빠른 시작

포함된 `examples/hud-demo.html`을 변환하는 과정입니다.

### 1. CLI 빌드 (최초 1회)

```bash
dotnet publish cli -c Release -o unity/com.htmltougui.importer/Tools~/cli
```

`html-to-ugui.exe`를 만들어 Unity 패키지 안에 번들합니다 (원클릭 흐름이 이 exe를
찾습니다). `dotnet run --project cli -- …`로 직접 실행해도 됩니다.

### 2. Unity 프로젝트에 패키지 설치

Window ▸ Package Manager ▸ **＋ ▸ Add package from disk** → `unity/com.htmltougui.importer/package.json`
선택. (또는 프로젝트의 `Packages/` 아래에 폴더로 추가하거나 git URL 사용 — [사용법](#사용법) 참고.)

### 3. 의존성 확인

**Tools ▸ HtmlToUgui ▸ Setup & Dependency Check** 를 엽니다. UGUI, Newtonsoft,
TMP Essentials, .NET 런타임, CLI를 점검하고, 누락 항목마다 **Fix** 버튼(패키지 설치 /
TMP 임포트 / CLI 빌드)을 제공합니다.

### 4. 변환 & 임포트

**Tools ▸ HtmlToUgui ▸ Convert & Import from HTML or URL…** 에서 설정:

- *HTML 파일 또는 URL* → `examples/hud-demo.html` (**File…** 버튼 사용)
- *Page Name* → `HudDemo`
- *Viewport* → `1280 × 800`

**Convert & Import** 클릭. `Assets/Generated/HudDemo/` 에 프리팹, 스프라이트, 폰트,
StyleMap, 그리고 `Components/Unit.prefab` / `Components/Stat.prefab` 이 생성됩니다.
`Prefabs/HudDemo.prefab` 을 **Canvas** 아래로 드래그하면 화면이 보입니다.

> 로컬 React/`.jsx` 페이지도 동작합니다 — CLI가 파일 폴더를 HTTP로 자동 서빙해
> 페이지 스크립트가 실행됩니다.

## 사용법

### A. 원클릭 (Unity → CLI)

빠른 시작과 동일: **Tools ▸ HtmlToUgui ▸ Convert & Import from HTML or URL…**.
Unity가 번들 CLI를 실행한 뒤 결과를 임포트합니다. CLI 경로는 `Tools~/cli`에서
자동 인식되며, 창에서 직접 지정할 수도 있습니다.

### B. CLI로 변환 후 폴더 임포트

직접 변환합니다. 출력 폴더는 **어디든** 둘 수 있습니다:

```bash
dotnet run --project cli -c Release -- convert \
  --input examples/hud-demo.html \
  --output out/HudDemo \
  --page-name HudDemo \
  --viewport 1280x800 --clean
```

Unity에서 **Tools ▸ HtmlToUgui ▸ Import Page…** → `out/HudDemo` 선택. 생성 에셋만
`Assets/Generated/HudDemo/` 아래에 기록되고, IR/Debug는 외부에 남습니다.

자주 쓰는 CLI 옵션 (전체는 `dotnet run --project cli -- --help`):

| 플래그 | 기본값 | 의미 |
|------|---------|---------|
| `--input` | — | HTML 파일 경로 또는 URL (필수) |
| `--output` | — | 출력 폴더 (필수) |
| `--page-name` | — | 페이지/프리팹 이름 (필수) |
| `--viewport WxH` | `1920x1080` | 렌더 크기 |
| `--wait-until` | `networkidle` | `load`/`domcontentloaded`/`networkidle`/`commit` |
| `--settle-ms n` | `0` | 네비게이션 후 추가 대기 |
| `--clean` | off | 출력 폴더를 먼저 비움 |
| `--debug` | off | `Debug/`에 원본 스크린샷 + 리포트 |
| `--components` | `true` | 재사용 컴포넌트 감지 |
| `--component-threshold n` | `3` | 컴포넌트가 되는 최소 반복 수 |

### C. CI / 배치 모드

```bash
# 변환 + 임포트 (Unity가 CLI를 실행)
Unity.exe -batchmode -quit -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.ConvertFromWeb.ConvertFromCommandLine \
  -input <file|url> -pageName <Name> -outputBase Assets/Generated

# 이미 만들어진 페이지 폴더 임포트
Unity.exe -batchmode -quit -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.HtmlToUguiImporter.ImportFromCommandLine \
  -sourceFolder <path> -outputBase Assets/Generated
```

> 생성된 `Button.onClick`을 `Generated.{Page}Handlers`에 연결하려면: 핸들러 스텁
> 스크립트가 첫 임포트 때 생성되므로, **두 번째 임포트**(컴파일 후)에서 연결됩니다.

## 재사용 컴포넌트

반복 UI(행, 카드, 리스트 아이템)는 각 노드의 **구조**(태그 + 클래스 + 자식 형태,
텍스트/값은 무시)를 해시해 감지합니다. `--component-threshold` 이상 반복되는 그룹이
컴포넌트가 됩니다.

각 컴포넌트마다 임포터는 대표 인스턴스에서 프리팹 **하나**(`Components/{Name}.prefab`)를
만들고, 모든 등장 위치를 **중첩 프리팹 인스턴스**로 배치합니다. 차이(위치, 텍스트,
스프라이트, 색상)는 프리팹 override로 저장됩니다.

| 추출된 `Unit` 컴포넌트 | …카드별 override로 12회 재사용 |
|:---:|:---:|
| ![unit](docs/images/hud-component.png) | (위의 스쿼드 그리드 참고) |

`Unit.prefab` 하나만 수정하면 12개 인스턴스가 모두 갱신됩니다. 감지 리포트는
`Debug/components.json`에 기록됩니다.

*현재 범위 참고:* 구조가 다른 변형은 별도 프리팹(`Unit`, `Unit2` 등)이 됩니다;
중첩 컴포넌트는 부모 안에 인라인으로 유지됩니다; 컴포넌트 내부의 `onClick`은 아직
연결되지 않습니다.

## 출력 구조

```
Assets/Generated/{Page}/
  Prefabs/    {Page}.prefab
  Components/ {Name}.prefab          (재사용 컴포넌트)
  Sprites/    래스터화된 SVG 아이콘 (png)
  Textures/   변환된 래스터 이미지
  Fonts/      ttf + 생성된 TMP_FontAsset
  Styles/     {Page}StyleMap.asset
  Scripts/    {Page}Handlers.cs      (onClick 스텁)
```

원본 페이지 폴더에는 `Metadata/`(IR + 매니페스트 JSON)와, `--debug` 시 `Debug/`
(원본 스크린샷, 경고, `components.json`)도 들어 있습니다.

## 지원 / 미지원

**지원:** 위 요소 집합, 절대 좌표 레이아웃, 색상/배경/border-radius, `<img>` &
background-image, 인라인/외부 SVG(틴팅 vs 다색), Google + CJK 포함 `@font-face`,
색상 토큰 → StyleMap, `z-index` → 형제 순서, `onclick` → C# 스텁,
`overflow: scroll` → ScrollRect, 재사용 컴포넌트.

**미지원 / 근사 처리 (MVP):** `box-shadow`, 그라디언트, `filter`, `transform`,
애니메이션(로그 후 스킵); 테두리 선은 그리지 않음; 직접 텍스트와 자식 요소를 **함께**
가진 `<div>`는 직접 텍스트를 누락; 완전한 `TMP_Dropdown`; flexbox→LayoutGroup;
반응형/앵커 추론; 픽셀 단위 타이포그래피(TMP 메트릭은 브라우저와 약간 다름).

## 문제 해결

| 증상 | 해결 |
|---------|-----|
| `UnityEngine.UI` / `TMPro` 없음 | `com.unity.ugui` 누락 — 설치 (Setup 창) |
| `Newtonsoft` 없음 | `com.unity.nuget.newtonsoft-json` 추가 |
| 임포트 시 TMP 폰트 생성 NRE | TMP Essentials 미임포트 — Setup 창 ▸ Import |
| 로컬 React 페이지가 거의 비어서 변환됨 | 최신 CLI 사용(로컬 파일 자동 서빙), JS가 CORS 차단되지 않았는지 확인 |
| SVG 아이콘이 검은 덩어리로 보임 | 최신 CLI로 재변환(계산된 스타일이 인라인됨) |
| 한글/CJK 글리프 누락 | 별도 작업 불필요 — CLI가 CJK 서브셋 TTF를 받아옵니다 |
| `Convert & Import`가 CLI를 못 찾음 | 빌드: `dotnet publish cli -c Release -o <pkg>/Tools~/cli` (또는 Setup ▸ Build) |

## 저장소 구조 & 빌드

| 경로 | 내용 |
|------|------|
| `cli/` | .NET 8 CLI 변환기 (PuppeteerSharp) |
| `unity/com.htmltougui.importer/` | Unity 임포터 UPM 패키지 |
| `examples/` | `hud-demo.html`, `login.html` |
| `docs/` | 계획 문서 + 이미지 |

CLI 빌드: `dotnet build cli` (또는 위의 `dotnet publish …`). 배포된 `Tools~/cli`
바이너리는 git에서 제외되므로 클론 후 다시 빌드하세요.
