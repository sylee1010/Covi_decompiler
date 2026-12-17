# 작업 이력

기록은 2026-10-14에 수행하고 검증한 내용만 담는다. 실행하지 않은 기능은 완료로 적지 않는다.

## 1. 사전 검토와 엔진 선정

- 작업 일시: 2026-10-14 16:38 경 시작
- 작업 목적: 개발 환경과 로컬 디컴파일 가능 여부를 확인하고 엔진을 고른다.
- 수정 및 생성 파일: `tools/decompiler/cfr-0.152.jar`, `vineflower-1.12.0.jar`, `CFR-LICENSE.txt`, `APACHE-2.0.txt`, `VINEFLOWER-NOTICE.txt`
- 구현 기능: 없음. 조사와 로컬 실행만 수행했다.
- 주요 설계 결정:
  - SDK는 10.0.103이다. Windows Desktop 타기팅 팩은 10.0.3만 있어 대상 프레임워크를 `net10.0` / `net10.0-windows`로 정했다.
  - Java는 `C:\eGovFrame-3.5.1\bin\zulu8.31.0.1-jdk8.0.181\bin\java.exe` (1.8.0_181)이다. `JAVA_HOME`은 비어 있었다.
  - Vineflower 1.12.0은 Java 8에서 `UnsupportedClassVersionError`(class 61, 런타임 52)로 바로 실패했다. 성공한 디컴파일로 기록하지 않는다.
  - CFR 0.152는 Java 8에서 프로브 클래스를 디컴파일했다. jar 2,162,315바이트, MD5 `8A85ADA8CEC494121246805A5562B82B`.
  - 기본 엔진은 CFR, Vineflower는 Java 17 이상에서 바꾸는 구현으로 남긴다.
  - CFR은 실패해도 종료 코드 0인 경우가 있어, 생성된 `.java` 내용과 표준 오류를 성공 기준으로 본다.
  - 기본 `--hideutf true`는 한글을 `\u` 이스케이프로 출력했다. `--hideutf false`로 `return "안녕하세요";`를 확인한 뒤 그 옵션을 고정했다.
- 발생한 오류와 해결 방법:
  - PowerShell이 `java`/`javac`의 stderr를 오류로 감싼다. 버전 출력 자체는 정상이다.
  - `Set-Content -Encoding UTF8`로 만든 소스에 BOM이 들어가 `javac`가 `\ufeff`를 거부했다. 이후 소스는 BOM 없이 두고 컴파일러가 BOM을 제거하도록 했다.
- 빌드 및 테스트 결과: 솔루션 생성 전. CFR 로컬 실행은 성공, Vineflower 로컬 디컴파일은 실패.
- 미완료 기능: 애플리케이션 전체.
- 다음 작업 계획: 솔루션과 MVVM 화면, 엔진 서비스, 비교, 저장, 자동 테스트.

## 2. 솔루션, 서비스, UI, 자동 테스트

- 작업 일시: 2026-10-14, 1단계 이후 같은 날
- 작업 목적: 로컬 디컴파일과 좌우 비교, 저장까지 동작하는 Windows 프로그램을 만든다.
- 수정 및 생성 파일:
  - `JavaClassDiff.sln`
  - `src/JavaClassDiff.App`, `JavaClassDiff.Core`, `JavaClassDiff.Decompiler`, `JavaClassDiff.Diff`
  - `tests/JavaClassDiff.Tests`, `tests/fixtures/java`
  - `.gitignore`
- 구현 기능:
  - `.class` 두 개 선택, 확장자와 매직 넘버 검사, 같은 파일 안내, 진행 표시, 취소.
  - CFR로 A/B를 같은 옵션으로 디컴파일. 원본 SHA-256 전후 비교. 임시 폴더 `%TEMP%\JavaClassDiff\{guid}` 사용 후 삭제.
  - DiffPlex 줄 비교. 추가·삭제·수정 건수, 구간 이동, 공백 옵션. 표시 소스와 문자열 내용은 유지.
  - 가상화 리스트 한 줄에 좌우를 배치해 세로 스크롤을 맞춘다. 확대·축소, 차이점 목록, 결과 저장(HTML, Markdown, 텍스트, `.java`).
- 주요 설계 결정:
  - UI는 CommunityToolkit.Mvvm와 DI로 구성하고, 디컴파일·비교 로직은 App 프로젝트 밖에 둔다.
  - DiffPlex의 공백 무시 옵션은 문자열 안의 공백까지 바꿀 수 있어 쓰지 않는다. 키만 정규화하고 화면 텍스트는 원문이다.
  - 엔진 전환은 설정과 환경 변수로만 한다.
- 발생한 오류와 해결 방법:
  - SDK 10의 `dotnet new sln`이 `.slnx`를 만들어 `.sln` 추가가 실패했다. `--format sln`으로 다시 만들고 `.slnx`를 삭제했다.
  - 테스트 프로젝트가 `net10.0`이라 WPF 앱을 참조하지 못했다. `net10.0-windows`와 `UseWPF`로 바꿨다.
  - `UseWPF` 전역 using에 `System.IO`가 없어 테스트 컴파일이 실패했다. 테스트 csproj에 `System.IO` using을 추가했다.
  - `MainWindow.xaml.cs`에서 `TryGetClassFile`이 없어 CS0103이 났다. 메서드를 추가했다.
  - 실패한 WPF 증분 빌드에서 BG1002(baml 누락)가 났다. `dotnet clean`과 `obj` 삭제 후 다시 빌드했다.
  - `DecompileAsync`가 `IsBusy = true` 뒤에 `CanDecompile()`을 호출해, busy 조건 때문에 항상 경고 후 반환했다. 내부 검사는 `HasBothFiles()`로 바꿨다.
  - 첫 `dotnet test`는 6개 실패, 24개 통과. 위 busy 버그와 `--hideutf false` 수정 후 Debug 30개 통과.
- 빌드 및 테스트 결과: Debug `dotnet test JavaClassDiff.sln` 통과 30, 실패 0, 약 19초. 이 시점의 Release 재빌드와 GUI 실행은 아직 하지 않았다.
- 미완료 기능: README, WORK_LOG, Release 실행 확인, GUI 창 기동 확인. `.jar` 일괄 비교와 편집·병합은 1차 범위 밖.
- 다음 작업 계획: Release 테스트, 실행 파일 기동, 문서 작성.

## 3. Release 검증과 문서

- 작업 일시: 2026-10-14 17:43
- 작업 목적: 마지막 코드 정리 이후 Release 빌드와 창 기동을 확인하고 문서를 남긴다.
- 수정 및 생성 파일: `README.md`, `WORK_LOG.md`. 코드 쪽에서는 사용하지 않는 지역 변수만 제거된 상태였고, 그 변경을 이 Release 빌드로 다시 컴파일했다.
- 구현 기능: 새 기능 없음. 검증과 문서만 추가했다.
- 주요 설계 결정: 문서에 이 PC에서 Vineflower 디컴파일이 성공하지 않았다는 사실을 그대로 적는다.
- 발생한 오류와 해결 방법: 이 단계의 빌드·테스트·기동에서 새 오류는 없었다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln -c Release` : 통과 30, 실패 0, 건너뜀 0, 약 17초.
  - 출력: `src\JavaClassDiff.App\bin\Release\net10.0-windows\JavaClassDiff.exe`
  - 같은 폴더의 `tools\decompiler`에 CFR jar, Vineflower jar, 라이선스 파일이 복사됨.
  - 실행 파일을 띄운 뒤 UI Automation으로 창 제목 `Java Class Diff 1.0.0`과 버튼(파일 A, 파일 B, 디컴파일, 비교, 이전 차이, 다음 차이, 결과 저장, 취소, 환경 확인, 안내, 복사)을 확인했다. 확인 후 프로세스를 종료했다.
  - 파일 대화상자를 직접 눌러 고르거나, GUI에서 디컴파일 버튼을 눌러 화면 색을 눈으로 확인하는 절차는 하지 않았다. 그 흐름은 ViewModel 테스트와 CFR 통합 테스트로 확인했다.
- 미완료 기능:
  - `.jar` 및 여러 클래스 일괄 비교.
  - 코드 편집과 실제 병합.
  - 이 PC의 Java 8에서 Vineflower 디컴파일은 실패한다. Temurin 17 배포본에서의 성공은 4절에 기록했다.
  - GUI에서 파일 선택 대화상자와 디컴파일 버튼 클릭을 사람이 수행하는 절차.
  - 비교 옵션을 빠르게 연속으로 바꾸면 `QueueRecompare`가 겹칠 수 있다. 자동 테스트로 재현하지 않았다.
- 다음 작업 계획: Java 17 환경에서 Vineflower 경로를 검증하고, 필요하면 `.jar` 비교를 별도 기능으로 추가한다.

## 4. 설치 없는 배포본

- 작업 일시: 2026-10-15 09:52–10:18
- 작업 목적: .NET과 Java를 따로 설치하지 않고 실행할 수 있는 Windows x64 패키지를 만든다.
- 수정 및 생성 파일:
  - `src/JavaClassDiff.Decompiler/JavaLocator.cs`
  - `src/JavaClassDiff.Decompiler/ExternalJarDecompiler.cs`
  - `src/JavaClassDiff.Core/Services/ToolPathResolver.cs`
  - `src/JavaClassDiff.App/JavaClassDiff.App.csproj`
  - `src/JavaClassDiff.App/Properties/PublishProfiles/Portable-win-x64.pubxml`
  - `scripts/publish-portable.ps1`
  - `scripts/verify-portable.ps1`
  - `tests/JavaClassDiff.Tests/JavaLocatorTests.cs`
  - `README.md`, `README.txt`는 패키지 안에 생성
- 구현 기능:
  - Release, `win-x64`, self-contained, single-file 게시. 파일 버전 1.1.0.0.
  - 설정에 Java 경로가 없으면 실행 파일 옆의 `runtime\bin\java.exe`를 사용한다.
  - Eclipse Temurin 17 JRE `jdk-17.0.20.1+1`과 CFR, Vineflower jar를 배포 폴더에 포함한다.
  - `dist\JavaClassDiff-Portable-1.1.0-win-x64.zip` 생성. ZIP 106,567,520바이트, EXE 65,094,080바이트.
- 주요 설계 결정:
  - .NET 런타임만 단일 EXE에 넣는다. Java 런타임과 jar는 폴더로 둔다. 단일 파일이 Java까지 품는 방식은 쓰지 않는다.
  - 일반 빌드와 테스트는 RID 없이 유지한다. RID가 있을 때만 자체 포함 게시를 한다.
  - JRE는 Eclipse Temurin이다. GNU GPL 2.0 with Classpath Exception이며 패키지의 `runtime\legal`과 `LICENSES`에 고지한다. SHA256 `bc21a93923103cdaac93ee337b0ae4365e739fde36df823dd456bc67c8a9d352`.
  - 설정, 로그, 임시 파일은 실행 폴더에 쓰지 않는다.
- 발생한 오류와 해결 방법:
  - PowerShell 5가 BOM 없는 UTF-8 스크립트를 잘못 읽었다. 스크립트를 UTF-8 BOM으로 저장했다.
  - `$home`이 읽기 전용 자동 변수라 JRE 복사가 중단되었다. 변수 이름을 바꿨다.
- 빌드 및 테스트 결과:
  - `JavaLocatorTests`를 포함한 관련 테스트 14개 통과.
  - 패키지를 `dist\verify\공백 경로\JavaClassDiff-Portable`에 복사한 뒤, 프로세스 PATH를 `C:\Windows\System32;C:\Windows`만 남기고 `JAVA_HOME`을 비웠다. 이 PC의 사용자 설정 파일은 검사 중에 잠시 치워 두었다가 복원했다.
  - 포함된 `java.exe -version`은 Temurin 17.0.20.1이다.
  - 공백과 한글이 있는 `샘플 클래스` 경로의 `Greeting.class`를 포함 CFR로 디컴파일했고, 결과에 `안녕하세요`가 있다.
  - 같은 런타임으로 Vineflower 1.12.0이 `Greeting.java`를 만들었다.
  - EXE 창 제목은 `Java Class Diff 1.1.0`이고, 환경 안내는 `C:\WorkDoc\AI_DEV\Covi_decompiler\dist\verify\공백 경로\JavaClassDiff-Portable\runtime\bin\java.exe`를 가리켰다.
  - 런타임 폴더 없이 EXE만 실행하면 `runtime\bin\java.exe`가 필요하다는 안내가 나온다.
  - ZIP을 다른 폴더에 풀었고, 풀린 EXE의 SHA256이 패키지 EXE와 같다.
  - 이 PC의 Windows Defender 탐지 목록에서 JavaClassDiff 항목은 0건이었다. 다른 백신 제품은 확인하지 않았다.
  - 이 PC에는 .NET SDK와 Zulu Java 8이 설치되어 있다. 별도 가상 머신에서 SDK와 Java를 제거한 상태는 만들지 못했다. 검사 프로세스는 그 설치 경로를 PATH와 JAVA_HOME에서 빼고 포함된 런타임만 사용했다.
- 미완료 기능:
  - 배포본 GUI에서 파일 대화상자를 눌러 결과 저장 버튼을 실행하는 절차. 결과 저장 코드는 기존 단위 테스트로 확인되어 있다.
  - .NET과 Java가 전혀 없는 별도 PC에서의 재검증.
  - `.jar` 일괄 비교, 코드 편집, 실제 병합.
- 다음 작업 계획: 필요하면 결과 저장까지 배포본 GUI에서 한 번에 도는 자동 검사를 추가한다.

## 5. .Diff 아이콘

- 작업 일시: 2026-10-15 10:47 이후
- 작업 목적: 프로그램 표시 이름을 .Diff로 두고, 탐색기·창·작업 표시줄·Alt+Tab·배포 EXE에 같은 아이콘을 넣는다.
- 수정 및 생성 파일:
  - `src/JavaClassDiff.App/Assets/Diff.png`
  - `src/JavaClassDiff.App/Assets/Diff.ico`
  - `scripts/build-icon.ps1`
  - `src/JavaClassDiff.App/JavaClassDiff.App.csproj`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `src/JavaClassDiff.App/App.xaml.cs`
  - `scripts/publish-portable.ps1`, `scripts/verify-portable.ps1`
  - `README.md`
- 구현 기능:
  - 남색 바탕에 파란색·청록색 문서 두 개와 가운데 구분선을 둔 아이콘. 16, 20, 24, 32, 40, 48, 64, 128, 256 크기를 ICO에 넣었다.
  - `ApplicationIcon`과 WPF `Icon`에 같은 파일을 연결했다.
  - 창 제목과 제품 이름은 .Diff이다. 실행 파일 이름은 `JavaClassDiff.exe`로 유지했다.
- 주요 설계 결정:
  - 기존 브랜드 로고를 복제하지 않고, 코드 두 개를 비교한다는 의미만 담은 도형을 직접 그렸다.
  - 작은 크기에서는 접힌 모서리를 생략해 선이 뭉개지지 않게 했다.
  - ICO 이미지는 PNG가 아니라 32비트 DIB로 저장했다. PNG 방식은 Win32 리소스 컴파일러가 읽지 못했다.
- 발생한 오류와 해결 방법:
  - 처음 ICO는 디렉터리만 있고 이미지 본문이 빠졌다. PowerShell `BinaryWriter.Write`가 바이트 배열을 한 바이트로 처리했다. 스트림에 배열 길이만큼 직접 썼다.
  - 그 상태의 ICO로 빌드하면 `CS7065 Unable to read beyond the end of the stream`이 났다. DIB로 다시 만든 뒤 Release 빌드가 통과했다.
- 빌드 및 테스트 결과:
  - `dotnet build src/JavaClassDiff.App/JavaClassDiff.App.csproj -c Release` 성공.
  - Release EXE에서 추출한 32픽셀 아이콘의 (6,6) 색은 남색 (11,35,68)이다. 제품 이름은 .Diff, 파일 버전은 1.1.0.0이다.
  - Release EXE를 실행하면 창 제목이 `.Diff`이다.
  - 배포 EXE `dist\JavaClassDiff-Portable\JavaClassDiff.exe`도 같은 남색 아이콘과 제품 이름을 가진다. 크기는 65,496,713바이트이다.
  - 그 EXE를 실행하면 창 제목이 `.Diff`이고, 아이콘 리소스가 없으면 창 로드가 실패하는 경로로 기동에 성공했다.
  - ZIP `dist\JavaClassDiff-Portable-1.1.0-win-x64.zip`을 다시 만들었고 크기는 106,598,676바이트이다.
- 미완료 기능:
  - 작업 표시줄과 Alt+Tab 화면을 사람이 눈으로 확인하는 절차. 두 곳은 창 아이콘과 같은 리소스를 사용한다.
  - `.jar` 일괄 비교, 코드 편집, 실제 병합.
- 다음 작업 계획: 배포본에서 결과 저장까지 포함한 실행 검사를 이어서 할 수 있다.

## 6. 폴더 비교 업그레이드 (2026-10-16)

- 수정한 파일:
  - `src/JavaClassDiff.Core/Models/FolderComparison.cs` 추가
  - `src/JavaClassDiff.Core/Services/FolderComparisonService.cs` 추가
  - `src/JavaClassDiff.Core/Services/FolderReportWriter.cs` 추가
  - `src/JavaClassDiff.App/ViewModels/FolderFileItem.cs` 추가
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Folder.cs` 추가
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `tests/JavaClassDiff.Tests/FolderComparisonTests.cs` 추가
  - `README.md`, `WORK_LOG.md`
- 유지한 것: 프로젝트 이름, 네임스페이스, 단일 파일 비교, CFR/Vineflower 디컴파일러, DiffPlex 비교, EXE 아이콘, 게시 프로필, 단일 파일 결과 저장. 새 NuGet 패키지는 추가하지 않았다.
- 구현한 기능:
  - 기준 폴더와 비교 폴더를 입력하거나 찾아보기로 고른다. `.class`를 하위 폴더까지 수집하고 상대 경로로 짝짓는다.
  - 상태는 대기 중, 처리 중, 동일, 수정됨, A에만 존재, B에만 존재, 비교 오류이다.
  - SHA-256이 같으면 디컴파일하지 않고 동일로 둔다. 해시가 다르면 기존 디컴파일러와 Diff 서비스로 비교한다. 디컴파일 실패는 동일이 아니다.
  - 한 파일의 예외는 그 행만 오류로 남기고 다음 파일을 계속한다. 취소하면 아직 비교하지 않은 쌍은 대기 상태로 남는다.
  - 디컴파일러의 런타임 확인 캐시와 프로세스 실행을 확인한 뒤, 무제한 병렬 대신 한 파일씩 순서대로 처리했다. 전체 소스 문자열은 목록에 보관하지 않고, 선택한 행만 다시 디컴파일해 기존 좌우 화면에 표시한다.
  - 목록에는 상대 경로, 상태, 차이 수, 크기, 바이너리 해시 일치 여부가 있다. 상태 필터, 수정된 파일만, 경로 검색을 둔다.
  - 기존 좌우 코드, 중앙 스플리터, 세로 스크롤 동기화는 그대로 두고 그 위에 목록을 추가했다. 목록과 코드 사이에 가로 스플리터를 두었다.
  - 폴더 결과는 CSV, HTML, TXT로 저장한다.
- 빌드 및 테스트 결과:
  - `dotnet test tests/JavaClassDiff.Tests/JavaClassDiff.Tests.csproj` : 40개 통과, 0개 실패.
  - `dotnet build JavaClassDiff.sln -c Release` : 경고 0, 오류 0.
  - Release EXE를 실행해 UI Automation으로 창 제목 `.Diff`, 파일 A/B, 폴더 비교, 다시 비교, 폴더 결과, 이전/다음 차이, 결과 저장, 취소, 폴더 비교 결과 목록, 중앙 스플리터, 파일 A/B 코드 영역이 있는지 확인했다. 창 아이콘 리소스가 없으면 창 로드가 실패하므로 기동 성공은 아이콘 리소스 로드를 포함한다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 창에서 폴더를 고르고 비교 버튼을 눌러 대량 파일을 처리하는 클릭 시나리오. 짝짓기, 상태, 취소, 오류 격리, 목록 필터, 행 선택 후 상세 비교는 자동 테스트로 확인했다.
  - 목록과 코드 사이 가로 스플리터를 마우스로 끄는 동작. 좌우 중앙 스플리터는 기존 레이아웃 테스트가 통과했다.
  - 휴대용 ZIP을 다시 만들지는 않았다. 게시 프로필과 `ApplicationIcon` 설정은 바꾸지 않았다.

## 7. 저장 완료 창, 도구 모음 구분, 변경 파일 목록 (2026-10-20)

- 수정한 파일:
  - `src/JavaClassDiff.Core/Interfaces/Abstractions.cs`
  - `src/JavaClassDiff.Core/Models/FolderComparison.cs`
  - `src/JavaClassDiff.Core/Services/FolderComparisonService.cs`
  - `src/JavaClassDiff.App/Services/WpfFileDialogService.cs`
  - `src/JavaClassDiff.App/Services/ExplorerOpener.cs` 추가
  - `src/JavaClassDiff.App/Views/SaveCompletedWindow.xaml` 추가
  - `src/JavaClassDiff.App/Views/ButtonIcon.cs` 추가
  - `src/JavaClassDiff.App/Themes/AppTheme.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Folder.cs`
  - `src/JavaClassDiff.App/ViewModels/FolderFileItem.cs`
  - `src/JavaClassDiff.App/ViewModels/FolderTreeNode.cs` 추가
  - `tests/JavaClassDiff.Tests/FolderComparisonTests.cs`
  - `tests/JavaClassDiff.Tests/Support/Fakes.cs`
  - `README.md`, `WORK_LOG.md`
- 구현한 기능:
  - 단일 파일 저장과 폴더 결과 저장이 성공하면 완료 창에 저장 위치와 파일명을 보여 준다. 확인, 폴더 열기, 창 닫기는 모두 그 폴더를 연다. 저장이 실패하면 창을 열지 않는다. 탐색기를 열지 못해도 저장 성공은 유지한다.
  - 상단 버튼을 폴더, 단일, 보기로 나눴다. 단일 파일 저장에 쓰는 비교 결과는 폴더에서 파일을 골라 상세 화면을 봐도 바뀌지 않는다.
  - 폴더 목록은 기본적으로 동일한 파일을 숨긴다. 전체로 다시 볼 수 있다. 파일명과 Diff 보기는 키보드로 누를 수 있는 링크다.
  - 기준 수정일과 비교 수정일을 따로 보여 준다. 수정일 차이는 소스 수정 판정에 쓰지 않는다.
  - 목록의 세로·가로 칸 선을 없애고, 행은 마우스 올림과 선택 색으로만 구분한다.
  - 상세 비교는 기존 좌우 정렬, 색, 줄 번호, 스크롤 동기화, 중앙 스플리터를 유지하고 파일명과 이전·다음 차이, 소스 저장을 붙였다.
  - 버튼 아이콘은 프로젝트 안에 도형으로 그렸고 새 아이콘 패키지는 넣지 않았다.
- 빌드 및 테스트 결과:
  - `dotnet test tests/JavaClassDiff.Tests/JavaClassDiff.Tests.csproj` : 43개 통과, 0개 실패.
  - `dotnet build JavaClassDiff.sln -c Release` : 경고 0, 오류 0.
  - 완료 창을 테스트에서 만들어 제목, 저장 위치, 파일명이 보이는지 확인했다.
  - 없는 경로와 따옴표가 섞인 경로는 탐색기로 열지 않는다. 실제 폴더 경로는 정규화한 뒤 열기 함수에 전달되는 것까지 확인했다.
  - Release 프로그램을 실행해 폴더, 단일, 보기 그룹의 버튼과 폴더 비교 목록, 중앙 스플리터, 좌우 코드 영역이 있는지 확인했다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 프로그램에서 저장 버튼을 눌러 완료 창을 닫고 탐색기 창이 뜨는지. 저장 성공 후에만 창을 띄우는 동작과 창 내용은 자동 테스트로 확인했다.
  - 휴대용 ZIP은 다시 만들지 않았다.

## 자동 테스트가 다루는 항목

| 요구 항목 | 확인 방법 | 결과 |
| --- | --- | --- |
| 정상 class 두 개 | `MainViewModelTests`, `DecompilerIntegrationTests` | 통과 |
| 두 파일 디컴파일 | `Decompile_same_class_twice_is_identical_and_preserves_the_original` | 통과 |
| 동일 파일 비교 | 같은 테스트와 `Identical_decompilation_is_reported` | 통과 |
| 메서드 추가·삭제·로직·필드 변경 | `Method_addition_deletion_logic_and_field_changes_are_visible` (v1–v5) | 통과 |
| 손상된 class | `Truncated_class_is_rejected_by_the_engine`, inspector 매직 넘버 | 통과 |
| 엔진 jar 없음 | `Missing_engine_jar_is_reported`, ViewModel 시작 검사 | 통과 |
| Java 없음 | `Missing_java_runtime_is_reported` | 통과 |
| Vineflower와 Java 8 | `Vineflower_refuses_java_8_and_the_jar_cannot_start` | Java 8에서는 거절. Temurin 17 배포본에서는 Greeting 디컴파일 성공 |
| 결과 저장 | `Export_writes_java_sources_and_reports_without_touching_class_files` | 통과 |
| 원본 해시 유지 | inspector, 보고서, 디컴파일 통합 테스트 | 통과 |
| 한글 리터럴 | `Korean_string_literal_survives_decompilation` | 통과 |
| 제한 시간·취소 | `ProcessExecutorTests`, ViewModel 취소 | 통과 |
| 빌드와 창 기동 | Release 빌드와 UI Automation | 2026-10-16 Release 빌드 통과. 창 제목 `.Diff`와 폴더 비교 컨트롤 확인. 폴더 비교 버튼 클릭은 미실행 |
| 상대 경로 짝짓기 | `Matches_by_relative_path_and_keeps_same_names_in_other_folders_apart` | 통과. 같은 해시 2개는 디컴파일 호출 0회 |
| 수정·소스 동일·디컴파일 오류 | `Hash_difference_uses_decompiled_source_and_a_failure_does_not_stop_the_rest` | 통과 |
| 비교 취소 | `Cancel_leaves_the_remaining_pair_pending` | 통과 |
| 폴더 결과 저장 | `Missing_folder_is_an_error_row_and_export_contains_the_summary` | 통과. HTML 하나만 저장 |
| 목록 필터와 상세 비교 | `View_filters_modified_files_and_selection_loads_the_detail` | 통과 |
| HTML 리포트 | `Html_report_encodes_paths_and_keeps_identical_rows_out_of_the_default_view` | 통과 |
| 보기 버튼 선택 상태와 행 높이 | `Splitter_resizes_both_panes_and_keeps_ratio_when_the_window_grows` | 통과. 선택 버튼은 남색 배경, 행 높이 26 |

## 9. 버튼 크기, 저장 파일명, 접힌 Diff, 작업 모드 (2026-10-20)

- 수정한 파일:
  - `src/JavaClassDiff.Core/Services/FolderReportNames.cs` 추가
  - `src/JavaClassDiff.Core/Models/HtmlReportSaveChoice.cs` 추가
  - `src/JavaClassDiff.Core/Services/FolderReportWriter.cs`
  - `src/JavaClassDiff.Core/Interfaces/Abstractions.cs`
  - `src/JavaClassDiff.App/Views/HtmlReportSaveWindow.xaml` 추가
  - `src/JavaClassDiff.App/Services/WpfFileDialogService.cs`
  - `src/JavaClassDiff.App/Themes/AppTheme.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Folder.cs`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `tests/JavaClassDiff.Tests/FolderComparisonTests.cs`
  - `tests/JavaClassDiff.Tests/CompareLayoutTests.cs`
  - `tests/JavaClassDiff.Tests/MainViewModelTests.cs`
  - `tests/JavaClassDiff.Tests/Support/Fakes.cs`
  - `README.md`, `WORK_LOG.md`
- 구현한 기능:
  - 도구 모음 글자와 아이콘을 10에서 11, 버튼 최소 높이를 26에서 29로 키웠다. 폴더 목록 행 높이는 26을 유지했다.
  - HTML 저장은 기준 폴더 A의 마지막 디렉터리로 `이름_DiffReport.html`을 제안한다. 대화상자에서 파일명과 저장 위치를 바꿀 수 있고, 확장자는 한 번만 붙는다. 같은 이름이 있으면 덮어쓰기를 묻고, 취소를 하면 파일을 만들지 않는다. 저장이 성공한 뒤에만 완료 창과 폴더 열기가 이어진다.
  - 리포트의 상세 Diff는 처음에 모두 접힌다. Diff 보기는 그 파일만 펼치고, 전체 상세 펼치기와 접기가 있다.
  - 작업 모드는 폴더 비교가 기본이다. 라디오로 바꾸면 그 모드의 입력과 버튼만 보인다. 경로는 지우지 않고, 모드 전환만으로 비교가 시작되지 않는다. 진행 중이면 확인 후 취소한다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 46개 통과, 0개 실패.
  - `dotnet build JavaClassDiff.sln -c Release` : 경고 0, 오류 0.
  - 파일명 규칙, 저장 대화상자의 기본 이름, 사용자 파일명, 확장자 중복 없음, 덮어쓰기 거부와 저장 취소, 모드 전환 후 경로와 결과 유지를 테스트로 확인했다.
  - 창 테스트에서 폴더 도구가 보이고 단일 도구가 숨겨진 상태, 전환 후 반대, 행 높이 26, 버튼 글자 11과 높이 29를 확인했다.
  - 작성기로 만든 HTML을 Edge로 열었다. 동일 파일은 숨겨져 있고, 변경 파일의 상세 Diff는 모두 접혀 있었다. 전체 보기, 전체 상세 펼치기, 전체 상세 접기 버튼이 보였다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 프로그램에서 저장 대화상자를 직접 눌러 완료 창과 탐색기 열기를 확인하지 않았다. 저장 성공 후에만 완료 창을 여는 기존 경로는 유지했다.
  - 브라우저에서 Diff 보기와 전체 상세 버튼을 마우스로 누르지 않았다.

## 10. 휴대용 배포본 (2026-10-20)

- `scripts/publish-portable.ps1`로 설치 없는 패키지를 다시 만들었다.
- 폴더: `dist\JavaClassDiff-Portable`
- ZIP: `dist\JavaClassDiff-Portable-1.1.0-win-x64.zip` 106,629,665바이트
- EXE: 65,529,096바이트. 파일 버전 1.1.0.0. 창 제목 `.Diff`
- JRE: Eclipse Temurin `jdk-17.0.20.1+1`
- `scripts/verify-portable.ps1` 결과: 공백 경로에서 포함 Java 17 실행, CFR 한글 리터럴, Vineflower, 창이 배포본 `runtime\bin\java.exe`를 사용함. 런타임을 뺀 복사본은 `runtime\bin\java.exe`가 필요하다는 안내를 표시했다. Defender 탐지 0건.

## 8. 보기 상태, 화면 밀도, HTML 리포트 (2026-10-20)

- 수정한 파일:
  - `src/JavaClassDiff.App/Views/ButtonIcon.cs`
  - `src/JavaClassDiff.App/Themes/AppTheme.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Folder.cs`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `src/JavaClassDiff.Core/Services/FolderReportWriter.cs`
  - `tests/JavaClassDiff.Tests/FolderComparisonTests.cs`
  - `tests/JavaClassDiff.Tests/CompareLayoutTests.cs`
  - `README.md`, `WORK_LOG.md`
- 구현한 기능:
  - 전체와 변경 파일만은 하나만 선택된다. 폴더 트리와 상세 Diff는 따로 켜고 끈다. 선택된 버튼은 남색 배경, 흰 글자, 청록 테두리다. 마우스 올림은 선택되지 않은 버튼만 회색이다.
  - 도구 모음 글자는 13에서 10, 아이콘은 14에서 10, 버튼 최소 높이는 32에서 26이다. 창 제목과 비교 요약 글자는 그대로 두었다. 아이콘은 약 30% 줄였고, 한글 가독성 때문에 글자는 그보다 적게 줄였다.
  - 폴더 목록 행 높이는 32에서 26이다. 칸 선은 없고, 긴 경로는 말줄임과 툴팁을 유지한다.
  - 경로 입력의 찾아보기에 폴더 아이콘을 붙였다. 코드 영역의 복사 버튼은 디컴파일 소스를 클립보드에 넣으므로 소스 복사로 바꿨다.
  - 폴더 비교 저장은 `folder-comparison.html`만 만든다. 단일 파일의 Java, HTML, Markdown, TXT 저장은 그대로다.
  - 리포트 상단에 기준 폴더(A), 비교 폴더(B)의 전체 경로와 색이 있는 요약 개수가 있다. 표는 상대 경로, 상태, 차이점, 바이너리, 오류, Diff 보기다. 바이너리는 SHA-256 기준이다. 차이점 개수는 동일·수정됨만 숫자이고 그 외는 `-`이다.
  - 동일 파일 행은 처음에 숨긴다. 전체 보기는 페이지를 다시 만들지 않고 행만 보여 준다. 요약 숫자는 바뀌지 않는다. JavaScript가 꺼져 있어도 요약과 변경 파일은 보인다.
  - Diff 보기는 `diff-1` 형태의 앵커로 이동하고 해당 상세를 연다. 변경된 파일은 좌우 소스, 줄 번호, 추가·삭제·수정 색이 들어 있다. 해시가 같은 동일 파일은 소스 전문을 넣지 않고 동일하다는 설명만 넣는다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 44개 통과, 0개 실패.
  - `dotnet build JavaClassDiff.sln -c Release` : 경고 0, 오류 0.
  - 창 테스트에서 변경 파일만 버튼의 배경이 남색이고, 전체를 누르면 선택이 넘어가며, 폴더 트리를 켜도 상세 Diff 선택은 유지되는 것을 확인했다. 찾아보기 아이콘과 소스 복사 버튼 두 개, 행 높이 26도 확인했다.
  - 리포트 작성기로 만든 `output/html-report-check/folder-comparison.html`을 Edge로 열었다. 한글 경로, 색이 있는 요약, 변경 파일 4개, 좌우 Diff가 보였고 동일 파일은 목록에 없었다. 같은 페이지에서 전체 보기 스크립트를 실행한 화면에는 동일 파일이 나타났고 요약 숫자는 그대로였다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 프로그램에서 HTML 리포트 버튼을 눌러 저장한 뒤 탐색기가 열리는지.
  - 브라우저에서 전체 보기 버튼을 마우스로 누르는 동작. 스크립트 실행 결과만 화면으로 확인했다.
  - 휴대용 ZIP은 다시 만들지 않았다.

## 11. 단일 파일 디컴파일 모드 (2026-12-16)

- 수정한 파일:
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Folder.cs`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `tests/JavaClassDiff.Tests/MainViewModelTests.cs`
  - `tests/JavaClassDiff.Tests/CompareLayoutTests.cs`
  - `README.md`, `WORK_LOG.md`
- 구현한 기능:
  - 작업 모드 맨 앞에 **단일 파일 디컴파일**을 추가했다. 순서는 단일 파일 디컴파일, 폴더 비교, 단일 파일 비교다. 기본 선택은 폴더 비교다.
  - 이 모드는 `.class` 파일 하나만 디컴파일한다. 오른쪽 코드 영역, 비교 옵션, 차이 목록은 숨긴다. 파일, 디컴파일, 취소, 소스 저장만 보인다.
  - 디컴파일 결과는 기존 두 파일 비교 결과와 따로 둔다. 단일 파일 비교로 돌아가면 이전 비교가 다시 보이고, 디컴파일 모드로 돌아오면 그 파일의 소스가 다시 보인다.
  - 소스 저장은 디컴파일한 파일의 Java 소스만 담고, 비교 파일 B와 비교 수행 표시는 넣지 않는다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 47개 통과, 0개 실패.
  - `dotnet build JavaClassDiff.sln -c Release` : 경고 0, 오류 0.
  - `Decompile_one_file_keeps_the_earlier_comparison`에서 파일 하나만으로 디컴파일되고, 단일 파일 비교의 이전 요약과 좌우 소스가 돌아온 뒤, 디컴파일 모드에서 그 소스만 다시 보이는 것을 확인했다.
  - 창 테스트에서 기본은 디컴파일 도구가 숨겨지고, 단일 파일 디컴파일을 고르면 그 도구만 보이며 오른쪽 열 너비가 0인 것을 확인했다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 프로그램에서 라디오와 디컴파일 버튼을 직접 누르지 않았다.
  - 휴대용 ZIP은 다시 만들지 않았다.

## 12. .NET DLL 디컴파일 (2026-12-16)

- 수정한 파일:
  - `src/JavaClassDiff.Decompiler/JavaClassDiff.Decompiler.csproj`
  - `src/JavaClassDiff.Decompiler/DotNetAssemblyDecompiler.cs` 추가
  - `src/JavaClassDiff.Core/Models/DotNetAssembly.cs` 추가
  - `src/JavaClassDiff.Core/Interfaces/Abstractions.cs`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Folder.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Assembly.cs` 추가
  - `src/JavaClassDiff.App/ViewModels/AssemblyNodeViewModel.cs` 추가
  - `src/JavaClassDiff.App/Services/WpfFileDialogService.cs`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `tests/JavaClassDiff.Tests/DotNetDecompilerTests.cs` 추가
  - `tests/JavaClassDiff.Tests/CompareLayoutTests.cs`
  - `tests/JavaClassDiff.Tests/Support/Fakes.cs`
  - `README.md`, `WORK_LOG.md`
- 구현한 기능:
  - 작업 모드 맨 앞에 **DLL 디컴파일**을 추가했다. 기본 선택은 폴더 비교다.
  - .NET DLL, EXE, WINMD를 열면 어셈블리, 네임스페이스, 형식, 필드, 속성, 이벤트, 메서드 트리가 나온다. 항목을 고르면 ILSpy 엔진이 C# 소스를 만든다.
  - 검색, 컴파일러 생성 멤버 표시, 전체 소스, 소스 저장, 소스 복사, 프로젝트 저장, 취소가 있다. 프로젝트 저장은 형식별 `.cs`와 프로젝트 파일을 폴더에 쓴다.
  - 관리되는 어셈블리가 아니면 안내하고 끝낸다. 모드를 바꿔도 연 어셈블리와 기존 비교 결과는 남는다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 51개 통과, 0개 실패.
  - `dotnet build JavaClassDiff.sln -c Release` : 경고 0, 오류 0.
  - `JavaClassDiff.Core.dll`에서 `Sha256Hasher`와 `Compute`가 C#로 복원되고, 프로젝트 저장에 `.csproj`와 그 형식이 들어가는 것을 확인했다. 텍스트를 `.dll`로 저장한 파일은 관리되는 어셈블리가 아니라는 안내가 나왔다.
  - 창 테스트에서 기본은 DLL 도구가 숨겨지고, DLL 디컴파일을 고르면 그 도구와 어셈블리 트리가 보이는 것을 확인했다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 프로그램에서 DLL을 끌어다 놓고 트리를 직접 누르지 않았다.
  - 휴대용 ZIP은 다시 만들지 않았다.

## 13. 코드 강조, F12 이동, 리포트 가운데 고정 (2026-12-16)

- 수정한 파일:
  - `src/JavaClassDiff.Core/Services/CodeSyntax.cs` 추가
  - `src/JavaClassDiff.Core/Services/FolderReportWriter.cs`
  - `src/JavaClassDiff.Core/Services/ComparisonReportWriter.cs`
  - `src/JavaClassDiff.App/Views/DiffCodeRow.xaml.cs`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml.cs`
  - `src/JavaClassDiff.App/ViewModels/DiffRowItem.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.Folder.cs`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `tests/JavaClassDiff.Tests/CodeSyntaxTests.cs` 추가
  - `tests/JavaClassDiff.Tests/MainViewModelTests.cs`
  - `tests/JavaClassDiff.Tests/ReportWriterTests.cs`
  - `tests/JavaClassDiff.Tests/FolderComparisonTests.cs`
  - `README.md`, `WORK_LOG.md`
- 구현한 기능:
  - 코드 줄의 키워드, 문자열, 주석, 숫자를 색으로 구분한다. Java와 C# 키워드를 모드에 맞게 쓴다.
  - 현재 소스에 정의가 있는 메서드는 밑줄로 표시된다. 그 줄을 선택하고 F12를 누르거나 밑줄을 누르면 정의로 이동한다. 같은 이름의 정의가 여러 개면 다시 눌러 다음 정의로 간다.
  - 폴더 HTML 리포트와 단일 파일 HTML 리포트의 좌우 코드는 같은 너비로 고정된다. 가운데 경계는 그 자리에 남고, 긴 줄은 각 칸 안에서 가로로 스크롤한다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 54개 통과, 0개 실패. Debug 앱까지 컴파일됐다.
  - Release 라이브러리는 컴파일됐다. 실행 중인 JavaClassDiff가 `bin\Release\net10.0-windows`의 DLL을 잠가 앱 폴더로 복사하는 단계는 실패했다.
  - `save()` 호출에서 정의 줄로 이동하는 것, 선언과 호출을 구분하는 것, 두 HTML에 `table-layout:fixed`와 가운데 `split` 칸이 있는 것을 확인했다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 창에서 F12와 색을 눈으로 확인하지 않았다.
  - 브라우저에서 리포트 가운데 경계를 마우스로 스크롤해 확인하지 않았다. 칸 너비와 칸 안 가로 스크롤은 작성된 HTML 규칙으로 확인했다.

## 14. 선택 후 F12, 소스 복사, Visual Studio 색 (2026-12-16)

- 수정한 파일:
  - `src/JavaClassDiff.Core/Services/CodeSyntax.cs`
  - `src/JavaClassDiff.App/Services/CodeTextMetrics.cs`
  - `src/JavaClassDiff.App/Views/DiffCodeRow.xaml`
  - `src/JavaClassDiff.App/Views/DiffCodeRow.xaml.cs`
  - `src/JavaClassDiff.App/ViewModels/DiffRowItem.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml.cs`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `tests/JavaClassDiff.Tests/CodeSyntaxTests.cs`
  - `tests/JavaClassDiff.Tests/MainViewModelTests.cs`
  - `README.md`, `WORK_LOG.md`
- 구현한 기능:
  - 메서드 밑줄과 클릭 이동을 없앴다. 더블클릭으로 메서드 이름이 선택되고, 그 상태에서 F12를 누르면 정의로 이동한다.
  - 코드 위를 드래그하면 범위가 선택되고 Ctrl+C로 그 범위만 복사된다. 글자 슬라이더는 코드 글자 크기를 바꾼다.
  - 색은 Visual Studio 2022 라이트 테마 기준이다. 키워드 파랑, 제어문 보라, 문자열 빨강, 주석 초록, 문서 주석 올리브, 숫자 청록, 형식 틸, 메서드 갈색, 변수 남색이다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 54개 통과, 0개 실패. Debug 앱이 다시 컴파일됐다.
- 이번에 실행하지 않은 확인:
  - 실행 중인 창에서 더블클릭, F12, 드래그 복사를 눈으로 확인하지 않았다.

## 15. 코드 클릭 선택 오류 수정 (2026-12-16)

- 수정한 파일:
  - `src/JavaClassDiff.App/Services/CodeTextMetrics.cs`
  - `src/JavaClassDiff.App/Services/ElementTree.cs` 추가
  - `src/JavaClassDiff.App/Views/DiffCodeRow.xaml.cs`
  - `src/JavaClassDiff.App/MainWindow.xaml.cs`
  - `tests/JavaClassDiff.Tests/CodeSyntaxTests.cs`
- 구현한 기능:
  - 글자 Run을 화면 요소로 올라가며 나던 오류 창을 없앴다.
  - 클릭은 그 위치의 커서만 두고, 4픽셀 넘게 드래그할 때만 범위를 선택한다. 클릭 위치가 줄 끝으로 튀지 않는다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 55개 통과, 0개 실패.

## 16. 정의 이동, 줄 간격, Ctrl+F (2026-12-16)

- 수정한 파일:
  - `src/JavaClassDiff.Core/Services/CodeSyntax.cs`
  - `src/JavaClassDiff.App/Services/CodeTextMetrics.cs`
  - `src/JavaClassDiff.App/Behaviors/ScrollIntoViewBehavior.cs`
  - `src/JavaClassDiff.App/ViewModels/MainViewModel.cs`
  - `src/JavaClassDiff.App/MainWindow.xaml`
  - `src/JavaClassDiff.App/MainWindow.xaml.cs`
  - `src/JavaClassDiff.App/Views/HelpWindow.xaml`
  - `tests/JavaClassDiff.Tests/CodeSyntaxTests.cs`
  - `tests/JavaClassDiff.Tests/MainViewModelTests.cs`
  - `README.md`
- 구현한 기능:
  - F12는 커서나 선택 범위 안의 메서드 이름으로 정의에 가고, 그 이름을 선택한 뒤 화면으로 스크롤한다. 반환 형식이 윗줄에 있거나 인터페이스 구현처럼 점이 있는 선언도 찾는다.
  - 코드 줄 높이를 글꼴의 기본 줄 높이로 줄여 Visual Studio 편집기에 맞춘다.
  - Ctrl+F는 선택한 문자로 검색을 연다. Enter와 F3은 다음, Shift+F3은 이전 일치로 이동한다.
- 빌드 및 테스트 결과:
  - `dotnet test JavaClassDiff.sln` : 57개 통과, 0개 실패.

## 17. 찾기 정렬과 화면 밖 이동 (2026-12-16)

- 찾기 칸, 개수, 이전, 다음, 닫기를 한 줄에 맞추고, 아이콘이 없는 버튼 글자가 가운데 오게 했다.
- 이전은 지금 일치보다 앞, 다음은 뒤로만 이동한다. 화면 밖 일치는 줄 가운데로 세로 스크롤하고, 긴 줄은 그 글자가 보이게 가로로도 맞춘다. 숨긴 오른쪽 창이 스크롤을 끌어가지 않는다.

## 18. Visual Studio식 F12 (2026-12-16)

- F12는 커서 아래 이름의 정의로 이동한다. 호출은 인자 개수가 같은 메서드를 고르고, 이미 그 정의 위에 있으면 다른 오버로드로 넘어가지 않는다.
- 메서드 외에 형식, 필드, 속성, 지역 변수, 매개 변수도 현재 소스 안에서 찾는다. Ctrl+- 와 마우스 뒤로 가기는 이전 위치, Ctrl+Shift+- 와 마우스 앞으로 가기는 다시 그 정의로 이동한다.
- `dotnet test JavaClassDiff.sln` : 59개 통과, 0개 실패.

## 19. 찾기 칸, F2/F3, 빨간 점 (2026-12-16)

- 찾기 칸을 360px로 넓히고, 이전 F2, 다음 F3, 닫기 글자를 버튼 가운데에 맞춘다. F2는 이전 일치, F3은 다음 일치다.
- 일치가 없으면 찾기 칸에 문구를 두지 않고 "일치하는 파일 없습니다." 팝업을 띄운다. 일치한 줄 번호 왼쪽에 빨간 점을 표시하고, 닫으면 지운다. 작업 모드를 바꾸면 찾기 문구와 점을 초기화한다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 20. 검색 점, 언어 표시, 안내 위치 (2026-12-16)

- 검색 일치마다 줄 번호 옆에 빨간 점을 하나씩 그린다. 한 줄에 세 번 나오면 점 세 개, 세 줄에 한 번씩이면 그 세 줄에 각각 점 하나다.
- 작업 모드는 C# DLL 디컴파일, Java 단일 파일 디컴파일, Java 폴더 비교, Java 단일 파일 비교로 표시하고, 아래 도구 줄의 DLL, 디컴, 폴더, 단일 글자는 C# 또는 Java 표시로 바꿨다.
- 환경 확인 버튼은 숨기고, 안내 버튼은 글자 크기 조절 옆으로 옮겼다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 21. DLL 트리 펼치기 접기 (2026-12-16)

- DLL 디컴파일 트리 오른쪽 위에 모두 펼치기, 모두 접기 아이콘을 넣었다. 트리가 그 상태에 맞춰 열리고 닫힌다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 22. DLL에서 폴더 비교로 돌아올 때 편집기 (2026-12-16)

- C# DLL 소스가 폴더 비교 좌우 편집기에 남지 않게 했다. 폴더에서 열어 둔 파일이 있으면 그 비교를 다시 보여주고, 없으면 폴더 비교 안내만 남긴다. DLL 화면으로 돌아가면 보던 C# 소스가 다시 나온다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 23. 시작 모드를 C# DLL 디컴파일로 (2026-12-16)

- 앱을 열면 C# DLL 디컴파일로 시작한다. 왼쪽은 어셈블리 트리, 오른쪽 비교 칸은 접히고, DLL 또는 EXE를 열라는 안내가 나온다.
- 폴더 비교를 고르면 이전과 같이 좌우 비교 화면이 돌아온다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 24. 리포트 가운데 고정 되돌림 (2026-12-16)

- 폴더 HTML 리포트와 단일 파일 HTML 리포트의 좌우 칸 너비 고정, 가운데 세로선, 칸 안 가로 스크롤을 뺐다. 긴 줄은 다시 칸 안에서 줄바꿈된다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 25. 비교 폴더 트리 (2026-12-16)

- 폴더 비교의 폴더 트리를 폴더·파일 아이콘, 펼치기 화살표, 하위 연결선, 오른쪽 상태 표시로 바꿨다. 오른쪽 위에서 전체를 펼치거나 접을 수 있다. B에만 있는 파일은 new로 표시한다.
- HTML 리포트 위쪽에도 같은 트리를 넣었다. 동일한 파일 가지는 기본으로 숨기고, 전체 보기로 다시 나온다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 26. 폴더 트리 이름 표시 (2026-12-16)

- 폴더 트리에 화살표만 보이던 것을 고쳤다. 각 줄에 폴더·파일 이름, 아이콘, 상태 표시가 다시 나온다.
- `dotnet test JavaClassDiff.sln --filter CompareLayoutTests` : 2개 통과, 0개 실패.

## 27. 단계별 펼치기, 리포트 코드 색 (2026-12-16)

- 폴더 트리와 DLL 트리의 펼치기·접기는 한 번에 전체가 아니라 보이는 단계 하나씩 열리고 닫힌다.
- 세로 스크롤이 생기면 그 버튼은 스크롤 너비만큼 왼쪽으로 이동한다.
- 폴더 HTML 리포트와 단일 파일 HTML 리포트의 코드는 편집기와 같은 색으로 표시된다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 28. 폴더 비교 뒤 DLL 화면 (2026-12-16)

- 폴더 목록 높이를 조절한 뒤 DLL 디컴파일로 돌아오면 그 빈 칸이 남던 것을 고쳤다. 목록 칸은 접히고 코드 영역이 창을 채운다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 29. DLL 트리 너비가 비교 화면에 남음 (2026-12-16)

- DLL 디컴파일에서 트리 너비를 조절한 뒤 단일 파일 비교로 가면 왼쪽에 빈 칸이 남던 것을 고쳤다. 다른 모드에서는 트리 칸이 접힌다.
- `dotnet test JavaClassDiff.sln` : 60개 통과, 0개 실패.

## 30. 폴더 밖 탐색과 임의 실행 차단 (2026-12-16)

- 폴더 비교는 선택한 폴더 안의 `.class`만 읽는다. 바로가기와 정션은 따라가지 않고, `..`로 폴더 밖을 가리키는 경로는 비교 목록에 넣지 않는다.
- Java 실행 파일은 이름이 `java.exe`인 경로만 쓴다. 설정이나 환경 변수에 다른 실행 파일이 있으면 무시하고 앱에 포함된 Java, `JAVA_HOME`, 설치 Java 순으로 찾는다.
- 디컴파일 엔진은 확장자가 `.jar`인 파일만 실행한다.
- 탐색기로 폴더를 열 때 셸 문자열 대신 경로 인자만 넘긴다.
- HTML 리포트의 사용자 글자는 계속 이스케이프하고, Java 프로세스는 인자 목록으로 실행한다. .NET DLL은 메모리에서 읽고 어셈블리로 로드하지 않는다.
- `dotnet test JavaClassDiff.sln` : 62개 통과, 0개 실패.

## 31. 상단 차이 위치 숨김 (2026-12-16)

- 창 위쪽의 `차이 1 / 109` 표시를 숨겼다. 글자 크기와 안내는 그대로 둔다.

## 32. 하단 안내와 차이 목록 숨김 (2026-12-16)

- 창 아래의 `비교할 .class 파일 두 개를 선택하세요.` 안내를 숨겼다. Java 경로 표시는 그대로 둔다.
- 구분, 왼쪽 줄, 오른쪽 줄, 내용이 나오는 차이 목록을 숨겼다.

## 33. 폴더 비교 보기 기본값 (2026-12-16)

- 폴더 비교의 보기는 전체 파일이 기본이다. 변경 파일만을 누르면 동일한 파일을 숨긴다.

## 34. 폴더 트리에 비교 표기 (2026-12-16)

- 폴더 트리를 켜면 파일 줄에 목록과 같이 비교 결과, 기준 수정일, 비교 수정일, 차이점, Diff 보기가 나온다.

## 35. 목록과 트리의 Diff 버튼 제거 (2026-12-16)

- 목록과 폴더 트리에서 Diff 보기 버튼을 뺐다. 차이점 숫자는 남고, 파일명을 누르면 비교가 열린다.

## 36. 휴대용 배포본 (2026-12-16)

- `scripts/publish-portable.ps1`로 설치 없는 패키지를 다시 만들었다.
- 폴더: `dist\JavaClassDiff-Portable`
- ZIP: `dist\JavaClassDiff-Portable-1.1.0-win-x64.zip` 108,307,896바이트
- EXE: 67,133,494바이트, 파일 버전 1.1.0.0, 제품 이름 .Diff
- Java: Eclipse Temurin `jdk-17.0.21.1+2`
- `scripts/verify-portable.ps1` 결과: 공백 경로에서 포함 Java 17 실행, CFR 한글 리터럴, Vineflower, 창이 배포본 `runtime\bin\java.exe`를 사용함. 런타임을 뺀 복사본은 `runtime\bin\java.exe`가 필요하다는 안내를 표시했다. Defender 탐지 0건.

## 37. 실행 파일 하나 배포 (2026-12-16)

- Java, CFR, Vineflower를 `JavaClassDiff.exe` 안에 넣었다. 압축을 풀지 않고 그 파일만 실행한다.
- 처음 실행할 때 `%LocalAppData%\JavaClassDiff\runtime-bundle`에 Java와 엔진을 푼다. 다음 실행은 그 폴더를 다시 쓴다.
- 결과: `dist\JavaClassDiff.exe` 115,693,331바이트. 파일 버전 1.1.0.0, 제품 이름 .Diff, Temurin `jdk-17.0.21.1+2`.
- 공백 경로의 실행 파일만으로 창이 포함 Java를 가리켰고, CFR 한글 리터럴과 Vineflower가 동작했다. Defender 탐지 0건.

## 38. 실행 파일 이름 DecompDiff (2026-12-16)

- 실행 파일, 솔루션, 프로젝트, 네임스페이스를 `DecompDiff`로 바꿨다. 창 제목과 제품 이름은 .Diff이다.
- 설정과 Java 런타임 폴더는 `%LocalAppData%\DecompDiff`다. 이전에 풀어 둔 Java와 설정은 그 폴더로 옮긴다.
- 결과: `dist\DecompDiff.exe` 115,693,083바이트. 공백 경로에서 포함 Java, CFR 한글, Vineflower를 확인했다. 테스트 63개 통과.

## 39. 실행 파일 CS.Decomp, 창 이름 CS.DecompDiff (2026-12-16)

- 실행 파일 이름을 `CS.Decomp.exe`로 바꿨다. 창 제목, 안내, 메시지 창은 CS.DecompDiff이다.
- 결과: `dist\CS.Decomp.exe` 115,693,075바이트. 공백 경로에서 창 제목 CS.DecompDiff와 포함 Java를 확인했다. 테스트 63개 통과.

## 40. 버전 1.0.0과 창 왼쪽 아래 표시 (2026-12-16)

- 프로그램 버전을 1.0.0으로 맞췄다. 이후 작은 수정은 1.0.x, 기능 추가는 1.x.0, 큰 변경은 x.0.0으로 올린다.
- 창 왼쪽 아래에 버전을 표시한다. 하단 상태 문구와 차이 목록은 계속 숨긴다.
- 결과: `dist\CS.Decomp.exe` 115,693,587바이트, 파일 버전 1.0.0.0. 공백 경로에서 창 제목 CS.DecompDiff와 포함 Java를 확인했다. 테스트 63개 통과.

## 41. 창 표시 이름 CS.Decomp (2026-12-16)

- 창 제목, 처음 실행 창, 오류 메시지, 사용 안내, 폴더 리포트 제목을 CS.Decomp으로 바꿨다.
- 표시 변경이라 버전은 1.0.1이다.
- 결과: `dist\CS.Decomp.exe` 115,693,597바이트, 파일 버전 1.0.1.0. 공백 경로에서 창 제목 CS.Decomp과 포함 Java를 확인했다. 테스트 63개 통과.

## 42. .NET 런타임 10.0.16 (2026-12-16)

- 설치되어 있던 SDK는 10.0.403, 런타임은 10.0.14였다. 2026-12-08 보안 패치인 SDK 10.0.405와 런타임 10.0.16으로 맞췄다.
- 배포 실행 파일은 .NET 런타임 10.0.16과 Windows Desktop 10.0.16을 포함한다. `Microsoft.Extensions.DependencyInjection`은 10.0.16이다.
- 보안 패치라 프로그램 버전은 1.0.2이다.
- 결과: `dist\CS.Decomp.exe` 115,700,651바이트, 파일 버전 1.0.2.0. 공백 경로에서 창 제목 CS.Decomp과 포함 Java를 확인했다. NuGet 취약 패키지는 없었다. 테스트 63개 통과.
