# unity/

Unity 쪽 코드는 UPM 패키지로 제공됩니다:

➡ **[`com.htmltougui.importer/`](com.htmltougui.importer/README.md)** — HTML to UGUI
임포터 패키지 (설치 방법·사용법은 패키지 README 참조).

Package Manager에서 git URL(`...repo.git?path=unity/com.htmltougui.importer`) 또는
disk(`com.htmltougui.importer/package.json`)로 설치하면, 의존성(UGUI·Newtonsoft)이
자동 해결됩니다.

> 참고: 이 `unity/` 폴더를 Unity 프로젝트로 직접 열지 마세요(패키지 소스만 보관). 테스트는
> 별도 프로젝트를 만들어 위 패키지를 설치해 진행합니다.
