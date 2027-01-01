using Bough.App.Commands;
using Bough.App.Composition;
using Bough.App.Interfaces;
using Bough.App.Localization;
using Bough.App.Presenters;
using Bough.Core.Git;
using Dignus.DependencyInjection.Attributes;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bough.App.ViewModels.Models;
using Bough.Core.Git.Models;
using Bough.Core.Internals;
using Bough.App.Internals;

namespace Bough.App.ViewModels
{
    [Injectable(Dignus.DependencyInjection.LifeScope.Singleton)]
    public class MainWindowViewModel : ViewModelBase, IStashMutationCompletion, IConflictStageCompletion
    {
        private readonly GitRepositoryService _repositoryService;
        private readonly GitSettingsService _settingsService;
        private readonly GitOperationQueue _operationQueue;
        private readonly StringHelper _stringHelper;
        private readonly GitErrorLocalizer _errorLocalizer;
        private readonly MainWindowRemoteCompletionPresenter _remoteCompletionPresenter;
        private readonly MainWindowRevertPresenter _revertPresenter;
        private readonly RemoteAutoFetchPresenter _autoFetchPresenter;
        private readonly StringComparer _pathComparer;
        private readonly Dictionary<string, string> _autoOpenedConflicts;
        private readonly Dictionary<string, int> _historyReferenceVersions;
        private GitRepository _repository;
        private GitRepository _refreshingRepository;
        private object _refreshStatusSource;
        private string _repositoryName;
        private string _repositoryMeta;
        private LocalizedText _keptProblem;
        private LocalizedText _statusText;
        private LocalizedText _mainStatusText;
        private object _mainStatusSource;
        private LocalizedText _actionResult;
        private bool _actionNeedsRefresh;
        private int _actionVersion;
        private LocalizedText[] _mainStatusErrors = Array.Empty<LocalizedText>();
        private bool _isCloseWaiting;
        private IReadOnlyList<WorkMessage> _closeWaitMessages = Array.Empty<WorkMessage>();
        private string _visibleGitSettingsStatusMessage = string.Empty;
        private string _visibleLocalChangesErrorText = string.Empty;
        private string _visibleStashErrorText = string.Empty;
        private string _visibleStashStatusText = string.Empty;
        private int _gitSettingsStatusViewVersion;
        private int _localChangesStatusViewVersion;
        private int _stashStatusViewVersion;
        private string _runningGitOperationName = string.Empty;
        private int _pendingGitOperationCount;
        private bool _hasRepository;
        private bool _isBusy;
        private bool _isHistoryView;
        private bool _isLocalChangesView;
        private bool _isStashView;
        private bool _isGitSettingsView;
        private bool _isLocalChangesLoading;
        private bool _isReferencesLoading;
        private bool _isRemoteLoading;
        private bool _isRebaseInProgress;
        private GitRevertState _revertState;
        private bool _isRevertStateLoading;
        private int _repositoryRequestVersion;
        private int _historyReferenceChangeVersion;
        private int _tagCommitSelectionRequestVersion;
        private CancellationTokenSource _repositoryOpenCancellation;

        public MainWindowViewModel(GitRepositoryService repositoryService, GitCommitActionService actionService, GitOperationQueue operationQueue, MainWindowChildren children, ConflictResolutionViewModel conflicts, RepositoryListViewModel repositoryList, StringHelper stringHelper, GitErrorLocalizer errorLocalizer, GitSettingsService settingsService, GitRemoteOperationService remoteService)
        {
            _repositoryService = repositoryService;
            _settingsService = settingsService;
            _operationQueue = operationQueue;
            _stringHelper = stringHelper;
            _errorLocalizer = errorLocalizer;
            _remoteCompletionPresenter = new MainWindowRemoteCompletionPresenter(this);
            if (OperatingSystem.IsWindows() == true)
            {
                _pathComparer = StringComparer.OrdinalIgnoreCase;
            }
            else
            {
                _pathComparer = StringComparer.Ordinal;
            }
            _revertPresenter = new MainWindowRevertPresenter(actionService, operationQueue, this, stringHelper, _pathComparer);
            _autoOpenedConflicts = new Dictionary<string, string>(_pathComparer);
            _historyReferenceVersions = new Dictionary<string, int>(_pathComparer);
            History = children.History;
            LocalChanges = children.LocalChanges;
            References = children.References;
            RemoteOperations = children.RemoteOperations;
            _autoFetchPresenter = new RemoteAutoFetchPresenter(this, settingsService, remoteService, operationQueue, stringHelper);
            GitSettings = children.GitSettings;
            Conflicts = conflicts;
            RepositoryList = repositoryList;
            RepositoryPicker = new RepositoryPickerPresenter(repositoryService, repositoryList);
            Conflicts.SetCompletion(this);
            Conflicts.PropertyChanged += OnConflictsPropertyChanged;
            _operationQueue.StateChanged += OnGitOperationQueueStateChanged;
            History.RepositoryChanged += OnHistoryRepositoryChanged;
            History.ReferenceRefreshRequired += OnReferenceRefreshRequired;
            History.ActionMessage += message => SetStatusMessage(message, true);
            History.ActionCompleted += ReportActionResult;
            History.ActionRefreshFailed += ReportActionRefreshFailure;
            History.EarlierActionFailed += KeepProblem;
            History.FileRestored += OnHistoryFileRestored;
            References.PropertyChanged += OnReferencesPropertyChanged;
            GitSettings.PropertyChanged += OnGitSettingsPropertyChanged;
            GitSettings.EarlierActionFailed += KeepProblem;
            LocalChanges.PropertyChanged += OnLocalChangesPropertyChanged;
            LocalChanges.Stashes.PropertyChanged += OnStashPropertyChanged;
            References.ActionCompleted += ReportActionResult;
            References.ActionFailed += message => SetStatusMessage(message, true);
            References.ActionRefreshFailed += ReportActionRefreshFailure;
            References.EarlierActionFailed += KeepProblem;
            References.ActionCleanupFailed += KeepProblem;
            References.RepositoryChanged += OnReferenceRepositoryChanged;
            References.ReferenceRefreshRequired += OnReferenceRefreshRequired;
            References.TagCommitSelected += OnTagCommitSelected;
            References.StashesRequested += OnStashesRequested;
            References.StashSelected += OnStashSelected;
            RemoteOperations.OperationCompleted += OnRemoteOperationCompleted;
            LocalChanges.Committed += OnLocalCommitted;
            LocalChanges.ReadPushTargetAsync = ReadPushTargetForCommitAsync;
            LocalChanges.ResolveRequested += OnLocalResolveRequested;
            _repositoryName = _stringHelper.GetString("OpenRepositoryPrompt");
            _repositoryMeta = _stringHelper.GetString("RepositorySidebarHint");
            RefreshCommand = new AsyncRelayCommand(RefreshAsync, CanRefresh);
            DismissSidebarErrorCommand = new RelayCommand(DismissSidebarError);
            ShowHistoryCommand = new AsyncRelayCommand(ShowHistoryAsync, CanNavigate);
            ShowLocalChangesCommand = new AsyncRelayCommand(ShowLocalChangesAsync, CanNavigate);
            ShowGitSettingsCommand = new AsyncRelayCommand(ShowGitSettingsAsync, CanShowGitSettings);
            ContinueRebaseCommand = new AsyncRelayCommand(ContinueRebaseAsync, CanContinueRebase);
            IsLocalChangesView = true;
            _remoteCompletionPresenter.StartTagPushCandidates();
        }

        internal Task PauseTagPushCandidatesAsync()
        {
            return _remoteCompletionPresenter.PauseTagPushCandidatesAsync();
        }

        internal void ResumeTagPushCandidates()
        {
            _remoteCompletionPresenter.ResumeTagPushCandidates();
        }

        internal void StopTagPushCandidates()
        {
            _remoteCompletionPresenter.StopTagPushCandidates();
        }

        public event Action<string> ConflictWindowRequested;
        public event Action ConflictResolutionCompleted;
        internal Func<GitRepository, int, string, GitPushTarget, Task<bool>> PushAfterCommitRequestedAsync { get; set; }

        internal void StartAutoFetch()
        {
            _autoFetchPresenter.Start();
        }

        internal Task PauseAutoFetchAsync()
        {
            return _autoFetchPresenter.PauseAsync();
        }

        internal void ResumeAutoFetch()
        {
            _autoFetchPresenter.Resume();
        }

        internal void StopAutoFetch()
        {
            _autoFetchPresenter.Stop();
        }

        public ConflictResolutionViewModel Conflicts { get; }
        public override void RefreshLocalization()
        {
            RepositoryList.RefreshLocalization();
            if (HasRepository == false)
            {
                RepositoryName = _stringHelper.GetString("OpenRepositoryPrompt");
                RepositoryMeta = _stringHelper.GetString("RepositorySidebarHint");
            }
            if (_repository != null)
            {
                RepositoryMeta = FormatRepositoryMeta(_repository);
            }
            base.RefreshLocalization();
        }
        public RepositoryListViewModel RepositoryList { get; }
        internal RepositoryPickerPresenter RepositoryPicker { get; }
        public HistoryViewModel History { get; }
        public ReferenceExplorerViewModel References { get; }
        public RemoteOperationsViewModel RemoteOperations { get; }
        public GitSettingsViewModel GitSettings { get; }
        public LocalChangesViewModel LocalChanges { get; }

        public string LocalChangesNavigationText { get { return _stringHelper.GetString("LocalChangesHeading"); } }
        public string HistoryNavigationText { get { return _stringHelper.GetString("MainHistoryNavigation"); } }
        public string SettingsNavigationText { get { return _stringHelper.GetString("SettingsTitle"); } }
        public string OpenFolderToolTipText { get { return _stringHelper.GetString("MainOpenFolderToolTip"); } }
        public string OpenFolderAutomationName { get { return _stringHelper.GetString("MainOpenFolderAutomationName"); } }
        public string OpenFolderActionText { get { return _stringHelper.GetString("MainOpenFolderAction"); } }
        public string OpenInText { get { return _stringHelper.GetString("MainOpenIn"); } }
        public string ConsoleToolTipText { get { return _stringHelper.GetString("MainConsoleToolTip"); } }
        public string ConsoleAutomationName { get { return _stringHelper.GetString("MainConsoleAutomationName"); } }
        public string ConsoleText { get { return _stringHelper.GetString("MainConsole"); } }
        public string RebaseProgressLabel { get { return _stringHelper.GetString("RebaseProgressLabel"); } }
        public string ContinueRebaseText { get { return _stringHelper.GetString("RebaseContinueAction"); } }
        public string RebaseStatusText
        {
            get
            {
                if (IsLocalChangesLoading)
                {
                    return _stringHelper.GetString("RebaseCheckingConflicts");
                }
                int conflictCount = Conflicts.ConflictFiles.Count;
                if (conflictCount > 0)
                {
                    return _stringHelper.Format("RebaseResolveBeforeContinue", conflictCount);
                }
                return _stringHelper.GetString("RebaseReadyToContinue");
            }
        }

        public GitRepository CurrentRepository { get { return _repository; } }
        public GitRevertState RevertState { get { return _revertState; } }
        public bool IsRevertInProgress
        {
            get
            {
                if (_revertState == null)
                {
                    return false;
                }
                return _revertState.IsInProgress;
            }
        }
        public string RevertProgressLabel { get { return _stringHelper.GetString("MainRevertProgressLabel"); } }
        public string ContinueRevertText { get { return _stringHelper.GetString("MainRevertContinueAction"); } }
        public string AbortRevertText { get { return _stringHelper.GetString("MainRevertAbortAction"); } }
        public string RevertStatusText
        {
            get
            {
                if (_isRevertStateLoading)
                {
                    return _stringHelper.GetString("MainRevertCheckingConflicts");
                }
                if (IsLocalChangesLoading)
                {
                    return _stringHelper.GetString("MainRevertCheckingConflicts");
                }
                int conflicts = Conflicts.ConflictFiles.Count;
                if (_revertState != null)
                {
                    conflicts = Math.Max(conflicts, _revertState.ConflictPaths.Count);
                }
                if (conflicts > 0)
                {
                    return _stringHelper.Format("MainRevertResolveBeforeContinue", conflicts);
                }
                if (Conflicts.HasUnsavedConflictEdits)
                {
                    return _stringHelper.GetString("MainRevertSaveDraftBeforeContinue");
                }
                return _stringHelper.GetString("MainRevertReadyToContinue");
            }
        }
        public bool CanContinueRevert
        {
            get
            {
                if (CanAbortRevert == false)
                {
                    return false;
                }
                if (IsLocalChangesLoading)
                {
                    return false;
                }
                if (Conflicts.ConflictFiles.Count > 0)
                {
                    return false;
                }
                if (_revertState.ConflictPaths.Count > 0)
                {
                    return false;
                }
                return Conflicts.HasUnsavedConflictEdits == false;
            }
        }
        public bool CanAbortRevert
        {
            get
            {
                if (HasRepository == false)
                {
                    return false;
                }
                if (IsRevertInProgress == false)
                {
                    return false;
                }
                if (_isRevertStateLoading)
                {
                    return false;
                }
                if (IsBusy)
                {
                    return false;
                }
                return Conflicts.IsBusy == false;
            }
        }

        public int RepositoryRequestVersion { get { return _repositoryRequestVersion; } }
        public bool IsRepositoryMutationInProgress
        {
            get
            {
                if (Conflicts.IsSaving == true)
                {
                    return true;
                }
                return RemoteOperations.IsBusy;
            }
        }

        public string GitOperationQueueStatusText
        {
            get
            {
                if (_pendingGitOperationCount == 0)
                {
                    return _runningGitOperationName;
                }
                if (_runningGitOperationName.Length == 0)
                {
                    return $"+{_pendingGitOperationCount}";
                }
                return $"{_runningGitOperationName} · +{_pendingGitOperationCount}";
            }
        }

        public bool HasGitOperationQueueStatus
        {
            get { return _runningGitOperationName.Length > 0 || _pendingGitOperationCount > 0; }
        }

        public bool IsGitOperationRunning
        {
            get { return _runningGitOperationName.Length > 0; }
        }

        public bool IsMainProgress
        {
            get
            {
                if (GitSettings.AppUpdate.IsDownloading == true)
                {
                    return true;
                }
                if (IsBusy == true)
                {
                    return true;
                }
                if (IsRemoteLoading == true)
                {
                    return true;
                }
                if (IsReferencesLoading == true)
                {
                    return true;
                }
                if (IsLocalChangesLoading == true)
                {
                    return true;
                }
                if (Conflicts.IsBusy == true)
                {
                    return true;
                }
                if (RemoteOperations.IsBusy == true)
                {
                    return true;
                }
                return IsGitOperationRunning;
            }
        }

        public string SidebarStatusText
        {
            get
            {
                List<string> messages = new();
                if (_isCloseWaiting == true)
                {
                    AddSidebarStatusMessage(messages, _stringHelper.GetString("MainCloseAfterWork"));
                }
                AddSidebarStatusMessage(messages, References.BranchSwitchFailureMessage);
                AddSidebarStatusMessage(messages, References.PendingBranchSwitchMessage);
                AddSidebarStatusMessage(messages, GitOperationQueueStatusText);
                if (_keptProblem != null)
                {
                    AddSidebarStatusMessage(messages, _keptProblem.GetText(_stringHelper));
                }
                AddSidebarStatusMessage(messages, MainStatusMessage);
                if (IsLocalChangesView == true)
                {
                    AddScreenStatusMessage(messages, _visibleLocalChangesErrorText);
                }
                if (IsStashView == true)
                {
                    AddScreenStatusMessage(messages, _visibleStashErrorText);
                    if (string.IsNullOrWhiteSpace(_visibleStashErrorText) == true)
                    {
                        AddSidebarStatusMessage(messages, _visibleStashStatusText);
                    }
                }
                if (IsGitSettingsView == true)
                {
                    AddSidebarStatusMessage(messages, _visibleGitSettingsStatusMessage);
                }
                AddScreenStatusMessage(messages, References.StatusMessage);
                return string.Join(Environment.NewLine, messages);
            }
        }

        public bool HasSidebarError
        {
            get
            {
                if (References.HasError == true)
                {
                    return true;
                }
                if (_keptProblem != null)
                {
                    return true;
                }
                if (_mainStatusText != null)
                {
                    if (_mainStatusText.HasError == true)
                    {
                        return true;
                    }
                }
                if (_visibleLocalChangesErrorText.Length > 0)
                {
                    return true;
                }
                if (_visibleStashErrorText.Length > 0)
                {
                    return true;
                }
                if (_visibleGitSettingsStatusMessage.Length == 0)
                {
                    return false;
                }
                return GitSettings.HasStatusError;
            }
        }

        public string DismissSidebarErrorText { get { return _stringHelper.GetString("MainDismissError"); } }

        public bool HasSidebarStatusText { get { return SidebarStatusText.Length > 0; } }
        public bool HasSidebarStatus { get { return HasSidebarStatusText || IsMainProgress; } }

        public AsyncRelayCommand RefreshCommand { get; }

        public RelayCommand DismissSidebarErrorCommand { get; }

        public AsyncRelayCommand ShowHistoryCommand { get; }
        public AsyncRelayCommand ShowLocalChangesCommand { get; }
        public AsyncRelayCommand ShowGitSettingsCommand { get; }
        public AsyncRelayCommand ContinueRebaseCommand { get; }

        public bool IsRebaseInProgress
        {
            get { return _isRebaseInProgress; }
            private set
            {
                if (SetProperty(ref _isRebaseInProgress, value))
                {
                    NotifyRebaseState();
                }
            }
        }

        public bool IsHistoryView
        {
            get { return _isHistoryView; }
            private set
            {
                SetProperty(ref _isHistoryView, value);
            }
        }

        public bool IsLocalChangesView
        {
            get { return _isLocalChangesView; }
            private set
            {
                if (SetProperty(ref _isLocalChangesView, value) == false)
                {
                    return;
                }
                _localChangesStatusViewVersion++;
                _visibleLocalChangesErrorText = string.Empty;
                NotifySidebarStatusChanged();
            }
        }

        public bool IsStashView
        {
            get { return _isStashView; }
            private set
            {
                if (SetProperty(ref _isStashView, value) == false)
                {
                    return;
                }
                _stashStatusViewVersion++;
                _visibleStashErrorText = string.Empty;
                _visibleStashStatusText = string.Empty;
                NotifySidebarStatusChanged();
            }
        }

        public bool IsGitSettingsView
        {
            get { return _isGitSettingsView; }
            private set
            {
                if (SetProperty(ref _isGitSettingsView, value) == false)
                {
                    return;
                }
                _gitSettingsStatusViewVersion++;
                _visibleGitSettingsStatusMessage = string.Empty;
                OnPropertyChanged(nameof(IsRepositoryStartView));
                NotifySidebarStatusChanged();
            }
        }

        public string RepositoryName
        {
            get
            {
                return _repositoryName;
            }
            private set
            {
                SetProperty(ref _repositoryName, value);
            }
        }

        public string RepositoryMeta
        {
            get
            {
                return _repositoryMeta;
            }
            private set
            {
                SetProperty(ref _repositoryMeta, value);
            }
        }

        // The texts are read in the current language, so a language change also translates a message that is already shown.
        public string StatusMessage
        {
            get
            {
                if (_statusText == null)
                {
                    return string.Empty;
                }
                return _statusText.GetText(_stringHelper);
            }
        }

        public string MainStatusMessage
        {
            get
            {
                if (_mainStatusText == null)
                {
                    return string.Empty;
                }
                return _mainStatusText.GetText(_stringHelper);
            }
        }

        // The errors are the ones that the message already tells.
        private void SetStatusMessage(LocalizedText message, bool showInMainWindow, params LocalizedText[] errors)
        {
            string previousMessage = StatusMessage;
            string previousMainMessage = MainStatusMessage;
            _statusText = message;
            _mainStatusText = null;
            _mainStatusSource = null;
            _mainStatusErrors = errors;
            _actionResult = null;
            _actionNeedsRefresh = false;
            if (showInMainWindow == true)
            {
                _mainStatusText = message;
                if (string.IsNullOrWhiteSpace(MainStatusMessage) == false)
                {
                    _mainStatusSource = new object();
                }
            }
            if (StatusMessage != previousMessage)
            {
                OnPropertyChanged(nameof(StatusMessage));
            }
            if (MainStatusMessage != previousMainMessage)
            {
                OnPropertyChanged(nameof(MainStatusMessage));
                NotifySidebarStatusChanged();
            }
        }

        // The result of a finished action stays until the next Git operation starts or another message replaces it.
        // It needs no answer from the user, so it does not keep a closing window open.
        private void ReportActionResult(LocalizedText result)
        {
            SetStatusMessage(result, true);
            _mainStatusSource = null;
            _actionResult = result;
            _actionVersion++;
        }

        // The action finished but the screen could not be read again, so the message asks for a refresh.
        private void ReportActionRefreshFailure(LocalizedText actionResult, LocalizedText message)
        {
            SetStatusMessage(message, true, message);
            _actionResult = actionResult;
            _actionNeedsRefresh = true;
            _actionVersion++;
        }

        // The errors of one refresh share a list, so that a later error does not hide an earlier one.
        private void ReportReadFailure(Exception exception, List<LocalizedText> refreshErrors = null)
        {
            List<LocalizedText> errors = refreshErrors ?? new();
            errors.Add(new LocalizedText(exception));
            ReportReadErrors(errors);
        }

        // A failed read adds its error to a finished action's result instead of replacing it.
        private void ReportReadErrors(List<LocalizedText> errors)
        {
            LocalizedText actionResult = _actionResult;
            // The errors come first because the user has to act on them.
            SetStatusMessage(LocalizedText.Lines([.. errors, actionResult]), true, errors.ToArray());
            if (actionResult == null)
            {
                return;
            }
            _actionResult = actionResult;
            _actionNeedsRefresh = true;
        }

        // A finished refresh puts its new errors in place of the old ones, next to the last action's result.
        private async Task CompleteRefreshAsync(GitRepository repository, Task areaLoads,
            IReadOnlyList<WorkMessage> previousMessages, List<LocalizedText> errors)
        {
            object source = _mainStatusSource;
            int actionVersion = _actionVersion;
            await areaLoads;
            if (ReferenceEquals(_refreshingRepository, repository) == true)
            {
                _refreshingRepository = null;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (_actionVersion != actionVersion)
            {
                return;
            }
            int reportedCount = errors.Count;
            foreach (WorkMessage message in GetWorkMessages())
            {
                if (previousMessages.Any(item => ReferenceEquals(item.Source, message.Source)) == true)
                {
                    continue;
                }
                string text = message.Text.GetText(_stringHelper);
                if (errors.Any(item => item.GetText(_stringHelper) == text) == true)
                {
                    continue;
                }
                if (message.Source is LocalizedText error)
                {
                    errors.Add(error);
                }
            }
            if (errors.Count == 0)
            {
                if (ReferenceEquals(_mainStatusSource, source) == true)
                {
                    ClearReadErrors();
                }
                return;
            }
            if (_actionResult != null)
            {
                if (errors.Count > reportedCount)
                {
                    ReportReadErrors(errors);
                }
                return;
            }
            if (errors.All(error => IsShownInSidebar(error.GetText(_stringHelper))) == true)
            {
                return;
            }
            if (_mainStatusSource != null)
            {
                if (_mainStatusErrors.Length == 0)
                {
                    // Another message came during the refresh.
                    return;
                }
            }
            ReportReadErrors(errors);
        }

        private bool KeepsStatusMessage(GitRepository repository)
        {
            if (_actionResult != null)
            {
                return true;
            }
            if (ReferenceEquals(_refreshingRepository, repository) == false)
            {
                return false;
            }
            if (_mainStatusErrors.Length > 0)
            {
                // The refresh decides about the shown read errors when all its reads have ended.
                return true;
            }
            // A message that came during the refresh, such as a failed action, is not replaced by the refresh.
            return ReferenceEquals(_mainStatusSource, _refreshStatusSource) == false;
        }

        private void ClearReadErrors()
        {
            if (_actionNeedsRefresh == true)
            {
                ReportActionResult(_actionResult);
                return;
            }
            if (_mainStatusErrors.Length > 0)
            {
                SetStatusMessage(null, false);
            }
        }

        private void ClearActionResultForNextOperation(string operationName)
        {
            if (_actionResult == null)
            {
                return;
            }
            if (operationName.Length == 0)
            {
                return;
            }
            if (operationName == _runningGitOperationName)
            {
                return;
            }
            // The automatic check runs on a timer, not because the user moved on.
            if (operationName == _autoFetchPresenter.QueuedOperationName)
            {
                return;
            }
            SetStatusMessage(null, false);
        }

        public bool IsRepositoryStartView
        {
            get { return HasRepository == false && IsGitSettingsView == false; }
        }

        public bool HasRepository
        {
            get
            {
                return _hasRepository;
            }
            private set
            {
                if (SetProperty(ref _hasRepository, value) == true)
                {
                    OnPropertyChanged(nameof(IsRepositoryStartView));
                    NotifyCommandStates();
                }
            }
        }

        public bool IsLocalChangesLoading
        {
            get { return _isLocalChangesLoading; }
            internal set
            {
                if (SetProperty(ref _isLocalChangesLoading, value))
                {
                    NotifySidebarStatusChanged();
                    NotifyRebaseState();
                }
            }
        }

        public bool IsReferencesLoading
        {
            get { return _isReferencesLoading; }
            private set
            {
                if (SetProperty(ref _isReferencesLoading, value) == true)
                {
                    NotifySidebarStatusChanged();
                }
            }
        }

        public bool IsRemoteLoading
        {
            get { return _isRemoteLoading; }
            private set
            {
                if (SetProperty(ref _isRemoteLoading, value) == true)
                {
                    NotifySidebarStatusChanged();
                }
            }
        }

        public bool IsBusy
        {
            get
            {
                return _isBusy;
            }
            private set
            {
                if (SetProperty(ref _isBusy, value) == true)
                {
                    OnPropertyChanged(nameof(IsMainProgress));
                    NotifySidebarStatusChanged();
                    NotifyCommandStates();
                }
            }
        }

        internal void BeginCloseWait()
        {
            _closeWaitMessages = GetWorkMessages();
            _isCloseWaiting = true;
            NotifySidebarStatusChanged();
        }

        // Returns true when the finished work left a message that was not there when the wait began.
        internal bool EndCloseWait()
        {
            IReadOnlyList<WorkMessage> previous = _closeWaitMessages;
            _closeWaitMessages = Array.Empty<WorkMessage>();
            _isCloseWaiting = false;
            bool hasNewMessage = false;
            List<LocalizedText> hiddenMessages = new();
            List<LocalizedText> errors = new(_mainStatusErrors);
            foreach (WorkMessage message in GetWorkMessages())
            {
                if (previous.Any(item => ReferenceEquals(item.Source, message.Source)) == true)
                {
                    continue;
                }
                hasNewMessage = true;
                string text = message.Text.GetText(_stringHelper);
                if (IsShownInSidebar(text) == true)
                {
                    continue;
                }
                if (string.IsNullOrWhiteSpace(text) == true)
                {
                    continue;
                }
                hiddenMessages.Add(message.Text);
                if (message.Source is LocalizedText error)
                {
                    errors.Add(error);
                }
            }
            if (hiddenMessages.Count > 0)
            {
                // The message can belong to a screen that is not open.
                SetStatusMessage(LocalizedText.Lines([_mainStatusText, .. hiddenMessages]), true, errors.ToArray());
            }
            NotifySidebarStatusChanged();
            return hasNewMessage;
        }

        private List<WorkMessage> GetWorkMessages()
        {
            List<WorkMessage> messages = new();
            if (_mainStatusSource != null)
            {
                messages.Add(new WorkMessage(_mainStatusSource, _mainStatusText));
            }
            LocalChanges.AddWorkMessages(messages);
            LocalChanges.Stashes.AddWorkMessages(messages);
            History.AddWorkMessages(messages);
            References.AddWorkMessages(messages);
            RemoteOperations.AddWorkMessages(messages);
            GitSettings.AddWorkMessages(messages);
            Conflicts.AddWorkMessages(messages);
            return messages;
        }

        // The target changed, or other work started, while the user was confirming the action.
        internal void ReportActionNotStarted(string actionKey)
        {
            LocalizedText notice = new("MainActionTargetChanged", new LocalizedText(actionKey));
            SetStatusMessage(notice, true);
            // Closing the confirmation window refreshes the screen. The notice stays until the next Git operation.
            _actionResult = notice;
        }

        internal void KeepProblem(LocalizedText problem)
        {
            if (_keptProblem != null)
            {
                if (_keptProblem.GetText(_stringHelper) == problem.GetText(_stringHelper))
                {
                    return;
                }
                problem = LocalizedText.Lines(_keptProblem, problem);
            }
            _keptProblem = problem;
            NotifySidebarStatusChanged();
        }

        public void RegisterClonedRepository(string path)
        {
            RepositoryList.AddRecent(path);
            try
            {
                RepositoryList.Save();
            }
            catch (IOException exception)
            {
                SetStatusMessage(new LocalizedText("RepositoryListSaveFailed", new LocalizedText(exception)), true);
            }
            catch (UnauthorizedAccessException exception)
            {
                SetStatusMessage(new LocalizedText("RepositoryListSaveFailed", new LocalizedText(exception)), true);
            }
        }

        public async Task OpenClonedRepositoryAsync(string path)
        {
            int request = _repositoryRequestVersion + 1;
            await OpenRepositoryAsync(path);
            if (_repositoryRequestVersion != request)
            {
                return;
            }
            if (_repository != null)
            {
                if (_pathComparer.Equals(_repository.RootPath, path))
                {
                    return;
                }
            }
            SetStatusMessage(new LocalizedText("CloneOpenFailed", _statusText), true);
        }

        public async Task OpenRepositoryAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path) == true)
            {
                SetStatusMessage(new LocalizedText("MainSelectRepositoryPath"), true);
                return;
            }
            string requestedPath;
            try
            {
                requestedPath = Path.GetFullPath(path);
            }
            catch (ArgumentException)
            {
                SetStatusMessage(new LocalizedText("MainInvalidRepositoryPath", path), true);
                return;
            }
            catch (NotSupportedException)
            {
                SetStatusMessage(new LocalizedText("MainInvalidRepositoryPath", path), true);
                return;
            }
            catch (PathTooLongException)
            {
                SetStatusMessage(new LocalizedText("MainInvalidRepositoryPath", path), true);
                return;
            }

            int request = ++_repositoryRequestVersion;
            _repositoryOpenCancellation?.Cancel();
            CancellationTokenSource cancellation = new();
            _repositoryOpenCancellation = cancellation;
            _repository = null;
            _autoFetchPresenter.ContextChanged();
            ClearGitOperationQueueState();
            Conflicts.BindRepository(null);
            IsRebaseInProgress = false;
            ClearRevertState();
            HasRepository = false;
            IsLocalChangesLoading = false;
            IsReferencesLoading = false;
            IsRemoteLoading = false;
            RepositoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(requestedPath));
            if (string.IsNullOrWhiteSpace(RepositoryName) == true)
            {
                RepositoryName = requestedPath;
            }
            RepositoryMeta = requestedPath;
            SetStatusMessage(LocalizedText.Lines($"{_stringHelper.GetString("OpenGitRepository")}… {requestedPath}"), true);
            RepositoryList.SetActive(requestedPath);
            IsHistoryView = false;
            IsLocalChangesView = true;
            IsStashView = false;
            IsGitSettingsView = false;
            History.Clear();
            LocalChanges.Clear();
            await GitSettings.SetRepositoryAsync(null);
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (_repository != null)
            {
                return;
            }
            References.BindRepository(null);
            RemoteOperations.BindRepository(null);
            IsBusy = true;

            GitRepository opened;
            try
            {
                opened = await _repositoryService.OpenAsync(requestedPath, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                if (request == _repositoryRequestVersion)
                {
                    RepositoryList.SetActive(null);
                    SetStatusMessage(new LocalizedText(exception), true);
                }
                return;
            }
            finally
            {
                if (ReferenceEquals(_repositoryOpenCancellation, cancellation) == true)
                {
                    _repositoryOpenCancellation = null;
                }
                cancellation.Dispose();
                if (request == _repositoryRequestVersion)
                {
                    IsBusy = false;
                }
            }

            if (request != _repositoryRequestVersion)
            {
                return;
            }

            _repository = opened;
            ApplyGitOperationQueueState(_operationQueue.GetState(opened.RootPath));
            Conflicts.BindRepository(opened);
            HasRepository = true;
            RepositoryName = opened.DisplayName;
            RepositoryMeta = FormatRepositoryMeta(opened);
            SetStatusMessage(LocalizedText.Lines(opened.RootPath), false);
            RepositoryList.RememberOpened(opened.RootPath);
            _ = StartRepositoryAreaLoads(opened, request, false, new List<LocalizedText>());
            _autoFetchPresenter.ContextChanged();
            try
            {
                RepositoryList.Save();
            }
            catch (IOException exception)
            {
                SetStatusMessage(new LocalizedText("RepositoryListSaveFailed", new LocalizedText(exception)), true);
            }
            catch (UnauthorizedAccessException exception)
            {
                SetStatusMessage(new LocalizedText("RepositoryListSaveFailed", new LocalizedText(exception)), true);
            }
        }

        private Task StartRepositoryAreaLoads(GitRepository repository, int request, bool loadHistory, List<LocalizedText> errors)
        {
            if (request != _repositoryRequestVersion)
            {
                return Task.CompletedTask;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return Task.CompletedTask;
            }
            References.BindRepository(repository);
            RemoteOperations.BindRepository(repository);
            IsLocalChangesLoading = true;
            IsReferencesLoading = true;
            IsRemoteLoading = true;
            List<Task> loads = new();
            loads.Add(ObserveRepositoryAreaAsync(() => RefreshLocalChangesAndConflictsAsync(repository, request), request, () => IsLocalChangesLoading = false, errors));
            loads.Add(ObserveRepositoryAreaAsync(() => RefreshRebaseStateAsync(repository, request), request, null, errors));
            loads.Add(ObserveRepositoryAreaAsync(() => RefreshRevertStateAsync(repository, request), request, null, errors));
            loads.Add(ObserveRepositoryAreaAsync(References.RefreshAsync, request, () => IsReferencesLoading = false, errors));
            loads.Add(ObserveRepositoryAreaAsync(RemoteOperations.RefreshAsync, request, () => IsRemoteLoading = false, errors));
            loads.Add(ObserveRepositoryAreaAsync(() => LocalChanges.LoadStashListAsync(repository), request, null, errors));
            if (IsGitSettingsView == true)
            {
                loads.Add(ObserveRepositoryAreaAsync(() => GitSettings.RefreshRepositoryAsync(repository), request, null, errors));
            }
            if (loadHistory == true)
            {
                loads.Add(ObserveRepositoryAreaAsync(() => LoadHistoryAsync(repository, request), request, null, errors));
            }
            return Task.WhenAll(loads);
        }

        internal async Task ObserveRepositoryAreaAsync(Func<Task> load, int request, Action completed, List<LocalizedText> refreshErrors = null)
        {
            GitRepository repository = _repository;
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            try
            {
                await load();
            }
            catch (Exception exception)
            {
                if (request != _repositoryRequestVersion)
                {
                    return;
                }
                if (ReferenceEquals(_repository, repository) == false)
                {
                    return;
                }
                ReportReadFailure(exception, refreshErrors);
            }
            finally
            {
                // An action can replace the repository object meanwhile, and the ended read must still stop being shown as loading.
                if (request == _repositoryRequestVersion)
                {
                    completed?.Invoke();
                }
            }
        }

        internal async Task RefreshLocalChangesAndConflictsAsync(GitRepository repository, int request, bool propagateReadError = false)
        {
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            await LocalChanges.LoadWorktreeAsync(repository, propagateReadError);
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (propagateReadError)
            {
                IReadOnlyList<string> paths = LocalChanges.ConflictFiles.Select(file => file.Path).ToArray();
                await ApplyConflictPathsAsync(repository, paths);
                return;
            }
            await RefreshConflictsFromLocalChangesAsync(repository);
        }

        internal bool IsCurrentRepositoryRequest(GitRepository repository, int request)
        {
            if (request != _repositoryRequestVersion)
            {
                return false;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return false;
            }
            return true;
        }

        // A refresh replaces the repository object, so a finished command asks only whether the same repository is still open.
        internal bool IsCurrentRootRequest(string repositoryRoot, int request)
        {
            if (request != _repositoryRequestVersion)
            {
                return false;
            }
            return IsCurrentRoot(repositoryRoot);
        }

        // True after a refresh of the same repository too.
        internal bool IsCurrentRoot(string repositoryRoot)
        {
            if (_repository == null)
            {
                return false;
            }
            return _pathComparer.Equals(_repository.RootPath, repositoryRoot);
        }

        internal async Task RefreshRebaseStateAsync(GitRepository repository, int request)
        {
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            bool isRebaseInProgress = await _repositoryService.IsRebaseInProgressAsync(repository);
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            IsRebaseInProgress = isRebaseInProgress;
        }

        public void RemoveRepository(RepositoryItem item)
        {
            if (IsBusy == true)
            {
                // The status is replaced when the reading ends, so the reason stays until the user closes it.
                KeepProblem(new LocalizedText("RepositoryRemoveBusy", item.Name));
                return;
            }

            if (RepositoryList.Remove(item) == false)
            {
                return;
            }

            if (_pathComparer.Equals(_repository?.RootPath, item.RootPath))
            {
                _repositoryRequestVersion++;
                _repositoryOpenCancellation?.Cancel();
                _repository = null;
                ClearGitOperationQueueState();
                Conflicts.BindRepository(null);
                IsRebaseInProgress = false;
                ClearRevertState();
                HasRepository = false;
                IsLocalChangesLoading = false;
                IsReferencesLoading = false;
                IsRemoteLoading = false;
                RepositoryName = _stringHelper.GetString("OpenRepositoryPrompt");
                RepositoryMeta = _stringHelper.GetString("RepositorySidebarHint");
                History.Clear();
                LocalChanges.Clear();
                _ = GitSettings.SetRepositoryAsync(null);
                References.BindRepository(null);
                RemoteOperations.BindRepository(null);
                IsHistoryView = false;
                IsLocalChangesView = true;
                IsStashView = false;
                IsGitSettingsView = false;
                SetStatusMessage(new LocalizedText("RepositoryRemoved"), false);
            }

            try
            {
                RepositoryList.Save();
            }
            catch (IOException exception)
            {
                SetStatusMessage(new LocalizedText(exception), true);
            }
            catch (UnauthorizedAccessException exception)
            {
                SetStatusMessage(new LocalizedText(exception), true);
            }
        }

        public async Task RefreshAsync()
        {
            if (CanRefresh() == false)
            {
                return;
            }

            GitRepository previousRepository = _repository;
            int request = _repositoryRequestVersion;
            _refreshStatusSource = _mainStatusSource;
            CancellationTokenSource cancellation = new();
            _repositoryOpenCancellation = cancellation;
            IsBusy = true;
            GitRepository repository;
            try
            {
                repository = await _repositoryService.OpenAsync(previousRepository.RootPath, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                if (request == _repositoryRequestVersion)
                {
                    ReportReadFailure(exception);
                }
                return;
            }
            finally
            {
                if (ReferenceEquals(_repositoryOpenCancellation, cancellation) == true)
                {
                    _repositoryOpenCancellation = null;
                }
                cancellation.Dispose();
                if (request == _repositoryRequestVersion)
                {
                    IsBusy = false;
                }
            }

            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return;
            }
            if (ReferenceEquals(_repository, previousRepository) == false)
            {
                // A command finished meanwhile. Its repository is newer than the one read here.
                repository = _repository;
            }

            _repository = repository;
            Conflicts.BindRepository(repository);
            RepositoryMeta = FormatRepositoryMeta(repository);
            bool loadHistory = IsHistoryView;
            if (History.HasFailedRead == true)
            {
                // The failed read is repeated even while another screen is open.
                loadHistory = true;
            }
            List<WorkMessage> previousMessages = GetWorkMessages();
            List<LocalizedText> errors = new();
            _refreshingRepository = repository;
            Task areaLoads = StartRepositoryAreaLoads(repository, request, loadHistory, errors);
            _ = CompleteRefreshAsync(repository, areaLoads, previousMessages, errors);
        }

        private void OnReferenceRefreshRequired(string repositoryRoot)
        {
            if (string.IsNullOrWhiteSpace(repositoryRoot))
            {
                return;
            }
            _historyReferenceVersions[repositoryRoot] = ++_historyReferenceChangeVersion;
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }
            if (_pathComparer.Equals(repository.RootPath, repositoryRoot) == false)
            {
                return;
            }
            int request = _repositoryRequestVersion;
            // Revert can remain pending even when the mutation's repository read failed.
            // This reads its state only; it never adopts the original object or binds children.
            _ = ObserveRepositoryAreaAsync(() => RefreshRevertStateAsync(repository, request, true), request, null);
            GitRepository referenceRepository = References.CurrentRepository;
            if (referenceRepository == null)
            {
                return;
            }
            if (_pathComparer.Equals(referenceRepository.RootPath, repositoryRoot) == false)
            {
                return;
            }
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (ReferenceEquals(References.CurrentRepository, referenceRepository) == false)
            {
                return;
            }
            _ = ObserveRepositoryAreaAsync(References.RefreshAsync, request, null);
        }

        private async void OnHistoryRepositoryChanged(GitRepository updated)
        {
            await ApplyActionRepositoryAsync(updated, true, true, false);
        }

        private async void OnHistoryFileRestored(string repositoryRoot, string path)
        {
            if (_repository == null)
            {
                return;
            }
            if (_pathComparer.Equals(_repository.RootPath, repositoryRoot) == false)
            {
                return;
            }
            int request = _repositoryRequestVersion;
            try
            {
                await LocalChanges.LoadWorktreeAsync(_repository);
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                await RefreshConflictsFromLocalChangesAsync(_repository);
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                ReportActionResult(new LocalizedText("MainWorkingFileRestored", path));
            }
            catch (Exception exception)
            {
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                SetStatusMessage(new LocalizedText(exception), true);
            }
        }

        private async void OnReferenceRepositoryChanged(GitRepository updated)
        {
            await ApplyActionRepositoryAsync(updated, false, true, true);
        }

        private void OnRemoteOperationCompleted(GitRepository updated)
        {
            if (_repository == null)
            {
                return;
            }
            if (_pathComparer.Equals(_repository.RootPath, updated.RootPath) == false)
            {
                return;
            }

            _repository = updated;
            Conflicts.BindRepository(updated);
            RepositoryMeta = FormatRepositoryMeta(updated);
        }

        public Task HandleRemoteOperationFinishedAsync(GitRepository updated, RemoteOperationStateSnapshot snapshot,
            bool worktreeMayChange, int repositoryRequestVersion)
        {
            return _remoteCompletionPresenter.CompleteAsync(updated, snapshot, worktreeMayChange, repositoryRequestVersion);
        }

        internal bool TryAdoptRepository(GitRepository updated, int repositoryRequestVersion)
        {
            if (IsCurrentRootRequest(updated.RootPath, repositoryRequestVersion) == false)
            {
                return false;
            }

            _repository = updated;
            Conflicts.BindRepository(updated);
            RepositoryMeta = FormatRepositoryMeta(updated);
            return true;
        }

        internal void ReportRemoteCompletionFailure(Exception exception, GitRepository repository, int request)
        {
            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return;
            }
            SetStatusMessage(new LocalizedText(exception), true);
        }

        private async Task ApplyActionRepositoryAsync(GitRepository updated, bool refreshReferences, bool refreshRemote, bool refreshHistory)
        {
            if (_repository == null)
            {
                return;
            }
            if (_pathComparer.Equals(_repository.RootPath, updated.RootPath) == false)
            {
                return;
            }

            _repository = updated;
            Conflicts.BindRepository(updated);
            RepositoryMeta = FormatRepositoryMeta(updated);
            int request = _repositoryRequestVersion;
            _ = ObserveRepositoryAreaAsync(() => RefreshRebaseStateAsync(updated, request), request, null);
            _ = ObserveRepositoryAreaAsync(() => RefreshRevertStateAsync(updated, request), request, null);
            if (refreshReferences == true)
            {
                _ = ObserveRepositoryAreaAsync(() => References.SetRepositoryAsync(updated), request, null);
            }
            if (refreshRemote == true)
            {
                _ = ObserveRepositoryAreaAsync(() => RemoteOperations.SetRepositoryAsync(updated), request, null);
            }
            if (refreshHistory == true)
            {
                _historyReferenceVersions[updated.RootPath] = ++_historyReferenceChangeVersion;
                if (IsHistoryView == true)
                {
                    _ = ObserveRepositoryAreaAsync(() => LoadHistoryAsync(updated, request), request, null);
                }
            }
            try
            {
                await RefreshLocalChangesAndConflictsAsync(updated, request);
            }
            catch (Exception exception)
            {
                if (request != _repositoryRequestVersion)
                {
                    return;
                }
                if (ReferenceEquals(_repository, updated) == false)
                {
                    return;
                }
                ReportReadFailure(exception);
            }
        }

        internal void MarkHistoryReferencesDirty(GitRepository repository)
        {
            _historyReferenceVersions[repository.RootPath] = ++_historyReferenceChangeVersion;
        }

        internal async Task LoadHistoryAsync(GitRepository repository, int request)
        {
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            _historyReferenceVersions.TryGetValue(repository.RootPath, out int referenceVersion);
            await History.LoadAsync(repository);
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (ReferenceEquals(History.CurrentRepository, repository) == false)
            {
                return;
            }
            if (History.IsLoading == true)
            {
                return;
            }
            if (History.ErrorText.Length > 0)
            {
                return;
            }
            if (_historyReferenceVersions.TryGetValue(repository.RootPath, out int currentVersion) == false)
            {
                return;
            }
            if (currentVersion != referenceVersion)
            {
                return;
            }
            _historyReferenceVersions.Remove(repository.RootPath);
        }

        private async void OnTagCommitSelected(string commitHash)
        {
            if (_repository == null)
            {
                return;
            }
            string repositoryRoot = _repository.RootPath;
            int request = _repositoryRequestVersion;
            int tagRequest = ++_tagCommitSelectionRequestVersion;
            IsHistoryView = true;
            IsLocalChangesView = false;
            IsStashView = false;
            IsGitSettingsView = false;
            GitRepository selected = null;
            while (ReferenceEquals(_repository, selected) == false)
            {
                // A refresh reloads the list and ends the selection, so the clicked tag is selected again.
                selected = _repository;
                await SelectTagCommitAsync(selected, commitHash, request, tagRequest);
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                if (tagRequest != _tagCommitSelectionRequestVersion)
                {
                    return;
                }
                if (IsHistoryView == false)
                {
                    return;
                }
            }
        }

        private async Task SelectTagCommitAsync(GitRepository repository, string commitHash, int request, int tagRequest)
        {
            bool hasDirtyReferences = _historyReferenceVersions.TryGetValue(repository.RootPath, out int referenceVersion);
            try
            {
                HistoryCommitSelectionResult result = await History.SelectCommitAsync(repository, commitHash, GitHistoryScope.All, hasDirtyReferences);
                if (IsCurrentTagCommitSelection(repository, request, tagRequest) == false)
                {
                    return;
                }
                if (_pathComparer.Equals(result.RepositoryRoot, repository.RootPath) == false)
                {
                    return;
                }
                if (result.CommitHash != commitHash)
                {
                    return;
                }
                if (result.Scope != GitHistoryScope.All)
                {
                    return;
                }
                if (result.Outcome == HistoryCommitSelectionOutcome.Superseded)
                {
                    return;
                }
                switch (result.Outcome)
                {
                    case HistoryCommitSelectionOutcome.Found:
                    case HistoryCommitSelectionOutcome.NotFoundInScope:
                        CompleteTagHistoryReferenceRefresh(repository, referenceVersion, hasDirtyReferences);
                        break;
                }
                History.ReportCommitSelectionResult(result);
            }
            catch (Exception exception)
            {
                if (IsCurrentTagCommitSelection(repository, request, tagRequest) == false)
                {
                    return;
                }
                SetStatusMessage(new LocalizedText(exception), true);
            }
        }

        private bool IsCurrentTagCommitSelection(GitRepository repository, int request, int tagRequest)
        {
            if (ReferenceEquals(_repository, repository) == false)
            {
                return false;
            }
            if (request != _repositoryRequestVersion)
            {
                return false;
            }
            if (tagRequest != _tagCommitSelectionRequestVersion)
            {
                return false;
            }
            if (IsHistoryView == false)
            {
                return false;
            }
            return true;
        }

        private void CompleteTagHistoryReferenceRefresh(GitRepository repository, int referenceVersion, bool hasDirtyReferences)
        {
            if (hasDirtyReferences == false)
            {
                return;
            }
            if (ReferenceEquals(History.CurrentRepository, repository) == false)
            {
                return;
            }
            if (History.SelectedScope != GitHistoryScope.All)
            {
                return;
            }
            if (History.IsLoading == true)
            {
                return;
            }
            if (History.HistoryQueryError != null)
            {
                return;
            }
            if (_historyReferenceVersions.TryGetValue(repository.RootPath, out int currentVersion) == false)
            {
                return;
            }
            if (currentVersion != referenceVersion)
            {
                return;
            }
            _historyReferenceVersions.Remove(repository.RootPath);
        }

        private async void OnStashesRequested()
        {
            await ShowStashesAsync(null);
        }

        private async void OnStashSelected(GitStashEntry entry)
        {
            await ShowStashesAsync(entry);
        }

        private async Task ShowStashesAsync(GitStashEntry entry)
        {
            if (_repository == null)
            {
                return;
            }
            IsHistoryView = false;
            IsLocalChangesView = false;
            IsStashView = true;
            IsGitSettingsView = false;
            string repositoryRoot = _repository.RootPath;
            int request = _repositoryRequestVersion;
            if (entry != null)
            {
                // Selected before the read, so an entry that the user chooses during the read is the later choice and stays.
                LocalChanges.Stashes.SelectedStash = entry;
            }
            try
            {
                GitRepository loaded = null;
                while (ReferenceEquals(_repository, loaded) == false)
                {
                    // A refresh can take over the read, so the list is read again.
                    loaded = _repository;
                    await LocalChanges.LoadStashesAsync();
                    if (IsCurrentRootRequest(repositoryRoot, request) == false)
                    {
                        return;
                    }
                }
            }
            catch (Exception exception)
            {
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                SetStatusMessage(new LocalizedText(exception), true);
            }
        }

        // Returns null when nothing is pushed after this commit.
        private Task<GitPushTarget> ReadPushTargetForCommitAsync(GitRepository repository)
        {
            if (_settingsService.PushAfterCommit == false)
            {
                return Task.FromResult<GitPushTarget>(null);
            }
            return RemoteOperations.GetUpstreamPushTargetAsync(repository, _settingsService.DefaultPushIncludesSubmodules);
        }

        private async void OnLocalCommitted(string commitHash, Task<GitPushTarget> pushTargetRead)
        {
            if (_repository == null)
            {
                return;
            }
            string repositoryRoot = _repository.RootPath;
            int request = _repositoryRequestVersion;
            _historyReferenceVersions[repositoryRoot] = ++_historyReferenceChangeVersion;
            LocalizedText completionMessage;
            if (string.IsNullOrWhiteSpace(commitHash))
            {
                completionMessage = new LocalizedText("LocalCommittedWithoutHash");
            }
            else
            {
                completionMessage = new LocalizedText("MainCommitCompleted", commitHash);
            }
            SetStatusMessage(completionMessage, false);
            bool pushAfterCommit = _settingsService.PushAfterCommit;
            GitPushTarget pushTarget;
            try
            {
                GitRepository updated = await _repositoryService.OpenAsync(repositoryRoot);
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                _repository = updated;
                Conflicts.BindRepository(updated);
                RepositoryMeta = FormatRepositoryMeta(updated);
                _ = ObserveRepositoryAreaAsync(() => References.SetRepositoryAsync(updated), request, null);
                Task remoteStateLoad = ObserveRepositoryAreaAsync(() => RemoteOperations.SetRepositoryAsync(updated), request, null);
                _ = ObserveRepositoryAreaAsync(() => RefreshRevertStateAsync(updated, request), request, null);
                if (IsHistoryView == true)
                {
                    _ = ObserveRepositoryAreaAsync(() => LoadHistoryAsync(updated, request), request, null);
                }
                await RefreshConflictsFromLocalChangesAsync(updated);
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                SetStatusMessage(completionMessage, false);
                if (pushAfterCommit == false)
                {
                    return;
                }
                pushTarget = await pushTargetRead;
                await remoteStateLoad;
                while (RemoteOperations.IsLoading == true)
                {
                    // A refresh took over the read that this push needs.
                    if (RemoteOperations.IsBusy == true)
                    {
                        break;
                    }
                    await RemoteOperations.RefreshAsync();
                }
            }
            catch (Exception exception)
            {
                if (IsCurrentRootRequest(repositoryRoot, request) == false)
                {
                    return;
                }
                if (pushAfterCommit == true)
                {
                    completionMessage = new LocalizedText("PushAfterCommitNotStarted");
                }
                ReportActionRefreshFailure(completionMessage, LocalizedText.Lines(completionMessage, new LocalizedText(exception)));
                return;
            }
            await PushAfterCommitAsync(repositoryRoot, request, commitHash, pushTarget);
        }

        private async Task PushAfterCommitAsync(string repositoryRoot, int request, string commitHash, GitPushTarget pushTarget)
        {
            if (IsCurrentRootRequest(repositoryRoot, request) == false)
            {
                return;
            }
            GitRemoteState state = RemoteOperations.RemoteState;
            if (state == null)
            {
                SetStatusMessage(new LocalizedText("PushAfterCommitNotStarted"), true);
                return;
            }
            if (state.Remotes.Count == 0)
            {
                return;
            }
            // Only the branch whose tip is this commit may be pushed.
            if (state.HeadHash != commitHash)
            {
                SetStatusMessage(new LocalizedText("PushAfterCommitNotStarted"), true);
                return;
            }
            if (state.IsDetached == true)
            {
                SetStatusMessage(new LocalizedText("PushAfterCommitNotStarted"), true);
                return;
            }
            if (state.HasUpstream == false)
            {
                SetStatusMessage(new LocalizedText("PushAfterCommitNoUpstream"), true);
                return;
            }
            if (pushTarget == null)
            {
                // The upstream or this setting was added after the user asked for the commit.
                SetStatusMessage(new LocalizedText("PushAfterCommitNotStarted"), true);
                return;
            }
            if (state.UpstreamRemote != pushTarget.RemoteName || state.UpstreamBranch != pushTarget.BranchName)
            {
                SetStatusMessage(LocalizedText.Lines(new LocalizedText("PushAfterCommitNotStarted"), new LocalizedText("RemotePushUpstreamChanged")), true);
                return;
            }

            bool started = false;
            try
            {
                if (PushAfterCommitRequestedAsync != null)
                {
                    started = await PushAfterCommitRequestedAsync(RemoteOperations.CurrentRepository, request, commitHash, pushTarget);
                }
            }
            catch (Exception exception)
            {
                if (request != _repositoryRequestVersion)
                {
                    return;
                }
                SetStatusMessage(new LocalizedText(exception), true);
                return;
            }
            if (started == true)
            {
                return;
            }
            if (IsCurrentRootRequest(repositoryRoot, request) == false)
            {
                return;
            }
            SetStatusMessage(new LocalizedText("PushAfterCommitNotStarted"), true);
        }

        private async void OnLocalResolveRequested(string path)
        {
            if (_repository == null)
            {
                return;
            }
            string repositoryRoot = _repository.RootPath;
            try
            {
                await RefreshCoreAsync();
                if (IsCurrentRoot(repositoryRoot) == false)
                {
                    return;
                }
                ConflictFileItem file = Conflicts.ConflictFiles.FirstOrDefault(item => item.RelativePath == path);
                if (file != null)
                {
                    Conflicts.SelectPath(path);
                    ConflictWindowRequested?.Invoke(path);
                }
            }
            catch (Exception exception)
            {
                if (IsCurrentRoot(repositoryRoot) == false)
                {
                    return;
                }
                SetStatusMessage(new LocalizedText(exception), true);
            }
        }

        public async Task<StashMutationResult> CompleteStashSaveAsync(StashMutationResult result)
        {
            if (result == null)
            {
                return result;
            }
            if (result.Kind != StashMutationKind.Save)
            {
                return result;
            }
            if (result.WorktreeMayHaveChanged == false)
            {
                return result;
            }
            if (result.Repository == null)
            {
                return result;
            }
            GitRepository repository = _repository;
            if (repository == null)
            {
                return result;
            }
            if (_pathComparer.Equals(repository.RootPath, result.Repository.RootPath) == false)
            {
                return result;
            }

            int request = _repositoryRequestVersion;
            GitWorktreeStatus status = result.WorktreeStatus;
            string refreshError = string.Empty;
            List<LocalizedText> errors = new(result.Errors);
            try
            {
                if (status == null)
                {
                    status = await LocalChanges.RefreshStashSaveWorktreeAsync(result.Repository);
                    if (IsCurrentRootRequest(repository.RootPath, request) == false)
                    {
                        return result;
                    }
                    if (status == null)
                    {
                        return result;
                    }
                }
                else
                {
                    LocalChanges.ApplyStashWorktreeStatus(result.Repository, status);
                    if (IsCurrentRootRequest(repository.RootPath, request) == false)
                    {
                        return result;
                    }
                }
                IReadOnlyList<string> paths = status.Files
                    .Where(file => file.IsConflict).Select(file => file.Path).ToArray();
                await ApplyConflictPathsAsync(_repository, paths);
            }
            catch (Exception exception)
            {
                refreshError = _errorLocalizer.GetDisplayMessage(exception);
                if (errors.Any(error => error.GetText(_stringHelper) == refreshError) == false)
                {
                    errors.Add(new LocalizedText(exception));
                }
            }
            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return result;
            }

            string errorText = result.GetErrorText(_stringHelper);
            if (string.IsNullOrWhiteSpace(refreshError) == false)
            {
                if (string.IsNullOrWhiteSpace(errorText) == true)
                {
                    errorText = refreshError;
                }
                else if (errorText != refreshError)
                {
                    errorText = string.Concat(errorText, Environment.NewLine, refreshError);
                }
            }
            StashMutationResult completion = new StashMutationResult(result.Repository, result.Kind, result.Succeeded,
                result.WorktreeMayHaveChanged, result.StashesMayHaveChanged, status, errorText, errors);
            if (string.IsNullOrWhiteSpace(completion.ErrorText) == false)
            {
                SetStatusMessage(LocalizedText.Lines(errors.ToArray()), true);
                return completion;
            }
            // The save starts from the local changes, where the stash screen cannot tell its result.
            if (LocalChanges.Stashes.LastResult != null)
            {
                ReportActionResult(LocalChanges.Stashes.LastResult);
            }
            return completion;
        }

        public async Task CompleteStashApplyAsync(StashMutationResult result)
        {
            if (result == null)
            {
                return;
            }
            if (result.Kind != StashMutationKind.Apply)
            {
                return;
            }
            await RefreshStashWorktreeAfterMutationAsync(result);
        }

        public async Task CompleteStashPopAsync(StashMutationResult result)
        {
            if (result == null)
            {
                return;
            }
            if (result.Kind != StashMutationKind.Pop)
            {
                return;
            }
            await RefreshStashWorktreeAfterMutationAsync(result);
        }

        public Task CompleteStashDropAsync(StashMutationResult result)
        {
            return Task.CompletedTask;
        }

        private async Task RefreshStashWorktreeAfterMutationAsync(StashMutationResult result)
        {
            if (result.WorktreeMayHaveChanged == false)
            {
                return;
            }
            if (result.Repository == null)
            {
                return;
            }
            if (_repository == null)
            {
                return;
            }
            if (_pathComparer.Equals(_repository.RootPath, result.Repository.RootPath) == false)
            {
                return;
            }

            int request = _repositoryRequestVersion;
            if (result.WorktreeStatus != null)
            {
                LocalChanges.ApplyStashWorktreeStatus(result.Repository, result.WorktreeStatus);
            }
            else
            {
                await LocalChanges.RefreshStashWorktreeAsync(result.Repository);
            }
            if (IsCurrentRootRequest(result.Repository.RootPath, request) == false)
            {
                return;
            }
            // A failure here belongs to the stash result, so the stash screen shows it.
            await RefreshConflictsFromLocalChangesAsync(_repository);
        }

        private Task ShowHistoryAsync()
        {
            if (_repository == null)
            {
                return Task.CompletedTask;
            }

            IsHistoryView = true;
            IsLocalChangesView = false;
            IsStashView = false;
            IsGitSettingsView = false;
            GitRepository repository = _repository;
            if (ReferenceEquals(History.CurrentRepository, repository) == true)
            {
                if (_historyReferenceVersions.ContainsKey(repository.RootPath) == false)
                {
                    if (History.IsLoading == true)
                    {
                        return Task.CompletedTask;
                    }
                    if (History.ErrorText.Length == 0)
                    {
                        // Another commit's details can clear the text while the list is still unread.
                        if (History.HasFailedRead == false)
                        {
                            return Task.CompletedTask;
                        }
                    }
                }
            }
            int request = _repositoryRequestVersion;
            _ = ObserveRepositoryAreaAsync(() => LoadHistoryAsync(repository, request), request, null);
            return Task.CompletedTask;
        }

        private Task ShowLocalChangesAsync()
        {
            if (_repository == null)
            {
                return Task.CompletedTask;
            }
            IsHistoryView = false;
            IsLocalChangesView = true;
            IsStashView = false;
            IsGitSettingsView = false;
            if (IsLocalChangesLoading == true)
            {
                return Task.CompletedTask;
            }
            if (LocalChanges.HasRepository == true)
            {
                if (LocalChanges.HasError == false)
                {
                    return Task.CompletedTask;
                }
            }
            GitRepository repository = _repository;
            int request = _repositoryRequestVersion;
            IsLocalChangesLoading = true;
            _ = ObserveRepositoryAreaAsync(() => RefreshLocalChangesAndConflictsAsync(repository, request), request, () => IsLocalChangesLoading = false);
            return Task.CompletedTask;
        }

        private async Task ShowGitSettingsAsync()
        {
            if (CanShowGitSettings() == false)
            {
                return;
            }

            IsHistoryView = false;
            IsLocalChangesView = false;
            IsStashView = false;
            IsGitSettingsView = true;
            await GitSettings.SetRepositoryAsync(_repository);
        }

        private async Task RefreshCoreAsync(Func<GitConflictFile> getConflictToPreserve = null)
        {
            if (_repository == null)
            {
                return;
            }
            GitRepository repository = _repository;
            int request = _repositoryRequestVersion;
            await RefreshRevertStateAsync(repository, request);
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            IReadOnlyList<string> paths = await _repositoryService.GetConflictPathsAsync(repository);
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            await ApplyConflictPathsAsync(repository, paths, getConflictToPreserve);
        }

        private async Task RefreshConflictsFromLocalChangesAsync(GitRepository repository, Func<GitConflictFile> getConflictToPreserve = null)
        {
            if (_repository == null)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (LocalChanges.HasError == true)
            {
                await RefreshCoreAsync(getConflictToPreserve);
                return;
            }

            IReadOnlyList<string> paths = LocalChanges.ConflictFiles.Select(file => file.Path).ToArray();
            await ApplyConflictPathsAsync(repository, paths, getConflictToPreserve);
        }

        internal async Task ApplyConflictPathsAsync(GitRepository repository, IReadOnlyList<string> paths, Func<GitConflictFile> getConflictToPreserve = null)
        {
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            int request = _repositoryRequestVersion;
            bool hadConflicts = Conflicts.ConflictFiles.Count > 0;
            bool applied = await Conflicts.ApplyPathsAsync(repository, paths, getConflictToPreserve);
            if (request != _repositoryRequestVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (applied == false)
            {
                return;
            }
            NotifyRebaseState();
            if (Conflicts.ConflictFiles.Count == 0)
            {
                _autoOpenedConflicts.Remove(repository.RootPath);
                if (Conflicts.HasUnsavedConflictEdits)
                {
                    SetStatusMessage(new LocalizedText("ConflictResolvedExternallyWithUnsavedEdits"), true);
                    return;
                }
                if (KeepsStatusMessage(repository) == false)
                {
                    SetStatusMessage(new LocalizedText("NoUnresolvedConflicts"), false);
                }
                if (Conflicts.IsBatchStaging)
                {
                    return;
                }
                if (Conflicts.HasBatchStageIssues)
                {
                    return;
                }
                if (hadConflicts)
                {
                    ConflictResolutionCompleted?.Invoke();
                }
                return;
            }
            string signature = string.Join("\0", paths);
            _autoOpenedConflicts.TryGetValue(repository.RootPath, out string previousSignature);
            if (previousSignature == signature)
            {
                return;
            }
            _autoOpenedConflicts[repository.RootPath] = signature;
            if (Conflicts.SelectedFile != null)
            {
                ConflictWindowRequested?.Invoke(Conflicts.SelectedFile.RelativePath);
            }
        }

        public async Task CompleteConflictStageAsync(GitRepository repository, string stagedPath)
        {
            if (repository == null)
            {
                return;
            }
            int request = _repositoryRequestVersion;
            await RefreshConflictStateAsync(repository);
            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return;
            }
            SetStatusMessage(new LocalizedText("FileStaged", stagedPath), false);
        }

        public async Task RefreshConflictStateAsync(GitRepository repository, Func<GitConflictFile> getConflictToPreserve = null)
        {
            if (repository == null)
            {
                return;
            }
            int request = _repositoryRequestVersion;
            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return;
            }
            await LocalChanges.LoadWorktreeAsync(_repository, propagateReadError: true);
            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return;
            }
            await RefreshRevertStateAsync(_repository, request);
            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return;
            }
            await RefreshRebaseStateAsync(_repository, request);
            if (IsCurrentRootRequest(repository.RootPath, request) == false)
            {
                return;
            }
            await RefreshConflictsFromLocalChangesAsync(_repository, getConflictToPreserve);
        }

        internal bool IsRevertStateLoading
        {
            get { return _isRevertStateLoading; }
            set { _isRevertStateLoading = value; }
        }

        internal void SetRevertState(GitRepository repository, GitRevertState state)
        {
            _revertState = state;
            if (repository != null)
            {
                Conflicts.SetRevertState(repository, state);
            }
        }

        internal void ReportRevertFailure(Exception exception)
        {
            SetStatusMessage(new LocalizedText(exception), true);
        }

        private void ClearRevertState()
        {
            _revertPresenter.ClearState();
        }

        internal void NotifyRevertState()
        {
            OnPropertyChanged(nameof(RevertState));
            OnPropertyChanged(nameof(IsRevertInProgress));
            OnPropertyChanged(nameof(RevertStatusText));
            OnPropertyChanged(nameof(CanContinueRevert));
            OnPropertyChanged(nameof(CanAbortRevert));
        }

        internal Task RefreshRevertStateAsync(GitRepository repository, int request, bool applyConflicts = false)
        {
            return _revertPresenter.RefreshStateAsync(repository, request, applyConflicts);
        }

        public Task ContinueRevertAsync()
        {
            return _revertPresenter.ContinueAsync();
        }

        public Task<GitRevertResult> AbortRevertAsync(GitRepository repository, GitRevertState state,
            int request, string confirmedPath, string confirmedDraft)
        {
            return _revertPresenter.AbortAsync(repository, state, request, confirmedPath, confirmedDraft);
        }

        internal void ReportRevertResult(GitRepository original, GitRevertResult result, int request, string targetHash)
        {
            if (_pathComparer.Equals(result.RepositoryRoot, original.RootPath) == false)
            {
                return;
            }
            if (IsCurrentRootRequest(original.RootPath, request) == false)
            {
                return;
            }
            if (result.Outcome == GitRevertOutcome.Failed)
            {
                if (result.OperationError == null)
                {
                    return;
                }
                SetStatusMessage(new LocalizedText(result.OperationError), true);
                return;
            }
            LocalizedText actionResult;
            switch (result.Outcome)
            {
                case GitRevertOutcome.Completed:
                    string shortHash = targetHash.Substring(0, Math.Min(8, targetHash.Length));
                    actionResult = new LocalizedText("HistoryRevertSucceeded", shortHash);
                    break;
                case GitRevertOutcome.Aborted:
                    actionResult = new LocalizedText("HistoryRevertAborted");
                    break;
                case GitRevertOutcome.Paused:
                    actionResult = new LocalizedText("HistoryRevertPaused");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(result));
            }
            LocalizedText operationError = null;
            if (result.OperationError != null)
            {
                operationError = new LocalizedText(result.OperationError);
            }
            LocalizedText refreshError = null;
            if (result.ReadError != null)
            {
                refreshError = new LocalizedText("CommitRevertRefreshFailed", new LocalizedText(result.ReadError));
            }
            LocalizedText message = LocalizedText.Lines(actionResult, operationError, refreshError);
            if (result.Outcome == GitRevertOutcome.Paused)
            {
                SetStatusMessage(message, true);
                return;
            }
            if (result.OperationError != null)
            {
                SetStatusMessage(message, true);
                return;
            }
            if (result.ReadError != null)
            {
                ReportActionRefreshFailure(actionResult, LocalizedText.Lines(refreshError, actionResult));
                return;
            }
            ReportActionResult(actionResult);
        }

        private async Task ContinueRebaseAsync()
        {
            if (CanContinueRebase() == false)
            {
                return;
            }

            GitRepository requestedRepository = _repository;
            int request = _repositoryRequestVersion;
            try
            {
                await _operationQueue.EnqueueAsync(requestedRepository.RootPath, _stringHelper.GetString("RebaseContinueAction"), async token =>
                {
                    GitCommandResult result = await _repositoryService.ContinueRebaseAsync(requestedRepository, token);
                    LocalizedText failure = null;
                    if (result.ExitCode != 0)
                    {
                        failure = new LocalizedText(new GitException("RebaseContinueFailed", null, result.ExitCode, result.Error.Trim()));
                    }
                    bool rebaseInProgress;
                    IReadOnlyList<string> conflicts;
                    try
                    {
                        GitRepository updated = await _repositoryService.OpenAsync(requestedRepository.RootPath, token);
                        rebaseInProgress = await _repositoryService.IsRebaseInProgressAsync(updated, token);
                        conflicts = await _repositoryService.GetConflictPathsAsync(updated, token);
                        if (IsCurrentRootRequest(requestedRepository.RootPath, request) == true)
                        {
                            await ApplyRebaseResultAsync(updated, rebaseInProgress, conflicts, request);
                        }
                    }
                    catch (Exception exception)
                    {
                        // Git has already run. The result of the command stays visible next to the failed refresh.
                        if (IsCurrentRootRequest(requestedRepository.RootPath, request) == true)
                        {
                            SetStatusMessage(LocalizedText.Lines(failure, new LocalizedText("RebaseContinueRefreshFailed", new LocalizedText(exception))), true);
                        }
                        return;
                    }

                    if (conflicts.Count > 0)
                    {
                        if (IsCurrentRootRequest(requestedRepository.RootPath, request))
                        {
                            SetStatusMessage(new LocalizedText("RebaseNextConflicts", conflicts.Count), true);
                        }
                        return;
                    }

                    if (failure != null)
                    {
                        if (IsCurrentRootRequest(requestedRepository.RootPath, request) == true)
                        {
                            SetStatusMessage(failure, true);
                        }
                        return;
                    }

                    if (IsCurrentRootRequest(requestedRepository.RootPath, request) == false)
                    {
                        return;
                    }
                    if (rebaseInProgress)
                    {
                        SetStatusMessage(new LocalizedText("RebaseContinueStillInProgress"), true);
                        return;
                    }
                    SetStatusMessage(new LocalizedText("RebaseContinueCompleted"), true);
                });
            }
            catch (Exception exception)
            {
                if (IsCurrentRootRequest(requestedRepository.RootPath, request))
                {
                    SetStatusMessage(new LocalizedText(exception), true);
                }
            }
        }

        private async Task ApplyRebaseResultAsync(GitRepository updated, bool rebaseInProgress,
            IReadOnlyList<string> conflicts, int request)
        {
            if (IsCurrentRootRequest(updated.RootPath, request) == false)
            {
                return;
            }

            _repository = updated;
            Conflicts.BindRepository(updated);
            RepositoryMeta = FormatRepositoryMeta(updated);
            IsRebaseInProgress = rebaseInProgress;
            await ApplyConflictPathsAsync(updated, conflicts);
            if (IsCurrentRootRequest(updated.RootPath, request) == false)
            {
                return;
            }

            await LocalChanges.LoadWorktreeAsync(updated);
            if (IsCurrentRootRequest(updated.RootPath, request) == false)
            {
                return;
            }

            Task history = History.LoadAsync(updated);
            Task references = References.SetRepositoryAsync(updated);
            Task remote = RemoteOperations.SetRepositoryAsync(updated);
            await Task.WhenAll(history, references, remote);
        }

        private void OnGitOperationQueueStateChanged(GitOperationQueueState state)
        {
            if (Dispatcher.UIThread.CheckAccess() == true)
            {
                ApplyGitOperationQueueState(_operationQueue.GetState(state.RepositoryRoot));
                return;
            }
            Dispatcher.UIThread.Post(() => ApplyGitOperationQueueState(_operationQueue.GetState(state.RepositoryRoot)));
        }

        private void ApplyGitOperationQueueState(GitOperationQueueState state)
        {
            if (_repository == null)
            {
                return;
            }
            if (_pathComparer.Equals(_repository.RootPath, state.RepositoryRoot) == false)
            {
                return;
            }

            ClearActionResultForNextOperation(state.RunningOperationName);
            _runningGitOperationName = state.RunningOperationName;
            _pendingGitOperationCount = state.PendingCount;
            NotifyGitOperationQueueState();
        }

        private void ClearGitOperationQueueState()
        {
            _runningGitOperationName = string.Empty;
            _pendingGitOperationCount = 0;
            NotifyGitOperationQueueState();
        }

        private void NotifyGitOperationQueueState()
        {
            OnPropertyChanged(nameof(GitOperationQueueStatusText));
            OnPropertyChanged(nameof(HasGitOperationQueueStatus));
            OnPropertyChanged(nameof(IsGitOperationRunning));
            OnPropertyChanged(nameof(IsMainProgress));
            NotifySidebarStatusChanged();
            RefreshCommand.NotifyCanExecuteChanged();
        }

        private void OnReferencesPropertyChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            switch (eventArgs.PropertyName)
            {
                case nameof(ReferenceExplorerViewModel.StatusMessage):
                case nameof(ReferenceExplorerViewModel.PendingBranchSwitchMessage):
                case nameof(ReferenceExplorerViewModel.BranchSwitchFailureMessage):
                    break;
                default:
                    return;
            }
            if (Dispatcher.UIThread.CheckAccess() == false)
            {
                Dispatcher.UIThread.Post(NotifySidebarStatusChanged);
                return;
            }
            NotifySidebarStatusChanged();
        }

        private void OnGitSettingsPropertyChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            if (eventArgs.PropertyName != nameof(GitSettingsViewModel.StatusMessage))
            {
                return;
            }
            if (IsGitSettingsView == false)
            {
                return;
            }
            int viewVersion = _gitSettingsStatusViewVersion;
            if (Dispatcher.UIThread.CheckAccess() == false)
            {
                Dispatcher.UIThread.Post(() => UpdateGitSettingsStatusMessage(viewVersion));
                return;
            }
            UpdateGitSettingsStatusMessage(viewVersion);
        }

        private void UpdateGitSettingsStatusMessage(int viewVersion)
        {
            if (viewVersion != _gitSettingsStatusViewVersion)
            {
                return;
            }
            if (IsGitSettingsView == false)
            {
                return;
            }
            string message = GitSettings.StatusMessage;
            if (_visibleGitSettingsStatusMessage == message)
            {
                return;
            }
            _visibleGitSettingsStatusMessage = message;
            NotifySidebarStatusChanged();
        }

        private void OnLocalChangesPropertyChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            if (eventArgs.PropertyName != nameof(LocalChangesViewModel.ErrorText))
            {
                return;
            }
            if (IsLocalChangesView == false)
            {
                return;
            }
            int viewVersion = _localChangesStatusViewVersion;
            if (Dispatcher.UIThread.CheckAccess() == false)
            {
                Dispatcher.UIThread.Post(() => UpdateLocalChangesErrorText(viewVersion));
                return;
            }
            UpdateLocalChangesErrorText(viewVersion);
        }

        private void UpdateLocalChangesErrorText(int viewVersion)
        {
            if (viewVersion != _localChangesStatusViewVersion)
            {
                return;
            }
            if (IsLocalChangesView == false)
            {
                return;
            }
            string message = LocalChanges.ErrorText;
            if (_visibleLocalChangesErrorText == message)
            {
                return;
            }
            _visibleLocalChangesErrorText = message;
            NotifySidebarStatusChanged();
        }

        private void OnStashPropertyChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            string propertyName = eventArgs.PropertyName;
            switch (propertyName)
            {
                case nameof(StashViewModel.ErrorText):
                case nameof(StashViewModel.StatusText):
                    break;
                default:
                    return;
            }
            if (IsStashView == false)
            {
                return;
            }
            int viewVersion = _stashStatusViewVersion;
            if (Dispatcher.UIThread.CheckAccess() == false)
            {
                Dispatcher.UIThread.Post(() => UpdateStashStatus(propertyName, viewVersion));
                return;
            }
            UpdateStashStatus(propertyName, viewVersion);
        }

        private void UpdateStashStatus(string propertyName, int viewVersion)
        {
            if (viewVersion != _stashStatusViewVersion)
            {
                return;
            }
            if (IsStashView == false)
            {
                return;
            }
            if (propertyName == nameof(StashViewModel.ErrorText))
            {
                _visibleStashErrorText = LocalChanges.Stashes.ErrorText;
                if (string.IsNullOrWhiteSpace(_visibleStashErrorText) == false)
                {
                    _visibleStashStatusText = string.Empty;
                }
                NotifySidebarStatusChanged();
                return;
            }
            _visibleStashStatusText = LocalChanges.Stashes.StatusText;
            _visibleStashErrorText = string.Empty;
            NotifySidebarStatusChanged();
        }

        // The result of a finished action and the work that is still running stay visible.
        private void DismissSidebarError()
        {
            References.DismissError();
            _keptProblem = null;
            if (_visibleLocalChangesErrorText.Length > 0)
            {
                LocalChanges.DismissError();
            }
            if (_visibleStashErrorText.Length > 0)
            {
                LocalChanges.Stashes.DismissError();
            }
            if (_visibleGitSettingsStatusMessage.Length > 0)
            {
                if (GitSettings.HasStatusError == true)
                {
                    GitSettings.DismissStatusMessage();
                }
            }
            if (_mainStatusText != null)
            {
                if (_mainStatusText.HasError == true)
                {
                    DismissMainError();
                }
            }
            NotifySidebarStatusChanged();
        }

        private void DismissMainError()
        {
            if (_actionResult == null)
            {
                SetStatusMessage(null, false);
                return;
            }
            ReportActionResult(_actionResult);
        }

        internal void NotifySidebarStatusChanged()
        {
            OnPropertyChanged(nameof(IsMainProgress));
            OnPropertyChanged(nameof(HasSidebarError));
            OnPropertyChanged(nameof(SidebarStatusText));
            OnPropertyChanged(nameof(HasSidebarStatusText));
            OnPropertyChanged(nameof(HasSidebarStatus));
        }

        private bool IsToldByMainStatus(string message)
        {
            return _mainStatusErrors.Any(error => error.Includes(message, _stringHelper));
        }

        // The main message can already tell the error that a screen also reports by itself.
        private void AddScreenStatusMessage(List<string> messages, string message)
        {
            if (IsToldByMainStatus(message) == true)
            {
                return;
            }
            AddSidebarStatusMessage(messages, message);
        }

        // Only whole lines count, because the words of one error can be a part of another error.
        private bool IsShownInSidebar(string message)
        {
            if (IsToldByMainStatus(message) == true)
            {
                return true;
            }
            string shown = Environment.NewLine + SidebarStatusText + Environment.NewLine;
            return shown.Contains(Environment.NewLine + message + Environment.NewLine);
        }

        private static void AddSidebarStatusMessage(List<string> messages, string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }
            if (messages.Contains(message))
            {
                return;
            }
            messages.Add(message);
        }

        private void OnConflictsPropertyChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            if (eventArgs.PropertyName == nameof(ConflictResolutionViewModel.HasUnsavedConflictEdits))
            {
                NotifyRevertState();
                return;
            }
            if (eventArgs.PropertyName != nameof(ConflictResolutionViewModel.IsBusy))
            {
                return;
            }
            if (Dispatcher.UIThread.CheckAccess() == false)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    NotifySidebarStatusChanged();
                    NotifyCommandStates();
                });
                return;
            }
            NotifySidebarStatusChanged();
            NotifyCommandStates();
        }

        private bool CanNavigate()
        {
            if (HasRepository == false)
            {
                return false;
            }
            if (IsBusy == true)
            {
                return false;
            }
            if (Conflicts.IsBusy == true)
            {
                return false;
            }
            return true;
        }

        private bool CanShowGitSettings()
        {
            if (Conflicts.IsBusy == true)
            {
                return false;
            }
            return true;
        }

        private bool CanContinueRebase()
        {
            if (HasRepository == false)
            {
                return false;
            }
            if (IsRebaseInProgress == false)
            {
                return false;
            }
            if (IsBusy)
            {
                return false;
            }
            if (IsLocalChangesLoading)
            {
                return false;
            }
            if (Conflicts.IsBusy)
            {
                return false;
            }
            return Conflicts.ConflictFiles.Count == 0;
        }

        private void NotifyRebaseState()
        {
            OnPropertyChanged(nameof(RebaseStatusText));
            ContinueRebaseCommand.NotifyCanExecuteChanged();
            NotifyRevertState();
        }

        private bool CanRefresh()
        {
            if (HasRepository == false)
            {
                return false;
            }
            if (IsGitOperationRunning == true)
            {
                return false;
            }
            if (IsBusy == true)
            {
                return false;
            }
            if (Conflicts.IsBusy == true)
            {
                return false;
            }
            if (IsLocalChangesLoading == true)
            {
                return false;
            }
            if (IsReferencesLoading == true)
            {
                return false;
            }
            if (IsRemoteLoading == true)
            {
                return false;
            }
            if (References.IsBusy == true)
            {
                return false;
            }
            if (RemoteOperations.IsBusy == true)
            {
                return false;
            }
            if (RemoteOperations.IsLoading == true)
            {
                return false;
            }
            if (LocalChanges.IsBusy == true)
            {
                return false;
            }
            if (LocalChanges.Stashes.IsBusy == true)
            {
                return false;
            }
            if (History.IsLoading == true)
            {
                return false;
            }
            return true;
        }

        private string FormatRepositoryMeta(GitRepository repository)
        {
            string branch = repository.CurrentBranch;
            if (branch == "Detached HEAD")
            {
                branch = _stringHelper.GetString("ReferenceDetachedHead");
            }
            return $"{branch}  ·  {repository.RootPath}";
        }

        private void NotifyCommandStates()
        {
            RefreshCommand.NotifyCanExecuteChanged();
            ShowHistoryCommand.NotifyCanExecuteChanged();
            ShowLocalChangesCommand.NotifyCanExecuteChanged();
            ShowGitSettingsCommand.NotifyCanExecuteChanged();
            ContinueRebaseCommand.NotifyCanExecuteChanged();
            NotifyRevertState();
        }

    }
}
