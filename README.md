# html-to-ugui

렌더링된 HTML/CSS/JS 웹 프론트엔드를 **Unity UGUI 프리팹** + 참조 에셋(스프라이트,
TMP 폰트, RoundedImage/CoverImage, StyleMap, 스크립트 스텁)으로 변환하는 툴.

HTML을 C#으로 번역하는 컴파일러가 **아닙니다.** 헤드리스 Chromium으로 페이지를
렌더링해 (React/Vue/Svelte 실행 후의) 최종 DOM을 스냅샷하고, 레이아웃 + computed
style + 리소스를 추출해 중간 표현(IR)을 만든 뒤, Unity 에디터 임포터가 프리팹으로 만듭니다.

```
HTML/CSS/JS
   │  .NET CLI (PuppeteerSharp → Chromium 렌더)        ← ./cli
   ▼
{Page}.ir.json + {Page}.assetManifest.json + 변환 에셋   (페이지 폴더)
   │  Unity 에디터 임포터 (C#)                          ← ./unity/com.htmltougui.importer
   ▼
{Page}.prefab  (+ Sprites/Fonts/Styles/Scripts)
```

변환기는 Unity가 필요 없는 단계(렌더·추출·에셋 변환)를 전담하는 **독립 .NET CLI**이고,
Unity 패키지가 그 CLI를 호출해 결과를 받아 **Unity 필수 단계**(에셋 임포트·TMP 폰트·
프리팹)만 수행합니다.

## 프로젝트 구조

| 경로 | 내용 |
|------|------|
| `cli/` | .NET 8 CLI 변환기 (PuppeteerSharp). 렌더 → IR + 에셋 폴더 |
| `unity/com.htmltougui.importer/` | Unity 에디터 임포터 **UPM 패키지** (IR + 매니페스트 → 프리팹, CLI 호출 포함) |
| `examples/` | 개발/테스트용 샘플 (`login.html`) |

## 의존성

- **.NET 8 SDK/런타임** (CLI)
- **Chrome 또는 Edge** (없으면 CLI가 Chromium 자동 다운로드) — `H2U_CHROMIUM` 환경변수로 경로 지정 가능
- **Unity 6 (6000.x)** + `com.unity.ugui`, `com.unity.nuget.newtonsoft-json` (임포터 패키지가 선언 → 자동 설치) + TMP Essential Resources(1회 임포트)

> Node.js·sharp·Python 의존성 없음 (이전 Node 변환기에서 .NET으로 이관 완료).

## 사용법

### A. Unity에서 원클릭 (권장)

1. **CLI 빌드** (패키지에 동봉):
   ```bash
   dotnet publish cli -c Release -o unity/com.htmltougui.importer/Tools~/cli
   ```
2. Unity에서 임포터 패키지 설치(Package Manager → Add from disk: `unity/com.htmltougui.importer/package.json`), TMP Essentials 임포트.
3. **Tools ▸ HtmlToUgui ▸ Convert & Import from HTML or URL…** → HTML 파일/URL + 페이지명 + viewport 입력 → **Convert & Import**.
   - 내부적으로 CLI를 실행해 임시 페이지 폴더 생성 → `Assets/Generated/{Page}/`에 프리팹·에셋 생성.

> CLI 위치는 패키지 `Tools~/cli`에서 자동 탐색하며, 창의 *CLI Path* 필드로 재지정할 수 있습니다.

### B. CLI 단독 실행 → 폴더 임포트

```bash
dotnet run --project cli -c Release -- convert \
  --input examples/login.html \
  --output out/LoginPage \
  --page-name LoginPage \
  --viewport 1280x800 --clean
```
로컬 HTML(상대 경로로 `.jsx` 등을 불러오는 **React/Babel 페이지 포함**)은 CLI가 그
폴더를 내장 HTTP 서버로 **자동 서빙**해 렌더하므로, `file://`에서 JS가 안 도는 문제 없이
`--input <로컬.html>`만으로 변환됩니다 (수동 서버 불필요).

출력 폴더(`out/LoginPage`)는 **프로젝트 밖 어디든** 가능. Unity에서
**Tools ▸ HtmlToUgui ▸ Import Page…** 로 그 폴더를 지정하면, 생성 에셋만
`Assets/Generated/{Page}/`로 들어갑니다(IR/Debug는 임포트 안 함).

CLI 옵션 전체: `dotnet run --project cli -- --help` (viewport, wait-until, settle-ms,
base-url, include-assets, rasterize-svg, convert-fonts, fallback-font, clean, debug, screenshot).

### CI / 배치모드

```bash
# 변환 + 임포트 (Unity가 CLI 호출)
Unity.exe -batchmode -quit -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.ConvertFromWeb.ConvertFromCommandLine \
  -input <file|url> -pageName <Name> -outputBase Assets/Generated

# 또는 이미 만든 페이지 폴더만 임포트
Unity.exe -batchmode -quit -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.HtmlToUguiImporter.ImportFromCommandLine \
  -sourceFolder <path> -outputBase Assets/Generated
```

## 지원 범위

div/span/p/h1~h6/img/svg/button/input/textarea/select, 절대좌표 RectTransform,
color/background-color/border-radius/border, `<img>`·background-image,
인라인/외부 SVG(단색=tint 흰 실루엣, 다색=원본색 — 브라우저 렌더 기반 분류),
@font-face(Google Fonts 포함, CJK는 `&text` 서브셋 + legacy-UA ttf), 색상 토큰 →
StyleMap, z-index → sibling order, onclick → C# 스텁, overflow scroll → ScrollRect.

미지원/근사(MVP): box-shadow·gradient·filter·transform·animation(warning 후 스킵),
border 스트로크, 완전한 TMP_Dropdown, flexbox→LayoutGroup, 반응형 anchor.

## 상태

변환기(.NET CLI)와 Unity 임포터 모두 구현·검증 완료. 실제 React + 한글 페이지로
**변환 → Unity 임포트 → 프리팹 렌더**까지 end-to-end 확인. 변환기는 Node 대비 기능 동일.
