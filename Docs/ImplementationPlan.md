# 구현 작업 지시

현재 작업자와 세션 전달 방식은 [AGENTS.md](../AGENTS.md), 완료·진행·미검증 상태는 [구현 현황](CurrentStatus.md)을 기준으로 한다. 이 문서는 담당 범위와 구현·인계 계약을 정의하며, 이미 구현한 기능을 다시 작업하라는 지시가 아니다.

## v1.0.0 정식 범위와 상태

현재 구현된 기본 Git 작업과 최신 앱 업데이트 UI를 첫 정식 v1.0.0의 범위로 정했다. 스테이징된 파일 다중 선택·일괄 해제, 태그 Push 후보와 버튼 활성 조건, Dignus.Log 2.0.0 반영을 포함한다. 기능·미확인 동작은 [구현 현황](CurrentStatus.md), 실제 생성·게시 상태와 과거 배포는 [릴리스 기록](Releases.md)을 따른다. 배포 파일 생성은 사용자 승인 범위이며 추가 검증은 재개하지 않는다.

아래 담당별 계약과 완료 기능 절은 기존 구현의 유지 기준이다. 과거 지시를 새 작업으로 재개하지 않으며 새 변경은 사용자가 요청한 범위에서만 진행한다.

## 공통 계약

- 사용자의 최신 요청과 총괄이 확정한 최종 계약을 적용한다. 이전 큐 메시지나 과거 컴파일 오류 보고를 근거로 완료된 변경을 되돌리지 않는다.
- **현재는 추가 검증을 수행하지 않는다.** 빌드·테스트·임시 저장소 하네스·UI 실행·캡처·정적 검사·diff check·리소스 대조는 사용자가 다시 요청한 범위에서만 수행한다. 필요한 파일 읽기·편집과 요청된 배포 파일 생성은 별도 검증으로 확대하지 않는다.
- 화면 책임은 [Avalonia MVP 적용](AvaloniaMvpAdoption.md)을 따른다. Git 검증·저장소 파일 I/O는 Core, 앱 버전·업데이트 실행은 App 배포 인프라, 비동기·큐·결과 적용 순서는 Presenter, 바인딩 상태는 화면 모델, 표시 문구·입력 연결은 View에 둔다. 남은 레거시 이행은 기능 변경 범위에서 진행한다.
- [코딩 컨벤션](CodingConvention.md)을 따르고 `DataContainer/Generated`는 직접 수정하지 않는다. 비동기 요청 버전·저장소·선택 검사는 각각의 조건과 얼리 리턴으로 유지한다.
- 변경 명령은 [저장소별 Git 작업 큐](GitOperationQueue.md)에 연결하고 실행 직전에 고정 대상과 Git 상태를 다시 확인한다. 읽기 조회를 변경 큐에 넣어 화면 표시를 늦추지 않는다.
- 첫 화면은 Local Changes를 먼저 표시하고 다른 영역은 필요한 시점에 읽는다. 늦은 응답을 버리고 같은 상태의 중복 조회를 줄인다. [저장소 전환 응답성](../Design/RepositorySwitchResponsiveness.md)을 따른다.
- 결과·오류는 [공통 상태 메시지](../Design/GitClientWorkflow.md#공통-상태-메시지), 간격·버튼·메뉴는 [UI 일관성](../Design/UIConsistency.md)을 따른다. 입력 확인과 진행 상황은 해당 대화상자에서 표시한다.
- 사용자 문구는 코드에 고정하지 않고 최종 문자열 계약을 총괄에게 전달한다. 총괄이 [데이터 변환 규칙](<데이터 변환 도구 사용법.md>)에 따라 Excel·JSON을 함께 병합한다. Core는 오류 코드·인수만 전달하고 [표시 경계에서 번역](GitErrorLocalization.md)한다.

## 구현 전 결정과 연결 순서

[재사용 규칙의 프로젝트 매핑](ReusableArchitectureAdoption.md)을 읽고 현재 요청에 필요한 기존 선언·호출·저장·등록만 파악한다. 다음 항목은 작업 중 결정할 경계이며 별도 설계서·추상화·코드 검수 산출물을 매번 만들라는 지시가 아니다.

1. 실제 업무와 원본 상태·저장 데이터의 소유자를 정한다. 기존 Service·Presenter·저장소를 재사용하고 UI·별도 진입을 위해 같은 데이터를 복제하지 않는다.
2. 외부 입력, 설정·템플릿, 현재 Git/파일 상태와 내부 구성 불변식의 검사 위치를 구분한다. 명시적 승인 대상과 실행 직전 원래 기대값을 보존한다.
3. 변경 FIFO·독립 읽기·View/요청/창·외부 파일의 실제 실행 수명을 정한다. 기존 큐·반환 Task가 전체 완료·오류·명시 취소를 소유하게 한다.
4. 실제 소비되는 반환값·코드·인수·원본 오류와 확정 결과를 정한다. Git 성공을 후속 읽기 실패로 바꾸지 않고 새 공통 완료 모델·중계 이벤트·재시도 UI를 관성적으로 추가하지 않는다.
5. 책임별 타입·폴더·네임스페이스와 생성자·기존 DI 수명을 연결한다. 선언·호출·실제 등록과 최종 소비 입구까지 같은 승인 범위에서 마친다.
6. 원본 데이터·문구·표시·구독 수명을 연결한다. 요청에 필요한 구현이 끝나면 남은 실제 연결과 검증 미실시를 인계하며 별도 검색·빌드·테스트·실행으로 확대하지 않는다.

문서 읽기와 기존 계약 확인을 완료된 기능의 재구현·전수 검토·검증 지시로 확대하지 않는다.

## 작업자 1: Local Changes, Stash, Git Settings

소유 범위는 해당 View·ViewModel·Presenter, 관련 확인·입력 창 및 Core 서비스다.

- Local Changes: 변경 목록, diff·줄 번호·선택·복사, Stage/Unstage, 커밋·Amend, 변경 버리기·미추적 파일 삭제·추적 중지·무시, 큰 파일 확인, 목록·미리보기·커밋 영역 크기 저장.
- Unstaged 선택 스테이징은 입력 시 선택된 모든 파일을 고정하고 한 FIFO에서 기존 StagePlan 준비·상태 재검사·큰 파일 집합 확인·후속 갱신을 수행한다. 한 파일 선택과 전체 스테이징 계약을 유지하고 선택하지 않은 파일로 승인 범위를 넓히지 않는다.
- 선택 줄 부분 Stage/Unstage: 기존 `GitFilePreview`·`GitDiffHunk`의 raw 범위와 기준 상태를 유지하고 원본 diff의 선택 추가/삭제 행 오프셋을 고정한다. `GitWorkingTreeService.ApplySelectedLinesAsync`가 면별 미선택 줄·구간 시작/개수·누적 차이·EOF를 반영한 patch를 준비하고 기존 Mutation Presenter/FIFO에서 인덱스에 적용한다. HEAD·인덱스·작업 파일·raw diff 재검사와 한 번의 완료 갱신·후속 읽기 오류 계약을 유지한다. 지원/제외와 UI 계약은 [Local Changes](../Design/GitClientWorkflow.md)를 따른다.
- Local Changes만 `DiffPreviewTextBlock.SelectWholeLines`를 켜고 `GetSelectedChangeOffsets`로 실제 선택한 추가/삭제 행을 전달한다. `HasSelectedChangeLines`로 고정 머리글 버튼을 제어하고 VM의 `ApplyPreviewSelectionAsync`에서 원본 대응·배열 복사로 입력을 고정한다. 기존 hunk 전체 입력 API·반복 버튼·빈 행은 이 경로로 대체하며 Stash의 기본 false 모드와 기존 파일/전체 작업을 유지한다. `DiffPreviewTextBlock`은 `ILogicalScrollable`로 화면에 보이는 줄만 그리고, 스크롤바는 바깥 `ScrollViewer` 하나가 제공한다. 줄과 번호는 `DiffPreviewLineReader`가 읽는다. Stash는 `IsPlainText`를 켜 줄 번호 없이 글자 단위로 선택한다. History는 별도의 `HistoryDiffTextBlock`을 쓴다. 새 DI·Main 연결은 추가하지 않는다.
- Staged 목록의 Ctrl/Shift 다중 선택은 선택 스테이징 해제의 전체 대상이다. 버튼·우클릭 입력 시 저장소·선택 파일을 고정하고 기존 Presenter·Core의 배치 해제와 한 FIFO·한 번의 후속 갱신을 사용한다. 단일 파일·전체 해제, 이름 변경 경로와 미리보기 수명을 유지한다.
- Stash: 보관 입력 창과 대상 고정, 목록·미리보기, Apply/Pop/Drop, 부분 실패와 작업 트리 변경 여부에 따른 갱신 계약. 취소·Drop에서 작업 트리를 불필요하게 다시 읽지 않는다.
- Local Changes·Stash의 선택 미리보기는 기능별 Presenter에서 실행 중 조회 하나와 최신 대기 요청 하나를 유지한다. 이전 조회를 취소하고 종료를 기다린 뒤 최신 선택을 읽으며 선택 해제·저장소·목록 교체는 늦은 성공과 오류를 무효화한다. Stash 내용은 고정 객체 OID로 조회한다. 읽기 요청을 변경 FIFO에 넣지 않는다.
- 작성자 설정 조회는 조회 중 편집한 필드의 초안을 덮지 않는다. 저장 성공과 후속 조회 오류를 구분하며 최신 원본 오류를 기존 표시 결과에도 보관한다. 기존 문자열 바인딩은 유지하되 언어 변경 때 원본 코드·인수로 다시 표시한다.
- 보관 창의 완료는 현재 요청 집합과 미해결 오류로 판정한다. `Succeeded`는 Git 변경 성공을 유지하고 `CompleteStashSaveAsync`는 후속 갱신 오류가 포함된 `StashMutationResult`를 반환한다. 보관 성공 뒤 갱신 재시도는 읽기만 수행한다. Unstaged 메뉴는 메뉴 시점 저장소·경로를 고정하고 무효 대상의 이유를 표시한다.
- Save 완료에 상태가 없으면 `Task<GitWorktreeStatus> RefreshStashSaveWorktreeAsync(GitRepository repository)`로 고정 저장소의 상태를 한 번 조회·적용하고 동일 스냅샷을 반환한다. 저장소·조회 요청 대체로 적용하지 않으면 null을 반환하고, 현재 조회·적용 실패는 예외를 전달한다. 이전 큐 작업 오류를 이번 조회 실패로 사용하지 않는다. Core 조회와 Presenter의 요청·적용 책임을 유지하며 Apply/Pop용 기존 API는 보존한다. 실제 구현·인계 상태는 CurrentStatus를 따른다.
- Core의 성공한 stash push·commit/amend는 후속 목록·HEAD 조회 오류 때문에 변경 실패로 바꾸지 않는다. 기존 결과와 작은 커밋 결과에 원래 성공과 `ReadError`를 보존하고 Presenter가 소비한다. SHA를 얻지 못한 커밋도 완료 사실을 전달하며 기존 새로 고침으로 필요한 읽기를 다시 수행한다. 이번 수정에서는 별도 완료 계층이나 재시도 UI를 만들지 않는다.
- Git Settings: Git 실행 파일·작성자·인증 계정·테마·Bough 기본 Pull 방식과 앱 언어의 즉시 적용·저장. GitHub 계정 인증과 커밋 작성자를 구분하며 `credential.helper` 출처·값 목록은 노출하지 않는다.
- 원격 자동 확인 설정: 기존 설정 파일의 꺼짐·주기 저장과 즉시 변경 알림, Settings 표시·입력·현재 언어·구독 해제를 소유한다. [자동 확인 계약](../Design/RemoteAutoFetch.md)에 따라 기본 꺼짐·5분과 1/5/10/30분 선택을 연결하고 실제 예약·Fetch는 작업자 3에게 인계한다.
- 앱 업데이트 설정: 현재 버전·정식 릴리스 확인·다운로드 진행과 취소·업데이트 후 재시작 입력을 연결한다. 조회·다운로드 조정은 목적별 Presenter, 상태는 바인딩 모델에 두고 작업자 3의 실제 App 배포 인프라·종료 API를 소비한다. [정식 릴리스 업데이트](../Design/ApplicationUpdate.md)를 따르며 HTTP·exe 교체를 기존 큰 GitSettings ViewModel에 넣지 않는다.
- 앱 업데이트의 설정 내 릴리스 페이지 동작은 primary 업데이트 후 재시작 바로 옆의 GitHub 아이콘 버튼으로 표시한다. 두 버튼은 함께 줄바꿈하며 기존 문구를 한·영 툴팁·접근성 이름으로 사용하고 조회 전에도 공식 GitHub 릴리스 목록을 연다. 설정에는 다운로드 용량 안내를 유지하며 진행 막대는 Main의 좌하단 표시를 사용한다.
- 표시 계약은 [화면과 동작](../Design/GitClientWorkflow.md), [원격과 Stash](../Design/RemoteAndStash.md), [GitHub 계정](../Design/GitHubAccountSwitching.md), [테마](../Design/AppearanceTheme.md)를 따른다.
- MainWindow와 원격 실행 파일은 수정하지 않고 갱신·상태·설정 변경 이벤트 계약을 총괄에게 전달한다.

## 작업자 2: History, Git 참조 및 관련 대화상자

소유 범위는 History·Reference View·ViewModel·Presenter, 그래프·상세 화면 항목, GitActionDialogs와 해당 Core 서비스다.

- History: 커밋 그래프·참조 배지, 전체/현재 브랜치 범위, 페이지 추가 조회, 상세·비교 부모·변경 파일·파일 내용, 파일 내보내기와 커밋 명령. [파일 히스토리](../Design/FileHistory.md)는 독립 창에서 날짜가 포함된 파일 커밋 목록과 줄 번호 diff를 제공하며 상단 날짜 타임라인은 제거한다. 파일 트리의 내부 조회 구현과 현재 제공하지 않는 UI 진입을 구분한다.
- 커밋 이동 결과 계약은 `Task<HistoryCommitSelectionResult> SelectCommitAsync(string commitHash)`와 `SelectCommitAsync(GitRepository repository, string commitHash, GitHistoryScope scope)`다. 결과는 `RepositoryRoot`, `CommitHash`, `Scope`, `Outcome`, 원본 `Exception Error`, `RequestVersion`을 보존한다. `HistoryCommitSelectionOutcome`은 App의 `Internals/Enums.cs`에 `Found`, `NotFoundInScope`, `Failed`, `Superseded`로 둔다. 단일 인수는 현재 저장소·범위를 유지하고 태그 진입은 전달한 저장소·전체 범위를 사용한다. 새 API의 구현·인계 상태는 CurrentStatus를 따른다.
- 이동 결과는 `ReportCommitSelectionResult(result)`로 표시한다. 현재 저장소·범위·Presenter 요청 버전이 맞는 결과만 소비하고 `Superseded`는 표시하지 않는다. 성공은 공통 `ActionMessage`, 미발견·실패는 머리글의 `NavigationMessage`와 공통 상태로 전달한다. 목록·상세 오류와 이동 안내를 구분하며 MainWindow에서 같은 결과를 다시 번역하거나 중복 발행하지 않는다.
- Changes 하단 미리보기는 파일 선택 → 백그라운드 조회 → 현재 결과 표시를 Presenter의 순차 작업으로 조정한다. 하나의 조회만 실행하고 새 선택은 이전 조회를 취소하며 대기 중인 옛 선택을 최신 선택으로 바꾼다. 조회 준비·Git 실행·내용 해석을 UI 스레드에서 수행하지 않고 메뉴·스크롤·선택 입력을 계속 받는다. 메뉴 표시를 조회 완료나 큰 텍스트 적용보다 먼저 처리하고 메뉴가 열린 동안 결과 적용을 미룬다. 저장소·커밋·비교 부모·선택·요청이 바뀌면 늦은 성공과 실패를 폐기한다. 현재 화면과 기존 로딩·제한 사유·외부 Open 수명을 유지하며 실제 반영·미검증 상태는 CurrentStatus를 따른다.
- 선택 기반 하단 미리보기와 명시적 외부 Open의 수명을 구분한다. Open은 메뉴 시점 커밋의 읽기 전용 임시 스냅샷을 기본 편집기·연결 프로그램으로 연다. 선택 해제는 하단 미리보기 요청을 무효화하고, 저장소·커밋·부모 변경은 준비 중인 두 경로를 무효화한다. 이미 외부로 연 임시 파일은 그대로 유지한다. 메뉴를 여는 UI 경로에서 동기 파일 존재 조회·Git 실행을 제거하고 실행 시 고정 대상을 재확인한다. 참조 전환 실패 후 조회 완료에서도 저장소와 요청 수명을 각각 재확인한다. 이미 반영한 Changes 로딩·오류·빈 결과와 전용 파일 히스토리 연결은 되돌리지 않는다.
- 참조: 조회·현재 브랜치 표시, 브랜치 생성·추적·전환·삭제, 태그 생성·단일 삭제 대화상자·선택 태그 Push, 로컬 브랜치·태그 이름 변경. 메뉴를 연 시점의 저장소·참조·객체 OID를 고정하며 원격 변경은 서버 영향을 구분한다.
- 참조 삭제·이름 변경은 실제 Git 성공과 후속 조회 실패를 기존 결과에서 구분한다. 조회 실패 때문에 성공 bool을 변경 실패로 반환해 같은 변경을 재실행하지 않으며 기존 상태 표시와 새로 고침을 사용한다. 최신 저장소를 조회하지 못했다면 이전 객체를 새 스냅샷으로 채택하지 않는다.
- 브랜치 생성·추적 생성도 성공 후 저장소 열기 오류를 변경 실패로 돌려주지 않는다. 태그 생성과 파일 저장은 await 뒤 기존 저장소·요청·상세 수명을 각각 재확인한다. 비현재 저장소의 실제 참조 변경은 원래 root dirty로 통지하고 늦은 오류는 새 화면에 표시하지 않는다.
- 커밋 Revert는 메뉴 시점 root/SHA와 확인 시 HEAD·작업 상태를 고정한다. 일반·루트 커밋 및 명시적 기준 부모를 선택한 병합 커밋을 지원하고, 시작·계속·중단은 기존 FIFO에서 Core가 실행 직전 조건을 확인한다. 실제 Git 성공과 후속 조회 실패를 구분하며 범용 완료 계층은 만들지 않는다. 상태 읽기·실제 API와 필요한 MainWindow/DI 연결은 작업자 3에게 총괄을 통해 인계한다. [커밋 되돌리기 계약](../Design/CommitActions.md#커밋-되돌리기revert)을 따른다.
- [커밋 상세](../Design/CommitInspection.md), [커밋 명령](../Design/CommitActions.md), [태그 삭제](../Design/TagDeletion.md), [참조 이름 변경](../Design/ReferenceRename.md)을 따른다.
- MainWindow는 수정하지 않는다. 최신 메타데이터는 기존 `RepositoryChanged`로 전달하고 조회하지 못한 실제 변경은 `ReferenceRefreshRequired(root)`로 통지한다. 상위는 원래 root의 History dirty를 기록하며 현재 저장소·참조 바인딩이 맞으면 기존 참조 새로 고침으로 표시를 갱신한다. 이전 저장소 객체를 채택하거나 자식을 다시 바인딩하지 않는다. 다른 root와 숨긴 History의 변경은 복귀 시 반영한다.
- [태그 Push](../Design/RemoteAndStash.md#태그-push)의 공용 선택 창은 `GitActionDialogs.RequestTagPushAsync(owner, References, repository, selectedTag)`다. 고정 `GitRepository` 객체를 전달하며 우클릭은 고정 태그를 추가하고 상단 진입은 태그 인수를 생략한다. 기존 ReferenceMutationPresenter·GitReferenceService에서 원본 OID와 Push 주소를 확인하고 선택 태그만 전송한다. 상단 Push 활성화·Ahead0 진입·MainWindow modal 수명 연결은 작업자 3이 이 API를 소비한다.
- 태그 Push 후보 정정은 Core의 원격 Push 주소·exact tag ref/OID 비교와 선택 창의 원격별 후보 필터링을 작업자 2가 소유한다. 상단 소비 API는 `ReferenceExplorerViewModel.GetTagPushCandidatesAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken = default): Task<IReadOnlyList<GitTag>>`이며 후보 반환·대체 null·현재 실패 원본 예외 전파 계약이다. 기존 ReferenceSnapshotPresenter가 조회·취소 수명을 조정하며 소스 반영 상태는 CurrentStatus에 기록한다. 같은 이름의 원격 태그는 후보에서 제외하며 고정 우클릭 태그는 동일/상이 객체 이유를 표시한다. Core는 한 조회의 Push 주소를 고정하고 반환 전 재확인한다. 기존 Presenter는 이전 읽기 취소 뒤 실제 종료를 기다려 활성 읽기 하나를 유지한다. 전송 완료 알림은 `Action<GitRepository, string>` 형식의 `ReferenceExplorerViewModel.TagPushCompleted` 이벤트이며 실제 성공·동일 객체 확정에만 원래 대상을 한 번 전달한다. 공유 문구는 총괄이 병합한다.
- Git Settings는 작업자 1, 원격 실행·진행 창과 RemoteOperationsViewModel은 작업자 3 소유다.

## 작업자 3: MainWindow, 원격 작업, 충돌 해결, 복제와 배포 연결

소유 범위는 MainWindow·MainWindowViewModel, 원격 View·ViewModel·Presenter·진행 창과 서비스, 충돌 해결 화면·Presenter·Core 계약, 복제 화면·Presenter·Core, App 시작·DI·배포 설정이다.

- 상단 저장소 선택·추가 메뉴·시작 화면의 열기·복제 진입, 사이드바 맨 위 Local Changes·History의 높이 40px 두 행 탐색, 화면 전환·영역별 조회·공통 사이드바 상태, 작업 완료 후 갱신 순서와 숨긴 History의 참조 변경 반영. 탐색은 기존 Command·활성·지역화·접근성을 유지하고 선택 행의 배경·전경으로 현재 화면을 표시한다.
- 앱 업데이트의 실제 다운로드 상태를 기존 좌하단 막대에 표시한다. 릴리스 페이지 버튼은 설정의 재시작 옆에만 두며 좌하단에는 추가하지 않는다. 표시만 기존 상태에 연결하며 부모 Git busy·다운로드 수명은 유지한다. [진행 막대 표시 위치](../Design/UIConsistency.md#진행-막대-표시-위치)에 따라 진행 막대는 좌하단만 사용하고 팝업 때문에 숨기지 않는다.
- 하단 공통 상태는 SidebarStatusText 전체와 기존 진행 막대를 표시하고, 200px를 넘으면 스크롤한다. `HasSidebarError`이면 오류 배경과 닫기 버튼을 보이며 `DismissSidebarErrorCommand`는 오류만 지운다. 오류 여부는 `LocalizedText.HasError`와 각 화면의 오류 문구로 판단하고 별도 상태를 저장하지 않는다. 자세히 버튼·라벨·별도 상세 창 연결은 두지 않고 Fetch/Pull/Push 상세는 기존 작업 팝업에서 확인한다. 새 팝업·Git 조회·Presenter를 추가하지 않으며 기존 다운로드·실행 수명을 유지하고 진행 막대는 [좌하단 한 곳](../Design/UIConsistency.md#진행-막대-표시-위치)에만 연결한다.
- 태그 커밋 이동은 `History.SelectCommitAsync(repository, hash, GitHistoryScope.All)` 뒤 `History.ReportCommitSelectionResult(result)`로 연결한다. 저장소 인스턴스·저장소 요청·태그 선택 요청 버전을 각각 검사하며 현재 결과만 표시한다. History의 dirty 버전은 해당 갱신이 성공하고 버전이 일치한 경우에만 해제한다.
- Fetch/Pull/Push의 FIFO·실행 직전 검증·진행·취소·완료 연결. 기본 Pull 실행은 작업자 1의 GitSettingsService 설정을 읽으며 일회성 메뉴는 저장값을 바꾸지 않는다.
- 상단 기본 Push는 보낼 커밋 또는 upstream 원격의 미전송 태그가 있을 때만 활성화한다. 작업자 2의 실제 후보 조회 API를 기존 갱신 수명에 연결하고 같은 기준을 태그 선택 창과 사용한다. 원격별 확인 전·실패·빈 결과를 구분하고 늦은 결과는 버린다. 태그 전송 뒤 현재 후보·버튼 상태를 갱신하며 보낼 커밋이 있으면 태그 조회만의 실패로 브랜치 Push를 막지 않는다. 상단과 우클릭 전송 완료는 작업자 2의 실제 `TagPushCompleted`를 한 곳에서 소비해 현재 root·기본 Push 원격의 후보만 다시 읽고 종료 때 구독을 해제한다. 창의 true 결과에서도 같은 완료 조회를 중복 실행하지 않는다. 첫 Push·명시적 Push to와 기존 FIFO 밖 태그 창 진입은 유지한다. getter의 네트워크 조회·새 폴링·별도 캐시는 추가하지 않는다.
- 원격 자동 확인 실행: 작업자 1의 실제 설정 API를 소비하는 목적별 Presenter에서 단일 예약·취소·현재 저장소 수명을 맡는다. 현재 upstream 원격의 비대화형 Fetch와 필요한 상태 조회는 기존 FIFO를 사용하고 Pull 근처의 받을 커밋 표시는 기존 원격 상태를 사용한다. 자동 확인의 성공·실패·정상 닫기·업데이트 종료 연결은 [기능 기획](../Design/RemoteAutoFetch.md)을 따른다. Settings와 공유 리소스는 수정하지 않는다.
- 원격 완료의 각 await 뒤와 자식 Load·Bind 시작 전에 기존 메인 요청·저장소 인스턴스를 독립 검사한다. 늦은 실패 표시도 같은 수명을 유지한다. 이번 가드 수정에서는 새 완료 결과 계층·조회 API·재시도 UI를 추가하지 않는다.
- [충돌 창](../Design/ConflictEntry.md)의 진입·파일 선택·개별/일괄 선택·직접 편집·저장·스테이징·리베이스 계속. 화면에서 Git 도메인 검증을 재구현하지 않는다.
- 충돌 저장 요청의 본문은 FIFO에서 고정해 처리하고 요청 이후 추가 편집한 초안은 자동 파일 이동·목록 초기화·창 닫기로 교체하지 않는다. 명시적 이동·닫기의 버리기 확인과 기존 완료 계약을 유지한다.
- 충돌 일괄 적용은 모든 충돌 파일의 미선택 구간만 처리하고 기존 개별 선택을 보존한다. 입력 시점 대상·본문·삭제 상태를 고정해 기존 한 FIFO에서 저장·스테이징·필요 완료 갱신까지 기다린다. 파일별 최종 확인이나 Save 재입력을 요구하지 않으며 수동 초안·늦은 응답·Core 상태 재검사·부분 실패를 보존한다. UI 파일 선택을 순회하거나 같은 큐에 다시 등록하지 않고 목적별 Presenter 조정과 기존 Core 파싱·저장 결과를 사용한다.
- Revert 진행 상태를 저장소 진입·갱신·변경 완료에서 읽어 계속·중단 진입을 제공한다. 충돌은 기존 해결 창으로 연결하고 미해결 파일이 있으면 계속을 막는다. 작업자 2의 실제 Core/Presenter 계약을 소비하며 새 범용 결과·공통 읽기 API는 추가하지 않는다. 중단 영향 확인과 기존 미저장 초안/창 수명 및 독립 저장소·요청 guard를 유지한다.
- [복제](../Design/RepositoryClone.md)의 단일 목적지, 시작 신호, 고정 오류 분류와 현재 목적지 상태 안내. 실패 이유와 폴더 상태를 구분하고 원문 stderr를 노출하지 않는다.
- [단일 파일 배포 정책](ReleasePolicy.md)에 따른 필수 리소스 포함과 로더·시작 연결. 릴리스 파일 생성·게시와 README 편집은 총괄이 맡는다.
- 앱 업데이트 인프라·시작·종료 연결: `Bough.App/Infrastructure/Updates`에서 공식 GitHub의 정식 릴리스만 조회하고 현재 버전과 비교해 Windows x64 또는 macOS arm64/x64 asset을 다운로드·확인한다. App의 DI에서 OS별 설치 구현을 선택하고 조회·버전 비교·다운로드·digest 확인은 공통으로 유지한다. 버전·릴리스·다운로드·설치 모델은 `Infrastructure/Models/Updates`에 타입별 파일로 두며 Core에서 참조하지 않는다. 같은 OS 등록 기준의 임시 보조 프로세스로 정상 종료 뒤 고정 경로에서 Windows는 exe, Mac은 `.app` 전체를 교체·재실행하며 기존 닫기·초안·Git 진행 작업을 보호한다. 실제 API·모델을 먼저 총괄에 인계해 설정 담당이 연결하게 한다. [정식 릴리스 업데이트](../Design/ApplicationUpdate.md)를 따른다.

## 완료 기능: 서브모듈 저장소 열기

사용자가 서브모듈의 받기와 올리기를 **저장소 열기**로 통일하도록 확정했다. [서브모듈 열기 기획](../Design/SubmoduleNavigation.md)에 따라 기존 참조 트리와 일반 저장소 전환을 연결한다.

- 작업자 2는 서브모듈 행 우클릭의 저장소 열기 입력과 고정 상위 저장소·상대 경로 전달, 기존 Core/Presenter의 백그라운드 대상 조회를 맡는다. 메뉴 열기 자체에서 Git·동기 디스크 조회를 하지 않는다. 미초기화나 상위 저장소로 해석된 빈 폴더는 명시적 오류로 안내하고 실제 API·새 문자열을 조기에 인계한다.
- 작업자 3은 작업자 2의 실제 선언을 소비해 기존 정상 저장소 전환·충돌 초안 확인·최근 등록·Local Changes 진입에 연결한다. 조회와 확인의 각 await 뒤에 상위 저장소·메인 요청을 독립 검사하며 늦은 결과와 오류를 버린다.
- 실제 원격 명령은 열린 서브모듈 저장소의 기존 Fetch·Pull·Push를 사용한다. 열기 경로는 파일·커밋·브랜치나 원격을 변경하지 않는다. 새 큐·범용 완료 모델·공동 실행 대화상자를 추가하지 않는다.
- 총괄은 공유 문서·Excel·JSON과 교차 API 계약을 조정한다. 작업자 1의 기존 소유 기능은 이번 변경 대상이 아니다. 작업자는 직접 커밋·푸시하지 않고 모든 추가 검증 중단을 유지한다.

## 완료 기능: 정식 릴리스 앱 업데이트

설정에 현재 버전·업데이트 확인·다운로드와 업데이트 후 재시작을 추가한다. 베타·사전 릴리스·초안을 제외하고 높은 정식 버전만 후보로 사용한다. 정식 릴리스가 아직 없으면 이를 안내한다. 사용자 작업 저장소가 아닌 공식 Bough 릴리스를 기준으로 한다.

현재 베타 허용 승인은 격리된 업데이트 테스트 사본에만 해당한다. 제품은 정식 전용으로 유지하며 테스트용 설정·분기·새 API를 제품에 추가하지 않는다. 테스트 결과와 제품의 실행 확인 범위는 구분한다.

작업자 1은 설정 화면·상태·Presenter·한영 문구를, 작업자 3은 App 배포 인프라의 조회·다운로드·교체와 정상 종료·DI·재실행을 맡는다. 새 하위 에이전트 없이 기존 담당 세션으로 지시한다. 소유권 밖의 파일과 공유 Excel·JSON은 직접 편집하지 않으며 실제 API·문자열·종료 요청 의존은 총괄이 조정한다.

이 절은 인계가 끝난 업데이트 기능의 유지 계약이다. 설치 실행·검증·새 배포 생성·게시와 푸시는 해당 작업의 명시 승인 범위를 따른다.

설정 `AppUpdatePresenter`·실제 업데이트 조회/다운로드·정상 종료/교체·DI 연결의 최종 인계와 한영 43키 병합을 완료했다. 교차 API 의존은 없다. 이후 반영한 UI와 배포·촬영·미확인 동작은 [구현 현황](CurrentStatus.md)을 따른다.

## 완료 개선: 앱 업데이트 배포 인프라 이동

- 버전 파싱·비교, 릴리스 조회·다운로드·설치·복원·재실행과 해당 모델은 App/Infrastructure에 두며 Core가 참조하지 않는다. 새 프로젝트·전달 Wrapper·작업 큐·범용 완료 계층은 추가하지 않는다.
- 작업자 3이 실제 업데이트 서비스·모델과 소비자의 namespace·생성자·DI·시작·정상 종료 참조를 함께 반영한다. 이번 이동에 필요한 작업자 1 파일의 업데이트 참조만 같은 소유 범위로 조정하며 다른 설정·기능 본문은 편집하지 않는다.
- 독립 ApplicationUpdateException의 원본 코드·인수·내부 예외를 기존 앱 표시 경계에서 소비한다. 기존 오류 키·다운로드 인계·정상 종료·교체/복원 계약은 유지한다.
- 총괄은 아키텍처·기능·규칙 문서와 완료 기록을 갱신한다. 현재 검증 중단과 자동 푸시 중단 방침을 유지한다.

## 완료 개선: ViewModel 책임 분리

원격 실행·Revert 완료·충돌 파일 로드의 조정 책임은 목적별 Presenter로 옮겼다. 기존 명령·바인딩·FIFO·취소·늦은 응답 검사·미저장 초안 보호와 완료 결과는 유지한다. 실제 조회와 결과 적용 순서를 Presenter가 소유하고, 큰 ViewModel 메서드를 그대로 호출하는 래퍼로 분리하지 않는다.

- 작업자 1 영역: `GitExecutableActionKind`와 `GitSettingsDisplayTarget`은 App의 `Internals/Enums.cs`에 두고 해당 소비자의 네임스페이스를 유지한다.
- 작업자 3 영역: 원격 실행 결과와 실행·후속 조회 조정, MainWindow의 Revert 상태 조회·계속·중단·완료 갱신, 충돌 파일 조회·파싱 요청의 비동기 조정을 Presenter에 둔다. 화면 모델에는 바인딩 상태와 상태 적용을 남긴다.
- 새 범용 완료 계층·작업 큐·재시도 UI·문자열 계약은 추가하지 않는다. 기존 Presenter를 우선 사용하고, 요청 수명과 책임이 다른 경우에만 목적별 Presenter를 둔다.
- 기존 담당 세션이 착수하지 않아 총괄이 위 범위를 직접 반영했다. 상시 소유 범위는 기존 작업자 표를 유지한다. 소스 수정과 문서 갱신만 진행했으며 추가 검증은 수행하지 않았다. 최신 배포 파일 생성과 실제 게시 상태는 CurrentStatus를 따른다.
## 인계와 완료

작업자는 담당 파일만 편집하고 구현 완료 후 편집을 중지한다. 변경 내용, 새 미추적 파일을 포함한 경로, 최종 API·문자열 계약 파일, 남은 의존성, 검증 미실시를 총괄에게 한 번에 전달한다. 다른 담당 파일의 오류를 임의로 수정하거나 반복 빌드로 확인하지 않는다.

총괄은 소유권·교차 의존을 조정하고 문서·Excel·JSON·README·릴리스 기록을 관리한다. 인계 반영이 끝나면 한국어 메시지로 로컬 커밋한다. 푸시는 사용자가 명시적으로 요청하거나 승인한 경우에만 진행하며 과거의 자동 푸시 지시는 재사용하지 않는다. 구현 완료·배포 파일 생성·실제 동작 검증 완료는 구분해 보고한다.
