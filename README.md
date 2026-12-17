# Java Class Diff

프로그램 표시 이름과 실행 파일 이름은 **CS.Decomp**이다. 실행 파일은 **CS.Decomp.exe**이다. Windows에서 두 개의 Java `.class` 파일을 로컬로 디컴파일하고, 생성된 Java 소스를 Git Merge와 비슷한 좌우 분할 화면에서 비교하는 데스크톱 프로그램이다.

파일은 외부 디컴파일 웹사이트로 전송하지 않는다. 디컴파일과 비교는 이 PC에서 수행한다.

디컴파일 결과는 원본 Java 소스와 완전히 같다고 보장하지 않는다. CFR이 복원한 코드를 줄 단위로 비교한다.

## 개발 환경

이 저장소는 다음 환경에서 빌드하고 실행했다.

| 항목 | 확인된 값 |
| --- | --- |
| OS | Windows 10/11 (win32 10.0.26200) |
| SDK | .NET SDK 10.0.103 |
| 앱 대상 | `net10.0-windows` (WPF) |
| 라이브러리 대상 | `net10.0` |
| Java | Zulu 8.31.0.1 (`1.8.0_181`) |
| 기본 디컴파일 엔진 | CFR 0.152 (MIT) |
| .NET DLL 디컴파일 | ILSpy 엔진 ICSharpCode.Decompiler 11.3 (MIT) |
| 선택 엔진 | Vineflower 1.12.0 (Apache License 2.0, Java 17 이상) |
| 비교 라이브러리 | DiffPlex 1.9.0 |

요구사항은 .NET 8 이상이다. 이 PC에는 .NET 10 Windows Desktop 타기팅 팩만 설치되어 있어 프로젝트를 `net10.0` / `net10.0-windows`로 만들었다. .NET 8 공유 런타임은 있어도 8용 타기팅 팩은 없다.

관리자 권한은 필요 없다. 매니페스트의 실행 수준은 `asInvoker`이다.

## 프로젝트 구조

```text
DecompDiff/
├─ DecompDiff.sln
├─ src/
│  ├─ DecompDiff.App/          WPF, MVVM
│  ├─ DecompDiff.Core/         모델, 검사, 보고서, 설정
│  ├─ DecompDiff.Decompiler/   CFR, Vineflower
│  └─ DecompDiff.Diff/         DiffPlex 기반 줄 비교
├─ tools/decompiler/              CFR·Vineflower jar와 라이선스
├─ tests/                         xUnit, Java 픽스처
├─ output/
├─ README.md
└─ WORK_LOG.md
```

UI 프로젝트는 디컴파일과 비교 구현을 직접 포함하지 않는다. `IDecompilerEngine` 구현을 바꾸면 엔진을 교체할 수 있다.

## 빌드와 실행

저장소 루트에서 다음을 실행한다.

```powershell
dotnet build DecompDiff.sln -c Release
dotnet test DecompDiff.sln -c Release
src\DecompDiff.App\bin\Release\net10.0-windows\CS.Decomp.exe
```

빌드 결과물 옆에 `tools\decompiler\cfr-0.152.jar`와 `vineflower-1.12.0.jar`가 복사된다. 실행 파일은 상위 디렉터리를 최대 10단계까지 올라가며 같은 상대 경로의 jar를 찾는다. 이 개발용 빌드는 이 PC에 설치된 .NET 런타임과 Java를 사용한다.

## 설치 없는 배포

Windows x64용 배포본은 `CS.Decomp.exe` 한 파일이다. .NET 런타임, CFR, Vineflower, Eclipse Temurin 17 JRE가 실행 파일 안에 들어 있다. 받는 사람은 압축을 풀지 않고 그 파일만 실행하면 된다. 처음 실행할 때 Java와 엔진을 `%LocalAppData%\DecompDiff\runtime-bundle`에 풀고, 다음부터는 그 폴더를 다시 쓴다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-portable.ps1
```

결과는 다음 위치에 생긴다.

- `dist\CS.Decomp.exe`

게시 프로필은 `src/DecompDiff.App/Properties/PublishProfiles/Portable-win-x64.pubxml`이다. `RuntimeIdentifier`가 있을 때만 자체 포함 단일 파일로 게시되므로, 일반 `dotnet build`와 `dotnet test`는 개발용 빌드로 유지된다.

Java는 설정에 경로가 없을 때 실행 파일 옆의 `runtime\bin\java.exe`를 먼저 보고, 없으면 처음 실행 때 풀어 둔 `%LocalAppData%\DecompDiff\runtime-bundle\runtime\bin\java.exe`를 사용한다. 설정에 `javaPath`가 있으면 그 경로를 사용한다. 설정, 로그, 임시 파일은 실행 폴더가 아니라 사용자 프로필과 `%TEMP%`에 기록한다.

2026-12-16에 만든 `dist\CS.Decomp.exe`는 115,700,651바이트이다. Eclipse Temurin `jdk-17.0.21.1+2`가 들어 있다. 파일 버전은 1.0.2.0이고, 창 왼쪽 아래에 표시된다. 포함한 .NET 런타임은 10.0.16이다. 창 제목은 CS.Decomp이다. 작은 수정은 1.0.x, 기능 추가는 1.x.0, 큰 변경은 x.0.0으로 올린다. 검사 스크립트는 `scripts\verify-portable.ps1`이다.

## 사용 방법

1. **파일 A**, **파일 B**로 `.class` 파일을 고른다. 창이나 슬롯에 파일을 끌어다 놓아도 된다. 창에 두 파일을 동시에 놓으면 A와 B에 배정된다.
2. **디컴파일**을 누르거나 F5를 누른다. 두 파일이 모두 성공하면 바로 비교한다.
3. 왼쪽이 파일 A, 오른쪽이 파일 B이다. 삭제는 붉은색, 추가는 녹색, 수정은 노란색이다.
4. **이전 차이**(Shift+F7), **다음 차이**(F7) 또는 오른쪽 차이점 목록으로 이동한다.
5. **결과 저장**으로 폴더를 고르면 디컴파일 소스와 보고서를 쓴다.
6. Ctrl과 마우스 휠로 글자 크기를 10에서 22 사이로 조절한다.
7. 코드 화면은 Visual Studio 2022 라이트 테마처럼 키워드, 제어문, 문자열, 주석, 숫자, 형식, 메서드, 변수를 색으로 구분하고, 줄 간격도 그 편집기에 맞춘다. 이름에 커서를 두고 F12를 누르면 정의로 이동한다. 호출은 인자 개수가 같은 메서드로 가고, Ctrl+- 로 이전 위치로 돌아온다. 코드를 드래그해 선택하고 Ctrl+C로 복사할 수 있다. 문자를 선택한 뒤 Ctrl+F를 누르면 그 문자로 검색한다. F3은 다음, F2는 이전 일치이고, 일치한 줄 번호 옆에 빨간 점이 표시된다. 기본 작업 모드는 **C# DLL 디컴파일**이다. **폴더 A**, **폴더 B**를 고른 뒤 **폴더 비교**를 누른다. 하위 폴더의 `.class`를 상대 경로로 짝짓는다. 목록은 처음에 수정된 파일, 한쪽에만 있는 파일, 오류만 보여 준다. 폴더 트리와 HTML 리포트는 폴더·파일 아이콘과 상태 표시로 같은 계층을 보여 준다. **전체**를 누르면 동일한 파일도 보인다. **DLL 디컴파일**은 .NET DLL이나 EXE를 열어 형식 트리와 C# 소스를 보여 주고, 전체 소스와 프로젝트 저장을 할 수 있다. **단일 파일 디컴파일**은 `.class` 파일 하나의 소스만 만들고, **단일 파일 비교**는 두 파일을 비교한다. 모드를 바꿔도 이미 입력한 경로와 끝난 비교 결과는 지우지 않는다.
8. 목록이나 폴더 트리에서 파일명을 누르면 아래 좌우 소스에 그 파일의 비교가 나온다. 한쪽에만 있으면 있는 쪽 소스를 보여주고, 없는 쪽은 부재로 표시한다.
9. **HTML 리포트**는 기준 폴더 A의 마지막 폴더명으로 `이름_DiffReport.html`을 제안하고, 저장 전에 파일명과 위치를 바꿀 수 있다. **Diff 저장**은 단일 파일 비교 결과를 저장한다. 저장이 성공하면 완료 창에 위치와 파일명이 나오고, 창을 닫으면 그 폴더가 열린다. 리포트의 상세 Diff는 처음에 접혀 있다.

비교 옵션은 표시 중인 소스와 문자열 리터럴 내용을 바꾸지 않는다. 끝 공백 무시가 기본값이다. 들여쓰기 무시, 빈 줄 무시, 리터럴 밖 공백 축소를 따로 켤 수 있다. 폴더 비교도 같은 옵션으로 소스 차이를 판정한다. 바이너리 SHA-256이 같으면 디컴파일을 생략하고 동일로 본다. 해시가 다르면 기존 엔진으로 양쪽을 디컴파일한다. 디컴파일이 실패하면 동일로 보지 않는다. 파일 하나의 오류가 나머지 파일을 멈추지 않는다. 비교는 한 파일씩 순서대로 진행한다.

같은 파일을 양쪽에 고르면 안내만 표시하고 작업은 막지 않는다.

## 저장 결과

사용자가 고른 폴더에 다음 파일이 생긴다. `.class` 확장자로는 저장하지 않는다.

- `{클래스이름}.decompiled.java` (이름이 같으면 `A-`, `B-` 접두사)
- `comparison-report.html`
- `comparison-report.md`
- `comparison-report.txt` (요약과 unified diff)

폴더 비교 결과는 HTML 파일 하나만 저장한다. 기본 이름은 기준 폴더의 마지막 디렉터리에 `_DiffReport.html`을 붙인 것이다. CSV와 TXT는 만들지 않는다. 상세 Diff는 처음에 접혀 있고, Diff 보기와 전체 상세 펼치기·접기로 연다. 파일 안에는 스타일과 전체 보기 스크립트가 들어 있어 인터넷 없이 브라우저에서 연다. 상단에 기준 폴더(A)와 비교 폴더(B)의 전체 경로, 전체·동일·수정됨·A에만 존재·B에만 존재·비교 오류 개수가 있다. 표는 상대 경로, 상태, 차이점, 바이너리, 오류, Diff 보기 순이다. 동일한 파일 행은 처음에 숨기고, 전체 보기를 누르면 나타난다. 요약 숫자는 숨김과 관계없이 유지된다. Diff 보기는 그 파일의 좌우 소스로 이동한다. 해시가 같은 동일 파일은 소스 전문 대신 동일하다는 설명을 넣는다.

보고서에는 실행 시각, 엔진 이름과 버전, 추가·삭제·수정 줄 수, 변경 구간, 성공 여부와 오류가 들어간다.

## 디컴파일 엔진

### CFR 0.152 (기본)

이 PC의 Java 8에서 실제로 실행되는 엔진이다. jar 크기는 2,162,315바이트이고 MD5는 `8A85ADA8CEC494121246805A5562B82B`이다. 라이선스 원문은 `tools/decompiler/CFR-LICENSE.txt`에 있다.

양쪽 파일에 같은 인자를 쓴다.

```text
java -Dfile.encoding=UTF-8 -jar cfr-0.152.jar <class> --outputdir <temp> --outputencoding UTF-8 --silent true --hideutf false
```

`--hideutf false`가 있어야 한글 문자열 리터럴이 `\u` 이스케이프가 아닌 문자로 남는다. CFR은 로드에 실패해도 종료 코드 0을 반환할 수 있다. 프로그램은 생성된 `.java`가 소스처럼 보이는지와 표준 오류 문구를 함께 본다.

### Vineflower 1.12.0 (선택)

Apache License 2.0이다. 전문은 `tools/decompiler/APACHE-2.0.txt`, 요약 안내는 `VINEFLOWER-NOTICE.txt`에 있다. class 파일 버전이 61이라 Java 17 이상이 필요하다.

이 개발 PC의 Java 8에서는 `UnsupportedClassVersionError`로 즉시 실패한다. 프로그램은 Java 주 버전이 17 미만이면 jar를 실행하지 않고 안내한다. 배포본의 Temurin 17.0.20.1 JRE로 `Greeting.class`를 디컴파일했을 때 `Greeting.java`가 생성되었다.

### ILSpy 11.3 (.NET DLL)

`ICSharpCode.Decompiler` 11.3.0.10298 (MIT)로 .NET DLL과 EXE를 C#로 복원한다. Java 엔진과 따로 동작하고, 참조 어셈블리는 파일 옆과 설치된 런타임에서 찾는다. 복원된 C#은 원본 소스와 완전히 같지 않을 수 있다.

## 설정

기본 설정 파일은 `%LocalAppData%\DecompDiff\settings.json`이다. 파일이 없거나 깨져 있으면 CFR과 제한 시간 90초를 사용한다. 제한 시간은 5초에서 600초 사이로 맞춘다.

```json
{
  "engine": "cfr",
  "javaPath": "C:\\Path\\to\\java.exe",
  "cfrJarPath": "C:\\Path\\to\\cfr-0.152.jar",
  "vineflowerJarPath": "C:\\Path\\to\\vineflower-1.12.0.jar",
  "timeoutSeconds": 90
}
```

`engine`을 `vineflower`로 두면 Vineflower 구현을 쓴다. 그 외 값은 CFR이다.

환경 변수가 있으면 파일보다 우선한다.

| 변수 | 의미 |
| --- | --- |
| `JAVACLASS_DIFF_ENGINE` | `cfr` 또는 `vineflower` |
| `JAVACLASS_DIFF_JAVA` | `java.exe` 경로 |
| `JAVACLASS_DIFF_CFR` | CFR jar 경로 |
| `JAVACLASS_DIFF_VINEFLOWER` | Vineflower jar 경로 |

Java 경로는 설정, `JAVA_HOME\bin\java.exe`, `where.exe java` 순으로 찾고, 없으면 `java`를 사용한다.

작업 로그는 `%LocalAppData%\DecompDiff\logs\work-yyyyMMdd.log`에 남는다.

## 임시 파일과 원본 보호

디컴파일 출력은 `%TEMP%\DecompDiff\{guid}`에 쓰고, 작업이 끝나면 그 폴더를 최대 3회 삭제한다. 삭제에 실패하면 로그에 남긴다.

원본 `.class`는 읽기 공유로만 연다. 작업 전후에 SHA-256을 비교하고, 값이 달라지면 경고를 표시한다. 저장도 사용자가 고른 폴더에만 하며 `.class`를 덮어쓰지 않는다.

## 현재 버전에서 하지 않는 일

- 두 폴더의 `.class` 파일은 상대 경로로 비교한다. `.jar` 안의 여러 클래스를 한 번에 풀어서 비교하지는 않는다.
- 코드 편집과 실제 병합은 넣지 않았다.
- 화면에서 엔진을 즉시 전환하는 컨트롤은 없다. 설정 파일이나 환경 변수로 고른다.

## 테스트

```powershell
dotnet test DecompDiff.sln -c Release
```

픽스처는 `tests/fixtures/java`의 `OrderService` v1–v5와 한글 리터럴 `Greeting.java`이다. 테스트가 `javac -encoding UTF-8 -g`로 `.class`를 만든 뒤 CFR로 디컴파일한다.

2026-10-14 Release 실행 결과: 30개 통과, 0개 실패. 같은 날 Debug도 30개 통과했다.

2026-10-16 Debug 실행 결과: 40개 통과, 0개 실패. 같은 날 `dotnet build DecompDiff.sln -c Release`도 통과했다.

2026-10-20 Debug 실행 결과: 46개 통과, 0개 실패.
