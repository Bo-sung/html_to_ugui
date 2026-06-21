# HTML to UGUI Importer

Unity 에디터 패키지. [html-to-ugui 변환기](../../README.md)가 만든 출력
(`{Page}.ir.json` + `{Page}.assetManifest.json` + 에셋)을 읽어 **UGUI 프리팹**으로
임포트합니다.

의존성(`com.unity.ugui`, `com.unity.nuget.newtonsoft-json`)은 패키지가 선언하므로
설치 시 자동 해결됩니다 — 예전처럼 UGUI/Newtonsoft를 수동으로 추가할 필요가 없습니다.

## 설치

Package Manager(**Window ▸ Package Manager**)에서 셋 중 하나:

- **Git URL** — `+ ▸ Add package from git URL`:
  ```
  https://github.com/<you>/html-to-ugui.git?path=unity/com.htmltougui.importer
  ```
- **로컬 디스크** — `+ ▸ Add package from disk` → 이 폴더의 `package.json` 선택
- **임베드** — 이 폴더를 프로젝트의 `Packages/` 아래로 복사

### 의존성 체크 & 셋업 (권장 첫 단계)

**Tools ▸ HtmlToUgui ▸ Setup & Dependency Check** 를 열면 필수 항목을 한눈에 확인하고
누락된 것을 버튼으로 셋업할 수 있습니다:

| 항목 | 누락 시 |
|------|---------|
| `com.unity.ugui` (UGUI+TMP) | **Install** (Package Manager) |
| `com.unity.nuget.newtonsoft-json` | **Install** |
| **TMP Essential Resources** | **Import** (셰이더+설정; 폰트 생성에 필요) |
| **.NET 런타임** (CLI 실행) | 상태 표시 (없으면 .NET 8 설치) |
| **CLI 변환기** (`Tools~/cli`) | **Build** (dotnet publish 자동 실행) |

모두 ✓면 바로 변환 가능. (수동으로도 가능: TMP는 Window ▸ TextMeshPro ▸ Import TMP
Essential Resources, CLI는 `dotnet publish cli -c Release -o <pkg>/Tools~/cli`.)

## 사용

1. 변환기로 페이지를 변환합니다. **출력 폴더는 프로젝트 밖 어디에 있어도 됩니다**
   (내부에 `Metadata/*.ir.json` + `*.assetManifest.json` + Sprites/Fonts/… 포함).
2. **Tools ▸ HtmlToUgui ▸ Import Page…** 에서 그 폴더를 Browse로 지정 → Import.
   (이미 `Assets/` 안에 있는 폴더면 Project 창에서 선택 후
   **Assets ▸ HtmlToUgui ▸ Import This Page Folder** 도 가능)
3. 임포터는 IR/매니페스트를 **읽기만** 하고, 생성 에셋(Sprites·Fonts·StyleMap·Prefab)만
   `Assets/Generated/{Page}/`에 만듭니다 (IR/Debug는 프로젝트에 안 들어옴).
4. `Assets/Generated/{Page}/Prefabs/{Page}.prefab` 생성. **Canvas** 하위로 드래그해 사용.

### 배치모드 (CI)

```bash
Unity.exe -batchmode -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.HtmlToUguiImporter.ImportTmpEssentials   # 1회 (콜백 종료, -quit 없이)

Unity.exe -batchmode -quit -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.HtmlToUguiImporter.ImportFromCommandLine \
  -sourceFolder J:/path/to/out/LoginPage -outputBase Assets/Generated

Unity.exe -batchmode -projectPath <proj> \
  -executeMethod HtmlToUgui.Editor.PrefabPreviewRenderer.Render \
  -prefab Assets/Generated/LoginPage/Prefabs/LoginPage.prefab -out render.png
```

## 구성

| 어셈블리 | 내용 |
|----------|------|
| `HtmlToUgui.Runtime` | `RoundedImage`, `CoverImage`, `HtmlToUguiStyleMap` (런타임 컴포넌트) |
| `HtmlToUgui.Editor` | 임포터, 빌더, 에셋 리졸버, TMP 폰트 생성, StyleMap 생성 |

런타임 컴포넌트는 빌드에 포함되고, 임포터 로직은 에디터 전용입니다.
