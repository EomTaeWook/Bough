using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bough.App.Commands;
using Bough.App.Internals;
using Bough.App.Localization;
using Bough.App.Presenters;
using Bough.Core.Git;
using Bough.App.ViewModels.Models;
using Bough.Core.Git.Models;
using Bough.Core.Internals;

namespace Bough.App.ViewModels
{
    public class LocalChangesViewModel : ViewModelBase
    {
        private LocalizedText _previewDescriptionLocalization;
        private LocalizedText _statusTextLocalization;
        private LocalizedText _errorTextLocalization;
        private LocalizedText _previewErrorText;
        private LocalizedText _errorBeforePreview;
        private void SetLocalizedPreviewDescription(LocalizedText text)
        {
            PreviewDescription = text.GetText(_stringHelper);
            _previewDescriptionLocalization = text;
        }

        private void SetLocalizedStatusText(LocalizedText text)
        {
            StatusText = text.GetText(_stringHelper);
            _statusTextLocalization = text;
        }

        private void SetLocalizedErrorText(LocalizedText text)
        {
            ErrorText = text.GetText(_stringHelper);
            _errorTextLocalization = text;
        }

        private readonly GitWorkingTreeService _workingTreeService;
        private readonly LocalChangesMutationPresenter _mutationPresenter;
        private readonly LocalChangesPreviewPresenter _previewPresenter;
        private readonly StringHelper _stringHelper;
        private readonly GitErrorLocalizer _errorLocalizer;
        private readonly ObservableCollection<GitWorktreeFile> _unstagedFiles;
        private readonly ObservableCollection<GitWorktreeFile> _stagedFiles;
        private readonly ObservableCollection<GitWorktreeFile> _conflictFiles;
        private readonly List<GitWorktreeFile> _selectedUnstagedFiles;
        private readonly List<GitWorktreeFile> _selectedStagedFiles;
        private readonly Dictionary<string, LocalizedText> _queuedMutationErrors;
        private GitRepository _repository;
        private GitWorktreeStatus _workingStatus;
        private Task _worktreeLoadTask = Task.CompletedTask;
        private GitWorktreeFile _selectedUnstagedFile;
        private GitWorktreeFile _selectedStagedFile;
        private GitWorktreeFile _selectedConflictFile;
        private string _previewText;
        private bool _previewIsUnifiedDiff;
        private GitFilePreview _hunkPreview;
        private bool _canLoadLargeDiff;
        private GitRepository _hunkRepository;
        private string _previewDescription;
        private string _errorText;
        private string _statusText;
        private string _commitMessage;
        private string _draftCommitMessage;
        private string _amendHeadCommitHash;
        private string _automaticMergeCommitMessage = string.Empty;
        private bool _amend;
        private bool _isLoadingAmend;
        private bool _isBusy;
        private int _requestVersion;
        private int _amendVersion;

        public LocalChangesViewModel(GitWorkingTreeService workingTreeService, GitStashService stashService, GitOperationQueue operationQueue,
            StringHelper stringHelper, GitErrorLocalizer errorLocalizer)
        {
            if (workingTreeService == null)
            {
                throw new ArgumentNullException(nameof(workingTreeService));
            }

            if (stringHelper == null)
            {
                throw new ArgumentNullException(nameof(stringHelper));
            }

            if (operationQueue == null)
            {
                throw new ArgumentNullException(nameof(operationQueue));
            }
            if (errorLocalizer == null)
            {
                throw new ArgumentNullException(nameof(errorLocalizer));
            }

            _workingTreeService = workingTreeService;
            _mutationPresenter = new LocalChangesMutationPresenter(workingTreeService, operationQueue);
            _previewPresenter = new LocalChangesPreviewPresenter(this, workingTreeService);
            _stringHelper = stringHelper;
            _errorLocalizer = errorLocalizer;
            Stashes = new StashViewModel(stashService, workingTreeService, operationQueue, stringHelper, errorLocalizer);
            Stashes.ResolveRequested += path => ResolveRequested?.Invoke(path);
            _unstagedFiles = [];
            _stagedFiles = [];
            _conflictFiles = [];
            _selectedUnstagedFiles = [];
            _selectedStagedFiles = [];
            StringComparer repositoryComparer = StringComparer.Ordinal;
            if (OperatingSystem.IsWindows() == true)
            {
                repositoryComparer = StringComparer.OrdinalIgnoreCase;
            }
            _queuedMutationErrors = new Dictionary<string, LocalizedText>(repositoryComparer);
            UnstagedFiles = new ReadOnlyObservableCollection<GitWorktreeFile>(_unstagedFiles);
            StagedFiles = new ReadOnlyObservableCollection<GitWorktreeFile>(_stagedFiles);
            ConflictFiles = new ReadOnlyObservableCollection<GitWorktreeFile>(_conflictFiles);
            _previewText = string.Empty;
            SetLocalizedPreviewDescription(new LocalizedText("LocalPreviewPrompt"));
            _errorText = string.Empty;
            _statusText = string.Empty;
            _commitMessage = string.Empty;
            RefreshCommand = new AsyncRelayCommand(RefreshAsync, CanRefresh);
            StageSelectedCommand = new QueuedAsyncRelayCommand(StageSelectedAsync, CanStageSelected, ShowMutationCommandError);
            UnstageSelectedCommand = new QueuedAsyncRelayCommand(UnstageSelectedAsync, CanUnstageSelected, ShowMutationCommandError);
            StageAllCommand = new QueuedAsyncRelayCommand(StageAllAsync, CanStageAll, ShowMutationCommandError);
            DiscardSelectedCommand = new QueuedAsyncRelayCommand(DiscardSelectedAsync, CanDiscardSelected, ShowMutationCommandError);
            UnstageAllCommand = new QueuedAsyncRelayCommand(UnstageAllAsync, CanUnstageAll, ShowMutationCommandError);
            CommitCommand = new QueuedAsyncRelayCommand(CommitAsync, CanCommit, ShowMutationCommandError);
            OpenResolveCommand = new RelayCommand(OpenResolve, CanOpenResolve);
            LoadLargeDiffCommand = new RelayCommand(LoadLargeDiff);
        }

        public event Action<string> ResolveRequested;

        // The second value is the read that ReadPushTargetAsync started when the user asked for the commit.
        internal event Action<string, Task<GitPushTarget>> Committed;
        internal Func<GitRepository, Task<GitPushTarget>> ReadPushTargetAsync { get; set; }

        public event Func<IReadOnlyList<GitLargeFileCandidate>, CancellationToken, Task<LargeFileChoice>> ConfirmLargeFilesRequested;
        internal Func<IReadOnlyList<GitLargeFileCandidate>, CancellationToken, Task<LargeFileChoice>> LargeFileConfirmation { get { return ConfirmLargeFilesRequested; } }

        public event Func<IReadOnlyList<GitDiscardPlan>, CancellationToken, Task<bool>> ConfirmDiscardRequested;

        public event Func<IReadOnlyList<GitDiscardPlan>, CancellationToken, Task<bool>> ConfirmStopTrackingRequested;

        public event Func<GitIgnorePlan, Func<string, CancellationToken, Task<GitIgnorePlan>>, CancellationToken, Task<GitIgnorePlan>> ConfirmIgnoreRequested;

        internal Func<IReadOnlyList<GitDiscardPlan>, CancellationToken, Task<bool>> DiscardConfirmation { get { return ConfirmDiscardRequested; } }
        internal Func<IReadOnlyList<GitDiscardPlan>, CancellationToken, Task<bool>> StopTrackingConfirmation { get { return ConfirmStopTrackingRequested; } }
        internal Func<GitIgnorePlan, Func<string, CancellationToken, Task<GitIgnorePlan>>, CancellationToken, Task<GitIgnorePlan>> IgnoreConfirmation { get { return ConfirmIgnoreRequested; } }

        public StashViewModel Stashes { get; }

        public override void RefreshLocalization()
        {
            Stashes.RefreshLocalization();
            if (_workingStatus != null)
            {
                foreach (GitWorktreeFile file in _workingStatus.Files)
                {
                    string status = _stringHelper.GetString(file.StatusCode);
                    if (file.IsPartiallyStaged)
                    {
                        status = _stringHelper.Format("WorktreeStatusPartiallyStaged", status);
                    }
                    file.DisplayStatusText = status;
                }
            }
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(ErrorText));
            OnPropertyChanged(nameof(PreviewSelectionActionText));
            OnPropertyChanged(nameof(PreviewSelectionHintText));
            base.RefreshLocalization();
        }

        public ReadOnlyObservableCollection<GitWorktreeFile> UnstagedFiles { get; }

        public ReadOnlyObservableCollection<GitWorktreeFile> StagedFiles { get; }

        public ReadOnlyObservableCollection<GitWorktreeFile> ConflictFiles { get; }

        public bool HasRepository { get { return _repository != null; } }

        public GitRepository CurrentRepository { get { return _repository; } }

        public bool HasConflicts { get { return _conflictFiles.Count > 0; } }

        public bool HasStagedFiles { get { return _stagedFiles.Count > 0; } }

        public bool HasUnstagedFiles { get { return _unstagedFiles.Count > 0; } }

        public AsyncRelayCommand RefreshCommand { get; }

        public QueuedAsyncRelayCommand StageSelectedCommand { get; }

        public QueuedAsyncRelayCommand UnstageSelectedCommand { get; }

        public QueuedAsyncRelayCommand StageAllCommand { get; }

        public QueuedAsyncRelayCommand DiscardSelectedCommand { get; }

        public QueuedAsyncRelayCommand UnstageAllCommand { get; }

        public QueuedAsyncRelayCommand CommitCommand { get; }

        public RelayCommand OpenResolveCommand { get; }

        public RelayCommand LoadLargeDiffCommand { get; }

        public string HeadingText { get { return _stringHelper.GetString("LocalChangesHeading"); } }

        public string RefreshText { get { return _stringHelper.GetString("RefreshButton"); } }

        public string UnstagedHeadingText { get { return _stringHelper.GetString("UnstagedHeading"); } }

        public string StagedHeadingText { get { return _stringHelper.GetString("StagedHeading"); } }

        public string ConflictsHeadingText { get { return $"{_stringHelper.GetString("ConflictsHeading")} ({_conflictFiles.Count})"; } }

        public StringHelper Strings { get { return _stringHelper; } }
        public Bough.App.Internals.StringLanguage Language { get { return _stringHelper.Language; } }
        public string StageSelectedText { get { return _stringHelper.GetString("StageSelected"); } }

        public string StageAllText { get { return _stringHelper.GetString("StageAll"); } }

        public string DiscardSelectedText { get { return _stringHelper.GetString("DiscardSelected"); } }

        public string DiscardSelectionText { get { return GetDiscardSelectionText(GetUnstagedSelection()); } }

        public string GetDiscardSelectionText(IReadOnlyList<GitWorktreeFile> files)
        {
            return GetDiscardSelectionLocalization(files).GetText(_stringHelper);
        }

        private static LocalizedText GetDiscardSelectionLocalization(IReadOnlyList<GitWorktreeFile> files)
        {
            int untrackedCount = files.Count(file => file.IsUntracked);
            int trackedCount = files.Count - untrackedCount;
            if (untrackedCount == 0)
            {
                return new LocalizedText("DiscardTrackedSelectionCount", trackedCount);
            }
            if (trackedCount == 0)
            {
                return new LocalizedText("DeleteUntrackedSelectionCount", untrackedCount);
            }

            return new LocalizedText("DiscardMixedSelectionCount", trackedCount, untrackedCount);
        }

        public string GetDiscardContextMenuText(IReadOnlyList<GitWorktreeFile> files)
        {
            int untrackedCount = files.Count(file => file.IsUntracked);
            int trackedCount = files.Count - untrackedCount;
            if (untrackedCount == 0)
            {
                return _stringHelper.GetString("DiscardTrackedContextMenu");
            }
            if (trackedCount == 0)
            {
                return _stringHelper.GetString("DeleteUntrackedContextMenu");
            }

            return _stringHelper.GetString("DiscardMixedContextMenu");
        }

        public string GetDiscardTitleText(IReadOnlyList<GitDiscardPlan> plans)
        {
            int untrackedCount = plans.Count(plan => plan.IsUntracked);
            int trackedCount = plans.Count - untrackedCount;
            if (untrackedCount == 0)
            {
                return _stringHelper.GetString("DiscardTrackedTitle");
            }
            if (trackedCount == 0)
            {
                return _stringHelper.GetString("DeleteUntrackedTitle");
            }

            return _stringHelper.GetString("DiscardMixedTitle");
        }

        public string DiscardPathLabelText { get { return _stringHelper.GetString("DiscardPathLabel"); } }

        public string DiscardCancelText { get { return _stringHelper.GetString("ReferenceCancel"); } }

        public string IgnoreMenuText { get { return _stringHelper.GetString("IgnoreMenu"); } }

        public string IgnoreRepositoryText { get { return _stringHelper.GetString("IgnoreRepository"); } }

        public string IgnoreLocalText { get { return _stringHelper.GetString("IgnoreLocal"); } }

        public string IgnoreConfirmTitleText { get { return _stringHelper.GetString("IgnoreConfirmTitle"); } }

        public string IgnoreConfirmButtonText { get { return _stringHelper.GetString("IgnoreConfirmButton"); } }

        public string GetIgnoreDescription(GitIgnorePlan plan)
        {
            string location = IgnoreRepositoryText;
            if (plan.Location == GitIgnoreLocation.Local)
            {
                location = IgnoreLocalText;
            }

            if (plan.Pattern != null)
            {
                return _stringHelper.Format("IgnorePatternConfirmDescription", plan.Pattern, location);
            }
            if (plan.DirectoryPath != null)
            {
                return _stringHelper.Format("IgnoreDirectoryConfirmDescription", plan.DirectoryPath + "/", location);
            }
            return _stringHelper.Format("IgnoreConfirmDescription", plan.Entries.Count, location);
        }

        public string GetDiscardImpactText(IReadOnlyList<GitDiscardPlan> plans)
        {
            int untrackedCount = plans.Count(plan => plan.IsUntracked);
            int renameCount = plans.Count(plan => plan.IsWorktreeRename);
            int trackedCount = plans.Count - untrackedCount;
            if (untrackedCount == 0)
            {
                return _stringHelper.Format("DiscardTrackedImpact", trackedCount, renameCount);
            }
            if (trackedCount == 0)
            {
                return _stringHelper.Format("DeleteUntrackedImpact", untrackedCount);
            }

            return _stringHelper.Format("DiscardBatchImpact", trackedCount, untrackedCount, renameCount);
        }

        public string GetDiscardConfirmText(IReadOnlyList<GitDiscardPlan> plans)
        {
            if (plans.All(plan => plan.IsUntracked) == true)
            {
                return _stringHelper.GetString("DiscardConfirmUntracked");
            }
            if (plans.Any(plan => plan.IsUntracked) == true)
            {
                return _stringHelper.GetString("DiscardConfirmMixed");
            }

            return _stringHelper.GetString("DiscardConfirmTracked");
        }

        public string StopTrackingTitleText { get { return _stringHelper.GetString("StopTrackingTitle"); } }

        public string StopTrackingConfirmText { get { return _stringHelper.GetString("StopTrackingConfirm"); } }

        public string StopTrackingContextMenuText { get { return _stringHelper.GetString("StopTrackingContextMenu"); } }

        public string GetStopTrackingSelectionText(int count) { return _stringHelper.Format("StopTrackingSelectionCount", count); }

        public string GetStopTrackingDescription(int count) { return _stringHelper.Format("StopTrackingDescription", count); }

        public string LargeStageTitleText { get { return _stringHelper.GetString("LargeStageTitle"); } }

        public string LargeStageContinueText { get { return _stringHelper.GetString("LargeStageContinue"); } }

        public string LargeStageCancelText { get { return _stringHelper.GetString("ReferenceCancel"); } }

        public string LargeStageLfsText { get { return _stringHelper.GetString("LargeStageLfsAction"); } }

        public string GetLargeStageDescription(int count) { return _stringHelper.Format("LargeStageDescription", count) + "\n\n" + _stringHelper.GetString("LargeStageLfsHint"); }

        public string UnstageSelectedText { get { return _stringHelper.GetString("UnstageSelected"); } }

        public string UnstageAllText { get { return _stringHelper.GetString("UnstageAll"); } }

        public string OpenResolveText { get { return _stringHelper.GetString("OpenResolve"); } }

        public string CommitHeadingText { get { return _stringHelper.GetString("CommitHeading"); } }

        public string CommitMessageLabelText { get { return _stringHelper.GetString("CommitMessageLabel"); } }

        public string CommitMessagePlaceholderText { get { return _stringHelper.GetString("CommitMessagePlaceholder"); } }

        public string AmendPreviousCommitText { get { return _stringHelper.GetString("AmendPreviousCommit"); } }

        public string CommitButtonText { get { return _stringHelper.GetString("CommitButton"); } }

        public string PreviewText
        {
            get { return _previewText; }
            private set { SetProperty(ref _previewText, value); }
        }

        public bool PreviewIsUnifiedDiff
        {
            get { return _previewIsUnifiedDiff; }
            private set { SetProperty(ref _previewIsUnifiedDiff, value); }
        }

        public bool HasPreviewHunks
        {
            get
            {
                if (_hunkPreview == null)
                {
                    return false;
                }
                return _hunkPreview.Hunks.Count > 0;
            }
        }

        public bool CanLoadLargeDiff
        {
            get { return _canLoadLargeDiff; }
            private set { SetProperty(ref _canLoadLargeDiff, value); }
        }

        public string LoadLargeDiffText { get { return _stringHelper.GetString("LoadLargeDiff"); } }

        public string PreviewSelectionActionText
        {
            get
            {
                if (_hunkPreview != null)
                {
                    if (_hunkPreview.IsStaged == true)
                    {
                        return _stringHelper.GetString("LocalUnstageHunkAction");
                    }
                }
                return _stringHelper.GetString("LocalStageHunkAction");
            }
        }

        public string PreviewSelectionHintText { get { return _stringHelper.GetString("LocalSelectedLinesHint"); } }

        public string PreviewDescription
        {
            get
            {
                if (_previewDescriptionLocalization != null)
                {
                    return _previewDescriptionLocalization.GetText(_stringHelper);
                }
                return _previewDescription;
            }
            private set { _previewDescriptionLocalization = null; SetProperty(ref _previewDescription, value); }
        }

        public string ErrorText
        {
            get
            {
                if (_errorTextLocalization != null)
                {
                    return _errorTextLocalization.GetText(_stringHelper);
                }
                return _errorText;
            }
            private set
            {
                _errorTextLocalization = null;
                if (SetProperty(ref _errorText, value) == true)
                {
                    OnPropertyChanged(nameof(HasError));
                }
            }
        }

        public bool HasError { get { return ErrorText.Length > 0; } }

        internal void DismissError()
        {
            if (_repository != null)
            {
                // Without this the next refresh would show the closed error again.
                _queuedMutationErrors.Remove(_repository.RootPath);
            }
            ErrorText = string.Empty;
        }

        internal void AddWorkMessages(List<WorkMessage> messages)
        {
            if (_errorTextLocalization != null)
            {
                messages.Add(new WorkMessage(_errorTextLocalization, _errorTextLocalization));
            }
        }

        public string StatusText
        {
            get
            {
                if (_statusTextLocalization != null)
                {
                    return _statusTextLocalization.GetText(_stringHelper);
                }
                return _statusText;
            }
            private set { _statusTextLocalization = null; SetProperty(ref _statusText, value); }
        }

        public string CommitMessage
        {
            get { return _commitMessage; }
            set
            {
                if (SetProperty(ref _commitMessage, value) == true)
                {
                    OnPropertyChanged(nameof(CommitHint));
                    CommitCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public bool Amend
        {
            get { return _amend; }
            set
            {
                if (SetProperty(ref _amend, value) == false)
                {
                    return;
                }

                _amendVersion++;
                if (value == true)
                {
                    ErrorText = string.Empty;
                    _draftCommitMessage = CommitMessage;
                    SetAmendLoading(true);
                    _ = LoadAmendMessageAsync(_repository, _amendVersion);
                }
                else
                {
                    _amendHeadCommitHash = null;
                    SetAmendLoading(false);
                    CommitMessage = _draftCommitMessage ?? string.Empty;
                    _draftCommitMessage = null;
                    if (_workingStatus != null)
                    {
                        ApplyMergeCommitMessage(_workingStatus.MergeCommitMessage);
                    }
                }

                OnPropertyChanged(nameof(CommitHint));
                CommitCommand.NotifyCanExecuteChanged();
            }
        }

        public bool IsCommitMessageEditable { get { return _isLoadingAmend == false; } }

        public string CommitHint
        {
            get
            {
                if (_isLoadingAmend == true)
                {
                    return _stringHelper.GetString("LoadingAmendMessage");
                }

                if (IsMerging() == true)
                {
                    if (Amend == true)
                    {
                        return _stringHelper.GetString("MergeAmendUnavailable");
                    }
                }

                bool usesPreparedMergeMessage = UsesPreparedMergeMessage();
                if (HasSummary(CommitMessage) == false)
                {
                    if (usesPreparedMergeMessage == false)
                    {
                        return _stringHelper.GetString("EnterCommitMessage");
                    }
                }

                if (_conflictFiles.Count > 0)
                {
                    return _stringHelper.GetString("ResolveBeforeCommit");
                }

                if (IsMerging() == true)
                {
                    if (_stagedFiles.Count == 0)
                    {
                        if (_unstagedFiles.Count > 0)
                        {
                            return _stringHelper.GetString("MergeCommitWithoutUnstaged");
                        }
                    }
                    if (usesPreparedMergeMessage == true)
                    {
                        return _stringHelper.GetString("MergeCommitWithPreparedMessage");
                    }

                    return _stringHelper.GetString("MergeCommitFinishes");
                }

                if (_stagedFiles.Count == 0)
                {
                    return _stringHelper.GetString("StageBeforeCommit");
                }

                return string.Empty;
            }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (SetProperty(ref _isBusy, value) == true)
                {
                    OnPropertyChanged(nameof(IsCommitMessageEditable));
                    NotifyCommandStates();
                }
            }
        }

        public GitWorktreeFile SelectedUnstagedFile
        {
            get { return _selectedUnstagedFile; }
            set
            {
                if (SetProperty(ref _selectedUnstagedFile, value) == false)
                {
                    return;
                }

                if (value != null)
                {
                    SelectedStagedFile = null;
                    SelectedConflictFile = null;
                    _previewPresenter.Request(value, false, false);
                }
                else
                {
                    _previewPresenter.Invalidate();
                    ClearPreviewDisplay();
                }

                NotifyCommandStates();
            }
        }

        public void SetUnstagedSelection(IEnumerable<GitWorktreeFile> files)
        {
            _selectedUnstagedFiles.Clear();
            foreach (GitWorktreeFile file in files)
            {
                if (_unstagedFiles.Contains(file) == false)
                {
                    continue;
                }

                if (file.IsConflict == true)
                {
                    continue;
                }

                _selectedUnstagedFiles.Add(file);
            }

            OnPropertyChanged(nameof(DiscardSelectionText));
            StageSelectedCommand.NotifyCanExecuteChanged();
            DiscardSelectedCommand.NotifyCanExecuteChanged();
        }

        private List<GitWorktreeFile> GetUnstagedSelection()
        {
            if (_selectedUnstagedFiles.Count > 0)
            {
                return _selectedUnstagedFiles.ToList();
            }

            if (SelectedUnstagedFile != null)
            {
                return [SelectedUnstagedFile];
            }

            return [];
        }

        public void SetStagedSelection(IEnumerable<GitWorktreeFile> files)
        {
            _selectedStagedFiles.Clear();
            foreach (GitWorktreeFile file in files)
            {
                if (_stagedFiles.Contains(file) == false)
                {
                    continue;
                }

                if (file.IsConflict == true)
                {
                    continue;
                }

                _selectedStagedFiles.Add(file);
            }

            UnstageSelectedCommand.NotifyCanExecuteChanged();
        }

        private List<GitWorktreeFile> GetStagedSelection()
        {
            if (_selectedStagedFiles.Count > 0)
            {
                return _selectedStagedFiles.ToList();
            }

            if (SelectedStagedFile != null)
            {
                return [SelectedStagedFile];
            }

            return [];
        }

        public GitWorktreeFile SelectedStagedFile
        {
            get { return _selectedStagedFile; }
            set
            {
                if (SetProperty(ref _selectedStagedFile, value) == false)
                {
                    return;
                }

                if (value != null)
                {
                    SelectedUnstagedFile = null;
                    SelectedConflictFile = null;
                    _previewPresenter.Request(value, true, false);
                }
                else
                {
                    _previewPresenter.Invalidate();
                    ClearPreviewDisplay();
                }

                NotifyCommandStates();
            }
        }

        public GitWorktreeFile SelectedConflictFile
        {
            get { return _selectedConflictFile; }
            set
            {
                if (SetProperty(ref _selectedConflictFile, value) == false)
                {
                    return;
                }

                if (value != null)
                {
                    SelectedUnstagedFile = null;
                    SelectedStagedFile = null;
                    _previewPresenter.Request(value, false, false);
                }
                else
                {
                    _previewPresenter.Invalidate();
                    ClearPreviewDisplay();
                }

                NotifyCommandStates();
                if (value == null)
                {
                    return;
                }
                if (IsBusy == true)
                {
                    return;
                }
                if (_repository == null)
                {
                    return;
                }
                if (_conflictFiles.Contains(value) == false)
                {
                    return;
                }

                ResolveRequested?.Invoke(value.Path);
            }
        }

        public void Clear()
        {
            Stashes.Clear();
            _requestVersion++;
            _previewPresenter.Invalidate();
            _amendVersion++;
            _repository = null;
            _workingStatus = null;
            _worktreeLoadTask = Task.CompletedTask;
            OnPropertyChanged(nameof(HasRepository));
            _draftCommitMessage = null;
            _automaticMergeCommitMessage = string.Empty;
            _amendHeadCommitHash = null;
            SetProperty(ref _amend, false, nameof(Amend));
            SetAmendLoading(false);
            CommitMessage = string.Empty;
            SelectedUnstagedFile = null;
            _selectedUnstagedFiles.Clear();
            OnPropertyChanged(nameof(DiscardSelectionText));
            SelectedStagedFile = null;
            _selectedStagedFiles.Clear();
            SelectedConflictFile = null;
            _unstagedFiles.Clear();
            _stagedFiles.Clear();
            _conflictFiles.Clear();
            PreviewText = string.Empty;
            PreviewIsUnifiedDiff = false;
            SetLocalizedPreviewDescription(new LocalizedText("LocalPreviewPrompt"));
            ErrorText = string.Empty;
            StatusText = string.Empty;
            IsBusy = false;
            UpdateCounts();
        }

        public void InvalidatePendingRequests()
        {
            _requestVersion++;
            _previewPresenter.Invalidate();
            _amendVersion++;
            Stashes.InvalidatePendingRequests();
            SetAmendLoading(false);
            IsBusy = false;
        }

        public Task LoadAsync(GitRepository repository)
        {
            return LoadWorktreeAsync(repository);
        }

        public Task LoadWorktreeAsync(GitRepository repository)
        {
            return LoadWorktreeAsync(repository, false);
        }

        public Task LoadWorktreeAsync(GitRepository repository, bool propagateReadError)
        {
            if (repository == null)
            {
                throw new ArgumentNullException(nameof(repository));
            }

            bool changed = _repository == null || _repository.RootPath != repository.RootPath;
            if (changed == true)
            {
                Clear();
            }

            _repository = repository;
            Stashes.BindRepository(repository);
            _previewPresenter.Invalidate();
            OnPropertyChanged(nameof(HasRepository));
            if (_queuedMutationErrors.TryGetValue(repository.RootPath, out LocalizedText queuedError) == true)
            {
                SetLocalizedErrorText(queuedError);
            }
            _requestVersion++;
            _worktreeLoadTask = RefreshCoreAsync(repository, _requestVersion, propagateReadError: propagateReadError);
            return _worktreeLoadTask;
        }

        internal async Task LoadStashListAsync(GitRepository repository)
        {
            // The changed files come first when a repository opens.
            await _worktreeLoadTask;
            if (_repository == null)
            {
                return;
            }
            if (_repository.RootPath != repository.RootPath)
            {
                return;
            }
            await Stashes.LoadListAsync();
        }

        public async Task LoadStashesAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }

            int requestVersion = _requestVersion;
            await _worktreeLoadTask;
            if (requestVersion != _requestVersion)
            {
                return;
            }

            GitWorktreeStatus status = _workingStatus;
            if (status == null)
            {
                await Stashes.LoadAsync(repository);
                return;
            }

            await Stashes.LoadAsync(repository, status);
        }

        public async Task<bool> PrepareStashSaveAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return false;
            }

            while (true)
            {
                GitWorktreeStatus status = await WaitForWorkingStatusAsync(repository);
                if (status == null)
                {
                    return false;
                }

                int requestVersion = _requestVersion;
                await LoadStashesAsync();
                if (IsCurrentRepository(repository) == false)
                {
                    return false;
                }
                if (requestVersion == _requestVersion)
                {
                    return true;
                }
            }
        }

        // A refresh can take over the running read, so this waits until no newer read has started. A failed read is repeated once and shows its own error.
        private async Task<GitWorktreeStatus> WaitForWorkingStatusAsync(GitRepository repository)
        {
            bool repeated = false;
            while (true)
            {
                int requestVersion = _requestVersion;
                await _worktreeLoadTask.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
                if (IsCurrentRepository(repository) == false)
                {
                    return null;
                }
                if (requestVersion != _requestVersion)
                {
                    continue;
                }
                if (_workingStatus != null)
                {
                    return _workingStatus;
                }
                if (repeated == true)
                {
                    return null;
                }
                repeated = true;
                _ = RefreshAsync();
            }
        }

        public Task RefreshAsync()
        {
            return RefreshAsync(null, false);
        }

        private Task RefreshAsync(string preferredPath, bool preferStaged, bool propagateReadError = false)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return Task.CompletedTask;
            }

            _requestVersion++;
            _worktreeLoadTask = RefreshCoreAsync(repository, _requestVersion, preferredPath, preferStaged, propagateReadError);
            return _worktreeLoadTask;
        }

        public void ApplyStashWorktreeStatus(GitRepository repository, GitWorktreeStatus status)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(status);
            if (_repository == null)
            {
                return;
            }
            if (_repository.RootPath != repository.RootPath)
            {
                return;
            }

            _requestVersion++;
            _previewPresenter.Invalidate();
            IsBusy = true;
            ErrorText = string.Empty;
            try
            {
                ApplyWorktreeStatus(status);
                _worktreeLoadTask = Task.CompletedTask;
            }
            finally
            {
                IsBusy = false;
            }
        }

        public Task RefreshStashWorktreeAsync(GitRepository repository)
        {
            ArgumentNullException.ThrowIfNull(repository);
            if (_repository == null)
            {
                return Task.CompletedTask;
            }
            if (_repository.RootPath != repository.RootPath)
            {
                return Task.CompletedTask;
            }

            _requestVersion++;
            _worktreeLoadTask = RefreshCoreAsync(repository, _requestVersion);
            return _worktreeLoadTask;
        }

        public Task<GitWorktreeStatus> RefreshStashSaveWorktreeAsync(GitRepository repository)
        {
            ArgumentNullException.ThrowIfNull(repository);
            return _mutationPresenter.RefreshStashSaveWorktreeAsync(this, repository);
        }

        internal int WorktreeRequestVersion => _requestVersion;

        internal int BeginStashSaveWorktreeRefresh()
        {
            int requestVersion = ++_requestVersion;
            _previewPresenter.Invalidate();
            IsBusy = true;
            ErrorText = string.Empty;
            return requestVersion;
        }

        internal void TrackStashSaveWorktreeRefresh(GitRepository repository, int requestVersion, Task<GitWorktreeStatus> request)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (requestVersion != _requestVersion)
            {
                return;
            }
            _worktreeLoadTask = request;
        }

        internal void ApplyStashSaveWorktreeSnapshot(GitWorktreeStatus status)
        {
            ApplyWorktreeStatus(status);
        }

        internal void EndStashSaveWorktreeRefresh(GitRepository repository, int requestVersion)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (requestVersion != _requestVersion)
            {
                return;
            }
            IsBusy = false;
        }

        private async Task RefreshCoreAsync(GitRepository repository, int requestVersion, string preferredPath = null, bool preferStaged = false, bool propagateReadError = false)
        {
            GitRepository binding = _repository;
            _previewPresenter.Invalidate();
            IsBusy = true;
            if (_queuedMutationErrors.ContainsKey(repository.RootPath) == false)
            {
                ErrorText = string.Empty;
            }
            try
            {
                GitWorktreeStatus status = await _workingTreeService.GetStatusAsync(repository);
                if (requestVersion != _requestVersion)
                {
                    return;
                }

                if (ReferenceEquals(binding, _repository) == false)
                {
                    return;
                }

                ApplyWorktreeStatus(status, preferredPath, preferStaged);
                if (_queuedMutationErrors.TryGetValue(repository.RootPath, out LocalizedText queuedError) == true)
                {
                    SetLocalizedErrorText(queuedError);
                }
            }
            catch (Exception exception)
            {
                if (requestVersion != _requestVersion)
                {
                    return;
                }
                if (ReferenceEquals(binding, _repository) == false)
                {
                    return;
                }
                // The shown list stays usable while it is read again. Only a failed read makes its state unknown.
                _workingStatus = null;
                SetLocalizedErrorText(new LocalizedText(exception));
                if (propagateReadError == true)
                {
                    throw;
                }
            }
            finally
            {
                if (requestVersion == _requestVersion)
                {
                    IsBusy = false;
                }
            }
        }

        public void SuspendPreview() { _previewPresenter.Suspend(); }

        public void ResumePreview() { _previewPresenter.Resume(); }

        public void HoldPreviewForMenu() { _previewPresenter.HoldForMenu(); }

        public void ReleasePreviewMenuHold() { _previewPresenter.ReleaseMenuHold(); }

        internal void RequestSelectedPreview(bool loadLargeDiff)
        {
            if (SelectedStagedFile != null)
            {
                _previewPresenter.Request(SelectedStagedFile, true, loadLargeDiff);
                return;
            }
            GitWorktreeFile file = SelectedUnstagedFile ?? SelectedConflictFile;
            if (file != null)
            {
                _previewPresenter.Request(file, false, loadLargeDiff);
            }
        }

        // Only this one read shows the whole diff. A refresh or another selection goes back to the notice.
        private void LoadLargeDiff()
        {
            if (CanLoadLargeDiff == false)
            {
                return;
            }
            ClearPreviewError();
            RequestSelectedPreview(true);
        }

        internal bool IsPreviewSelection(GitWorktreeFile file, bool staged)
        {
            if (staged)
            {
                return ReferenceEquals(file, SelectedStagedFile);
            }
            if (ReferenceEquals(file, SelectedUnstagedFile))
            {
                return true;
            }
            return ReferenceEquals(file, SelectedConflictFile);
        }

        private void ClearPreviewDisplay()
        {
            PreviewText = string.Empty;
            PreviewIsUnifiedDiff = false;
            SetLocalizedPreviewDescription(new LocalizedText("LocalPreviewPrompt"));
        }

        internal void BeginPreviewDisplay()
        {
            PreviewText = string.Empty;
            PreviewIsUnifiedDiff = false;
            SetLocalizedPreviewDescription(new LocalizedText("LocalPreviewLoading"));
        }

        internal void ApplyPreviewDisplay(GitWorktreeFile file, GitFilePreview preview)
        {
            _hunkRepository = _repository;
            _hunkPreview = preview;
            CanLoadLargeDiff = preview.CanLoadLargeDiff;
            PreviewIsUnifiedDiff = file.IsUntracked == false;
            PreviewText = preview.Text;
            SetLocalizedPreviewDescription(new LocalizedText(preview.DescriptionCode, preview.DescriptionArguments.ToArray()));
            OnPropertyChanged(nameof(HasPreviewHunks));
            OnPropertyChanged(nameof(PreviewSelectionActionText));
        }

        internal void ClearPreviewHunks()
        {
            _hunkPreview = null;
            _hunkRepository = null;
            CanLoadLargeDiff = false;
            OnPropertyChanged(nameof(HasPreviewHunks));
            OnPropertyChanged(nameof(PreviewSelectionActionText));
        }

        public Task ApplyPreviewSelectionAsync(string sourceText, IReadOnlyList<int> selectedLineOffsets)
        {
            if (selectedLineOffsets == null)
            {
                return Task.CompletedTask;
            }
            if (selectedLineOffsets.Count == 0)
            {
                return Task.CompletedTask;
            }
            GitRepository repository = _hunkRepository;
            GitFilePreview preview = _hunkPreview;
            if (repository == null)
            {
                ShowMutationCommandError(new GitException("LocalSelectionSetChanged", null, Array.Empty<object>()));
                return Task.CompletedTask;
            }
            if (ReferenceEquals(repository, _repository) == false)
            {
                ShowMutationCommandError(new GitException("LocalSelectionSetChanged", null, Array.Empty<object>()));
                return Task.CompletedTask;
            }
            if (preview == null)
            {
                ShowMutationCommandError(new GitException("LocalSelectionSetChanged", null, Array.Empty<object>()));
                return Task.CompletedTask;
            }
            if (preview.Hunks.Count == 0)
            {
                ShowMutationCommandError(new GitException("LocalSelectionSetChanged", null, Array.Empty<object>()));
                return Task.CompletedTask;
            }
            if (string.Equals(sourceText, preview.Text, StringComparison.Ordinal) == false)
            {
                ShowMutationCommandError(new GitException("LocalSelectionSetChanged", null, Array.Empty<object>()));
                return Task.CompletedTask;
            }

            string key = "LocalStageHunkAction";
            if (preview.IsStaged == true)
            {
                key = "LocalUnstageHunkAction";
            }
            int[] selectedOffsets = selectedLineOffsets.ToArray();
            return _mutationPresenter.ApplySelectedLinesAsync(this, repository, preview, selectedOffsets, new LocalizedText(key));
        }

        internal void ApplyPreviewError(Exception exception, bool loadLargeDiff)
        {
            ClearPreviewError();
            // The error of other work stays above the one of the preview.
            _errorBeforePreview = _errorTextLocalization;
            _previewErrorText = LocalizedText.Lines(_errorBeforePreview, new LocalizedText(exception));
            SetLocalizedErrorText(_previewErrorText);
            SetLocalizedPreviewDescription(new LocalizedText("LocalPreviewFailed"));
            // The button comes back so that the user can try again.
            CanLoadLargeDiff = loadLargeDiff;
        }

        private void ClearPreviewError()
        {
            LocalizedText previewErrorText = _previewErrorText;
            LocalizedText errorBeforePreview = _errorBeforePreview;
            _previewErrorText = null;
            _errorBeforePreview = null;
            if (previewErrorText == null)
            {
                return;
            }
            // The user closed the message or other work replaced it.
            if (ReferenceEquals(previewErrorText, _errorTextLocalization) == false)
            {
                return;
            }
            if (errorBeforePreview == null)
            {
                ErrorText = string.Empty;
                return;
            }
            SetLocalizedErrorText(errorBeforePreview);
        }

        private Task StageSelectedAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return Task.CompletedTask;
            }
            GitWorktreeFile[] files = GetUnstagedSelection().ToArray();
            if (files.Length == 0)
            {
                return Task.CompletedTask;
            }

            string[] selectedPaths = files.Select(file => file.Path).ToArray();
            string preferredPath = files[0].Path;
            GitWorktreeFile primary = SelectedUnstagedFile;
            if (primary != null)
            {
                if (selectedPaths.Contains(primary.Path, StringComparer.Ordinal))
                {
                    preferredPath = primary.Path;
                }
            }
            return RunStageOperationAsync(repository, files, selectedPaths, preferredPath);
        }

        private Task UnstageSelectedAsync()
        {
            return UnstageFilesAsync(_repository, GetStagedSelection());
        }

        public Task UnstageFileAsync(GitRepository repository, GitWorktreeFile file)
        {
            if (repository == null)
            {
                return Task.CompletedTask;
            }
            if (file == null)
            {
                return Task.CompletedTask;
            }

            return UnstageFilesAsync(repository, [file]);
        }

        public Task UnstageFilesAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files)
        {
            if (repository == null)
            {
                return Task.CompletedTask;
            }
            if (files == null)
            {
                return Task.CompletedTask;
            }
            if (files.Count == 0)
            {
                return Task.CompletedTask;
            }

            GitWorktreeFile[] expectedFiles = files.ToArray();
            string preferredPath = expectedFiles[0].Path;
            GitWorktreeFile primaryFile = SelectedStagedFile;
            if (primaryFile != null)
            {
                if (expectedFiles.Contains(primaryFile) == true)
                {
                    preferredPath = primaryFile.Path;
                }
            }

            return _mutationPresenter.UnstageSelectedAsync(this, repository, expectedFiles, preferredPath, new LocalizedText("UnstageSelected"));
        }

        private Task DiscardSelectedAsync()
        {
            return DiscardPathsAsync(GetUnstagedSelection().Select(file => file.Path).ToList());
        }

        public Task DiscardPathsAsync(IReadOnlyList<string> paths)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return Task.CompletedTask;
            }

            if (paths == null)
            {
                return Task.CompletedTask;
            }

            if (paths.Count == 0)
            {
                return Task.CompletedTask;
            }

            List<GitWorktreeFile> files = [];
            foreach (string path in paths.Distinct(StringComparer.Ordinal))
            {
                GitWorktreeFile file = _unstagedFiles.FirstOrDefault(candidate => candidate.Path == path);
                if (file == null)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", path));
                    return Task.CompletedTask;
                }

                if (file.IsConflict == true)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalResolveBeforeDiscard", path));
                    return Task.CompletedTask;
                }

                files.Add(file);
            }

            return DiscardFilesAsync(repository, files);
        }

        public Task DiscardFilesAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files)
        {
            if (ValidateUnstagedMenuFiles(repository, files) == false)
            {
                return Task.CompletedTask;
            }
            foreach (GitWorktreeFile file in files)
            {
                if (file.IsConflict == true)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalResolveBeforeDiscard", file.Path));
                    return Task.CompletedTask;
                }
            }

            GitWorktreeFile[] targets = files.ToArray();
            return QueueMutationAsync(repository, GetDiscardSelectionLocalization(targets), cancellationToken => DiscardCoreAsync(repository, targets, cancellationToken));
        }

        private Task DiscardCoreAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files, CancellationToken cancellationToken)
        {
            return _mutationPresenter.DiscardAsync(this, repository, files, cancellationToken);
        }

        public bool CanIgnorePaths(IReadOnlyList<string> paths)
        {
            if (_repository == null)
            {
                return false;
            }

            if (paths == null)
            {
                return false;
            }

            if (paths.Count == 0)
            {
                return false;
            }

            foreach (string path in paths)
            {
                GitWorktreeFile file = _unstagedFiles.FirstOrDefault(candidate => candidate.Path == path);
                if (file == null)
                {
                    return false;
                }

                if (file.IsUntracked == false)
                {
                    return false;
                }
            }

            return true;
        }

        public bool CanStopTrackingPaths(IReadOnlyList<string> paths)
        {
            if (_repository == null)
            {
                return false;
            }

            if (paths == null)
            {
                return false;
            }

            if (paths.Count == 0)
            {
                return false;
            }

            foreach (string path in paths)
            {
                GitWorktreeFile file = _unstagedFiles.FirstOrDefault(candidate => candidate.Path == path);
                if (file == null)
                {
                    return false;
                }
                if (file.IsUntracked == true)
                {
                    return false;
                }
                if (file.IsConflict == true)
                {
                    return false;
                }
                if (string.IsNullOrEmpty(file.OriginalPath) == false)
                {
                    return false;
                }
            }

            return true;
        }

        public Task StopTrackingPathsAsync(IReadOnlyList<string> paths)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return Task.CompletedTask;
            }
            if (paths == null)
            {
                return Task.CompletedTask;
            }
            if (paths.Count == 0)
            {
                return Task.CompletedTask;
            }

            List<GitWorktreeFile> files = [];
            foreach (string path in paths.Distinct(StringComparer.Ordinal))
            {
                GitWorktreeFile file = _unstagedFiles.FirstOrDefault(candidate => candidate.Path == path);
                if (file == null)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", path));
                    return Task.CompletedTask;
                }
                if (file.IsUntracked == true)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", path));
                    return Task.CompletedTask;
                }
                if (file.IsConflict == true)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", path));
                    return Task.CompletedTask;
                }
                if (string.IsNullOrEmpty(file.OriginalPath) == false)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", path));
                    return Task.CompletedTask;
                }

                files.Add(file);
            }

            return StopTrackingFilesAsync(repository, files);
        }

        public Task StopTrackingFilesAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files)
        {
            if (ValidateUnstagedMenuFiles(repository, files) == false)
            {
                return Task.CompletedTask;
            }
            foreach (GitWorktreeFile file in files)
            {
                if (file.IsUntracked == true)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", file.Path));
                    return Task.CompletedTask;
                }
                if (file.IsConflict == true)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", file.Path));
                    return Task.CompletedTask;
                }
                if (string.IsNullOrEmpty(file.OriginalPath) == false)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", file.Path));
                    return Task.CompletedTask;
                }
            }

            GitWorktreeFile[] targets = files.ToArray();
            return QueueMutationAsync(repository, new LocalizedText("StopTrackingSelectionCount", targets.Length), cancellationToken => StopTrackingCoreAsync(repository, targets, cancellationToken));
        }

        private Task StopTrackingCoreAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files, CancellationToken cancellationToken)
        {
            return _mutationPresenter.StopTrackingAsync(this, repository, files, cancellationToken);
        }

        public Task IgnorePathsAsync(IReadOnlyList<string> paths, GitIgnoreLocation location)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return Task.CompletedTask;
            }
            if (paths == null)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return Task.CompletedTask;
            }
            if (paths.Count == 0)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return Task.CompletedTask;
            }

            List<GitWorktreeFile> files = [];
            foreach (string path in paths.Distinct(StringComparer.Ordinal))
            {
                GitWorktreeFile file = _unstagedFiles.FirstOrDefault(candidate => candidate.Path == path);
                if (file == null)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", path));
                    return Task.CompletedTask;
                }

                files.Add(file);
            }

            return IgnoreFilesAsync(repository, files, location);
        }

        public Task IgnoreFilesAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files, GitIgnoreLocation location)
        {
            if (ValidateUnstagedMenuFiles(repository, files) == false)
            {
                return Task.CompletedTask;
            }
            foreach (GitWorktreeFile file in files)
            {
                if (file.IsUntracked == false)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", file.Path));
                    return Task.CompletedTask;
                }
                if (file.IsConflict == true)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", file.Path));
                    return Task.CompletedTask;
                }
            }

            GitWorktreeFile[] targets = files.ToArray();
            return QueueMutationAsync(repository, new LocalizedText("IgnoreMenu"), cancellationToken => IgnoreCoreAsync(repository, targets, location, cancellationToken));
        }

        private bool ValidateUnstagedMenuFiles(GitRepository repository, IReadOnlyList<GitWorktreeFile> files)
        {
            if (repository == null)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return false;
            }
            if (IsCurrentRepository(repository) == false)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return false;
            }
            if (files == null)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return false;
            }
            if (files.Count == 0)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return false;
            }

            List<GitWorktreeFile> current = [];
            foreach (GitWorktreeFile file in files)
            {
                GitWorktreeFile match = _unstagedFiles.FirstOrDefault(candidate => candidate.Path == file.Path);
                if (match == null)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalSelectedFileUnavailable", file.Path));
                    return false;
                }
                current.Add(match);
            }
            try
            {
                _workingTreeService.ValidateSelectedFiles(files, current, false);
                return true;
            }
            catch (GitException exception)
            {
                SetLocalizedErrorText(new LocalizedText(exception));
                return false;
            }
        }

        private Task IgnoreCoreAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files, GitIgnoreLocation location, CancellationToken cancellationToken)
        {
            return _mutationPresenter.IgnoreAsync(this, repository, files, location, cancellationToken);
        }

        private Task StageAllAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return Task.CompletedTask;
            }

            return RunStageOperationAsync(repository, _unstagedFiles.ToArray(), null, SelectedUnstagedFile?.Path);
        }

        private Task RunStageOperationAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> expectedFiles, IReadOnlyList<string> selectedPaths, string preferredPath)
        {
            LocalizedText operationName = new("StageAll");
            if (selectedPaths != null)
            {
                operationName = new LocalizedText("StageSelected");
            }

            return _mutationPresenter.StageAsync(this, repository, expectedFiles, selectedPaths, preferredPath, operationName);
        }

        private Task UnstageAllAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return Task.CompletedTask;
            }

            GitWorktreeFile[] expectedFiles = _stagedFiles.ToArray();
            string preferredPath = SelectedStagedFile?.Path;
            return _mutationPresenter.UnstageAllAsync(this, repository, expectedFiles, preferredPath, new LocalizedText("UnstageAll"));
        }

        private Task CommitAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return Task.CompletedTask;
            }

            if (UsesPreparedMergeMessage() == true)
            {
                _automaticMergeCommitMessage = _workingStatus.MergeCommitMessage;
                CommitMessage = _automaticMergeCommitMessage;
            }
            string message = CommitMessage;
            bool amend = Amend;
            GitWorktreeStatus expectedStatus = _workingStatus;
            if (expectedStatus == null)
            {
                SetLocalizedErrorText(new LocalizedText("LocalSelectionSetChanged"));
                return Task.CompletedTask;
            }
            if (amend == true)
            {
                expectedStatus = new GitWorktreeStatus(expectedStatus.Files, expectedStatus.MergeCommitMessage, _amendHeadCommitHash, expectedStatus.IndexEntries, expectedStatus.MergeHead);
            }
            // Read now, because the commit can wait for earlier work and the upstream or its address can change by then.
            Task<GitPushTarget> pushTarget = Task.FromResult<GitPushTarget>(null);
            if (ReadPushTargetAsync != null)
            {
                pushTarget = ReadPushTargetAsync(repository);
            }
            return _mutationPresenter.CommitAsync(this, repository, message, amend, expectedStatus, pushTarget, new LocalizedText("CommitButton"));
        }

        internal void ClearCommittedDraft(GitRepository repository, string message, bool amend)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (CommitMessage != message)
            {
                return;
            }
            if (Amend != amend)
            {
                return;
            }

            Amend = false;
            CommitMessage = string.Empty;
            _automaticMergeCommitMessage = string.Empty;
        }

        internal void ApplyCommitResult(GitRepository repository, string hash, Task<GitPushTarget> pushTarget, Exception readError)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }

            if (string.IsNullOrEmpty(hash) == true)
            {
                SetLocalizedStatusText(new LocalizedText("LocalCommittedWithoutHash"));
            }
            else
            {
                SetLocalizedStatusText(new LocalizedText("LocalCommittedNotice", hash));
            }
            if (readError != null)
            {
                SetLocalizedErrorText(new LocalizedText("LocalCommitSucceededRefreshFailed", new LocalizedText(readError)));
            }
            else if (string.IsNullOrEmpty(ErrorText) == false)
            {
                if (_errorTextLocalization != null)
                {
                    SetLocalizedErrorText(new LocalizedText("LocalCommitSucceededRefreshFailed", _errorTextLocalization));
                }
            }
            Committed?.Invoke(hash, pushTarget);
        }

        internal bool BeginMutation(GitRepository repository)
        {
            bool active = IsCurrentRepository(repository);
            if (active == true)
            {
                IsBusy = true;
                ErrorText = string.Empty;
            }

            return active;
        }

        internal Task RefreshAfterMutationAsync(GitRepository repository, string preferredPath, bool preferStaged, bool propagateReadError = false)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return Task.CompletedTask;
            }

            return RefreshAsync(preferredPath, preferStaged, propagateReadError);
        }

        internal void EndMutation(GitRepository repository, bool active)
        {
            if (active == false)
            {
                return;
            }
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }

            IsBusy = false;
        }

        private Task QueueMutationAsync(GitRepository repository, LocalizedText operationName, Func<CancellationToken, Task> operation)
        {
            return _mutationPresenter.EnqueueAsync(this, repository, operationName, operation);
        }

        internal void ClearQueuedMutationError(GitRepository repository)
        {
            _queuedMutationErrors.Remove(repository.RootPath);
        }

        internal void RememberMutationError(GitRepository repository, LocalizedText operationName, Exception exception)
        {
            LocalizedText error = new("LocalMutationErrorWithOperation", operationName, GetLocalizedMutationError(exception));
            _queuedMutationErrors[repository.RootPath] = error;
            if (IsCurrentRepository(repository))
            {
                SetLocalizedErrorText(error);
            }
        }

        internal string GetMutationErrorText(Exception exception)
        {
            return _errorLocalizer.GetDisplayMessage(exception);
        }

        private static LocalizedText GetLocalizedMutationError(Exception exception)
        {
            if (exception is GitException gitException)
            {
                if (gitException.ErrorCode == "LocalHunkAppliedRefreshFailed")
                {
                    return new LocalizedText(gitException.ErrorCode, new LocalizedText(gitException.InnerException));
                }
                if (gitException.ErrorCode == "WorkingStopTrackingPartialFailure")
                {
                    return new LocalizedText(gitException.ErrorCode, new LocalizedText(gitException.InnerException));
                }
                if (gitException.ErrorCode == "DiscardBatchPartialFailure")
                {
                    object[] arguments = gitException.Arguments.ToArray();
                    arguments[arguments.Length - 1] = new LocalizedText(gitException.InnerException);
                    return new LocalizedText(gitException.ErrorCode, arguments);
                }
            }
            return new LocalizedText(exception);
        }

        private void ShowMutationCommandError(Exception exception)
        {
            SetLocalizedErrorText(new LocalizedText(exception));
        }

        internal bool IsCurrentRepository(GitRepository repository)
        {
            if (_repository == null)
            {
                return false;
            }

            StringComparison comparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows() == true)
            {
                comparison = StringComparison.OrdinalIgnoreCase;
            }

            return string.Equals(_repository.RootPath, repository.RootPath, comparison);
        }

        private void OpenResolve()
        {
            GitWorktreeFile file = SelectedConflictFile;
            if (file == null)
            {
                file = _conflictFiles.FirstOrDefault();
            }

            if (file == null)
            {
                return;
            }
            if (IsBusy == true)
            {
                return;
            }

            ResolveRequested?.Invoke(file.Path);
        }

        private async Task LoadAmendMessageAsync(GitRepository repository, int amendVersion)
        {
            if (repository == null)
            {
                Amend = false;
                return;
            }

            try
            {
                // Until the files have been read it is unknown whether there is a commit to amend.
                GitWorktreeStatus status = _workingStatus ?? await WaitForWorkingStatusAsync(repository);
                if (amendVersion != _amendVersion)
                {
                    return;
                }
                if (status == null)
                {
                    Amend = false;
                    return;
                }

                _amendHeadCommitHash = status.HeadCommitHash;
                string message = await _workingTreeService.GetHeadCommitMessageAsync(repository, _amendHeadCommitHash);
                if (amendVersion != _amendVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                if (Amend == false)
                {
                    return;
                }

                CommitMessage = message;
                SetAmendLoading(false);
            }
            catch (Exception exception)
            {
                if (amendVersion != _amendVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                if (Amend == false)
                {
                    return;
                }

                Amend = false;
                SetLocalizedErrorText(new LocalizedText(exception));
            }
        }

        private void SetAmendLoading(bool value)
        {
            if (_isLoadingAmend == value)
            {
                return;
            }

            _isLoadingAmend = value;
            OnPropertyChanged(nameof(IsCommitMessageEditable));
            OnPropertyChanged(nameof(CommitHint));
            CommitCommand.NotifyCanExecuteChanged();
        }

        private static bool HasSummary(string message)
        {
            if (string.IsNullOrWhiteSpace(message) == true)
            {
                return false;
            }

            string firstLine = message.Split('\n')[0];
            return string.IsNullOrWhiteSpace(firstLine) == false;
        }

        private bool IsMerging()
        {
            if (_workingStatus == null)
            {
                return false;
            }

            return _workingStatus.IsMerging;
        }

        // A refresh keeps a deleted merge message deleted, so an empty box still has to be able to finish the merge.
        private bool UsesPreparedMergeMessage()
        {
            if (IsMerging() == false)
            {
                return false;
            }
            if (Amend == true)
            {
                return false;
            }
            if (string.IsNullOrWhiteSpace(CommitMessage) == false)
            {
                return false;
            }

            return HasSummary(_workingStatus.MergeCommitMessage);
        }

        private void UpdateCounts()
        {
            OnPropertyChanged(nameof(HasStagedFiles));
            OnPropertyChanged(nameof(HasUnstagedFiles));
            OnPropertyChanged(nameof(DiscardSelectionText));
            OnPropertyChanged(nameof(HasConflicts));
            OnPropertyChanged(nameof(ConflictsHeadingText));
            OnPropertyChanged(nameof(CommitHint));
            CommitCommand.NotifyCanExecuteChanged();
            NotifyCommandStates();
        }

        private void NotifyCommandStates()
        {
            RefreshCommand.NotifyCanExecuteChanged();
            StageSelectedCommand.NotifyCanExecuteChanged();
            UnstageSelectedCommand.NotifyCanExecuteChanged();
            StageAllCommand.NotifyCanExecuteChanged();
            DiscardSelectedCommand.NotifyCanExecuteChanged();
            UnstageAllCommand.NotifyCanExecuteChanged();
            CommitCommand.NotifyCanExecuteChanged();
            OpenResolveCommand.NotifyCanExecuteChanged();
        }

        private bool CanRefresh() { return _repository != null && IsBusy == false; }

        private bool CanStageSelected()
        {
            if (_repository == null)
            {
                return false;
            }

            return GetUnstagedSelection().Count > 0;
        }

        private bool CanDiscardSelected()
        {
            if (_repository == null)
            {
                return false;
            }

            List<GitWorktreeFile> files = GetUnstagedSelection();
            if (files.Count == 0)
            {
                return false;
            }

            if (files.Any(file => file.IsConflict) == true)
            {
                return false;
            }

            return files.All(file => file.IsUnstaged);
        }

        private void ApplyWorktreeStatus(GitWorktreeStatus status, string preferredPath = null, bool preferStaged = false)
        {
            _workingStatus = status;
            ApplyMergeCommitMessage(status.MergeCommitMessage);
            Stashes.SetWorktreeStatus(_repository, status);
            string selectedPath = SelectedUnstagedFile?.Path ?? SelectedStagedFile?.Path ?? SelectedConflictFile?.Path;
            bool selectedStaged = SelectedStagedFile != null;
            bool selectedConflict = SelectedConflictFile != null;
            if (preferredPath != null)
            {
                selectedPath = preferredPath;
                selectedStaged = preferStaged;
                selectedConflict = false;
            }

            SelectedUnstagedFile = null;
            _selectedUnstagedFiles.Clear();
            OnPropertyChanged(nameof(DiscardSelectionText));
            SelectedStagedFile = null;
            _selectedStagedFiles.Clear();
            SelectedConflictFile = null;
            _unstagedFiles.Clear();
            _stagedFiles.Clear();
            _conflictFiles.Clear();
            foreach (GitWorktreeFile file in status.Files)
            {
                string statusText = _stringHelper.GetString(file.StatusCode);
                if (file.IsPartiallyStaged == true)
                {
                    statusText = _stringHelper.Format("WorktreeStatusPartiallyStaged", statusText);
                }
                file.DisplayStatusText = statusText;

                if (file.IsConflict == true)
                {
                    _conflictFiles.Add(file);
                    continue;
                }

                if (file.IsUnstaged == true)
                {
                    _unstagedFiles.Add(file);
                }

                if (file.IsStaged == true)
                {
                    _stagedFiles.Add(file);
                }
            }

            UpdateCounts();
            GitWorktreeFile selected = null;
            if (selectedPath != null)
            {
                if (selectedConflict == true)
                {
                    selected = _conflictFiles.FirstOrDefault(file => file.Path == selectedPath);
                    SelectedConflictFile = selected;
                }
                else if (selectedStaged == true)
                {
                    selected = _stagedFiles.FirstOrDefault(file => file.Path == selectedPath);
                    SelectedStagedFile = selected;
                }
                else
                {
                    selected = _unstagedFiles.FirstOrDefault(file => file.Path == selectedPath);
                    SelectedUnstagedFile = selected;
                }

                if (selected == null)
                {
                    selected = _unstagedFiles.FirstOrDefault(file => file.Path == selectedPath);
                    SelectedUnstagedFile = selected;
                }

                if (selected == null)
                {
                    selected = _stagedFiles.FirstOrDefault(file => file.Path == selectedPath);
                    SelectedStagedFile = selected;
                }
            }

            if (selected == null)
            {
                PreviewText = string.Empty;
                PreviewIsUnifiedDiff = false;
                SetLocalizedPreviewDescription(new LocalizedText("LocalPreviewPrompt"));
            }

            SetLocalizedStatusText(new LocalizedText("LocalChangesStatusCount", _unstagedFiles.Count, _stagedFiles.Count, _conflictFiles.Count));
        }

        private void ApplyMergeCommitMessage(string message)
        {
            if (Amend)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                if (_automaticMergeCommitMessage.Length == 0)
                {
                    return;
                }
                if (CommitMessage == _automaticMergeCommitMessage)
                {
                    CommitMessage = string.Empty;
                }

                _automaticMergeCommitMessage = string.Empty;
                return;
            }

            if (_automaticMergeCommitMessage.Length > 0)
            {
                if (CommitMessage != _automaticMergeCommitMessage)
                {
                    return;
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(CommitMessage) == false)
                {
                    return;
                }
            }

            CommitMessage = message;
            _automaticMergeCommitMessage = message;
        }

        private bool CanUnstageSelected()
        {
            if (_repository == null)
            {
                return false;
            }

            return GetStagedSelection().Count > 0;
        }

        private bool CanStageAll()
        {
            if (_repository == null)
            {
                return false;
            }

            return _unstagedFiles.Count > 0;
        }

        private bool CanUnstageAll()
        {
            if (_repository == null)
            {
                return false;
            }

            return _stagedFiles.Count > 0;
        }

        private bool CanCommit()
        {
            if (_repository == null)
            {
                return false;
            }

            if (_isLoadingAmend == true)
            {
                return false;
            }

            if (HasSummary(CommitMessage) == false)
            {
                if (UsesPreparedMergeMessage() == false)
                {
                    return false;
                }
            }

            if (_conflictFiles.Count > 0)
            {
                return false;
            }

            if (IsMerging() == true)
            {
                return Amend == false;
            }

            return _stagedFiles.Count > 0;
        }

        private bool CanOpenResolve() { return HasConflicts == true && IsBusy == false; }
    }
}
