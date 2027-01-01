using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bough.App.Localization;
using Bough.App.Presenters;
using Bough.Core.Git;
using Bough.App.ViewModels.Models;
using Bough.Core.Git.Models;
using Bough.Core.Internals;
using Bough.App.Internals;

namespace Bough.App.ViewModels
{
    public class RemoteOperationsViewModel : ViewModelBase
    {
        private LocalizedText _statusTextLocalization;
        private LocalizedText _readFailure;
        private LocalizedText _operationOutcomeTextLocalization;
        private LocalizedText _operationStageTextLocalization;
        private LocalizedText _transferStatusTextLocalization;
        internal void SetLocalizedStatusText(LocalizedText text)
        {
            StatusText = text.GetText(_strings);
            _statusTextLocalization = text;
        }

        internal void SetReadFailureStatusText(LocalizedText text)
        {
            SetLocalizedStatusText(text);
            _readFailure = text;
        }

        internal void AddWorkMessages(List<WorkMessage> messages)
        {
            if (_readFailure != null)
            {
                messages.Add(new WorkMessage(_readFailure, _readFailure));
            }
        }

        private void SetLocalizedOperationOutcomeText(LocalizedText text)
        {
            OperationOutcomeText = text.GetText(_strings);
            _operationOutcomeTextLocalization = text;
        }

        internal void SetLocalizedOperationStageText(LocalizedText text)
        {
            OperationStageText = text.GetText(_strings);
            _operationStageTextLocalization = text;
        }

        internal void SetLocalizedTransferStatusText(LocalizedText text)
        {
            TransferStatusText = text.GetText(_strings);
            _transferStatusTextLocalization = text;
        }

        private readonly RemoteOperationExecutionPresenter _executionPresenter;
        private readonly StringHelper _strings;
        private readonly ObservableCollection<string> _remotes;
        private readonly Dictionary<string, string> _selectedRemotesByRepository;
        private GitRepository _repository;
        private GitRemoteState _state;
        private string _selectedRemote;
        private string _statusText;
        private string _operationOutcomeText;
        private RemoteOperationOutcome _lastOperationOutcome;
        private string _operationStageText;
        private string _transferStatusText;
        private string _operationDetailsText = string.Empty;
        private IReadOnlyList<LocalizedText> _operationDetailLines;
        private bool _isBusy;
        private bool _isLoading;
        private bool _prune;
        private bool _showPullStrategies;
        private (Exception Error, GitRemoteState State) _autoFetchFailure;
        private IReadOnlyList<GitTag> _tagPushCandidates;
        private LocalizedText _tagPushCandidatesStatus;

        public RemoteOperationsViewModel(GitRemoteOperationService service, GitRepositoryService repositoryService, StringHelper strings, GitErrorLocalizer errors)
        {
            _executionPresenter = new RemoteOperationExecutionPresenter(this, service, repositoryService, strings, errors);
            _strings = strings;
            _remotes = [];
            StringComparer repositoryComparer = StringComparer.Ordinal;
            if (OperatingSystem.IsWindows())
            {
                repositoryComparer = StringComparer.OrdinalIgnoreCase;
            }
            _selectedRemotesByRepository = new Dictionary<string, string>(repositoryComparer);
            Remotes = new ReadOnlyObservableCollection<string>(_remotes);
            _selectedRemote = string.Empty;
            SetLocalizedStatusText(new LocalizedText("RemoteSelectRepository"));
            _operationOutcomeText = string.Empty;
            _operationStageText = string.Empty;
            _transferStatusText = string.Empty;
        }

        internal GitRemoteState RemoteState { get { return _state; } }
        internal int ReadVersion { get { return _executionPresenter.ReadVersion; } }
        public Exception AutoFetchError
        {
            get { return _autoFetchFailure.Error; }
            internal set
            {
                GitRemoteState state = value == null ? null : _state;
                if (SetProperty(ref _autoFetchFailure, (value, state)) == true)
                {
                    OnPropertyChanged(nameof(HasAutoFetchError));
                    OnPropertyChanged(nameof(HasIncomingCommits));
                }
            }
        }
        public bool HasAutoFetchError { get { return AutoFetchError != null; } }
        public bool HasIncomingCommits { get { return _state != null && _state.HasUpstream == true && _state.Behind > 0 && HasAutoFetchError == false; } }
        public int IncomingCommitCount { get { return _state?.Behind ?? -1; } }
        public int OutgoingCommitCount { get { return _state?.Ahead ?? -1; } }
        public bool HasOutgoingCommits { get { return OutgoingCommitCount > 0; } }
        internal bool HasOperationFeedback { get { return LastOperationOutcome != RemoteOperationOutcome.None; } }

        internal bool ApplyAutoFetchState(GitRepository repository, int readVersion, GitRemoteState state, bool confirmsUpstream = false)
        {
            return _executionPresenter.ApplyAutoFetchState(repository, readVersion, state, confirmsUpstream);
        }
        internal bool PullStrategiesRequested
        {
            get { return _showPullStrategies; }
            set { _showPullStrategies = value; }
        }

        internal object StatusTextArgument
        {
            get
            {
                if (_statusTextLocalization != null)
                {
                    return _statusTextLocalization;
                }
                return StatusText;
            }
        }

        internal void BeginOperationFeedback(RemoteOperationKind kind)
        {
            _executionPresenter.BeginOperationFeedback();
            LastOperationOutcome = RemoteOperationOutcome.Running;
            SetLocalizedStatusText(new LocalizedText("RemoteOperationFeedback", new LocalizedText(GetOperationActionKey(kind)), _operationOutcomeTextLocalization, new LocalizedText("RemoteLoadingState")));
        }

        internal void ApplyOperationFeedback(RemoteOperationsViewModel session, RemoteOperationKind kind)
        {
            if (_repository == null)
            {
                return;
            }
            if (session.CurrentRepository == null)
            {
                return;
            }
            if (_selectedRemotesByRepository.Comparer.Equals(_repository.RootPath, session.CurrentRepository.RootPath) == false)
            {
                return;
            }
            RemoteOperationOutcome outcome = session.LastOperationOutcome;
            if (outcome == RemoteOperationOutcome.None)
            {
                outcome = RemoteOperationOutcome.Failed;
            }
            if (outcome == RemoteOperationOutcome.Running)
            {
                outcome = RemoteOperationOutcome.Failed;
            }
            LastOperationOutcome = outcome;
            if (kind == RemoteOperationKind.Fetch)
            {
                if (outcome == RemoteOperationOutcome.Succeeded)
                {
                    SetLocalizedStatusText(new LocalizedText("RemoteFetchCompleted"));
                    return;
                }
            }
            SetLocalizedStatusText(new LocalizedText("RemoteOperationFeedback", new LocalizedText(GetOperationActionKey(kind)), _operationOutcomeTextLocalization, session.StatusTextArgument));
        }

        private static string GetOperationActionKey(RemoteOperationKind kind)
        {
            if (kind == RemoteOperationKind.Pull)
            {
                return "RemotePullAction";
            }
            if (kind == RemoteOperationKind.Push)
            {
                return "RemotePushAction";
            }
            return "RemoteFetchAction";
        }
        internal void NotifyOperationCompleted(GitRepository repository)
        {
            OperationCompleted?.Invoke(repository);
        }

        public event Action<GitRepository> OperationCompleted;
        // Asks whether files that the server does not accept go to Git LFS.
        internal Func<IReadOnlyList<GitLargeFileCandidate>, CancellationToken, Task<bool>> LfsPushConfirmation { get; set; }
        // A push that puts files into Git LFS also replaces files in the working folder.
        internal bool HasRewrittenCommits { get; set; }
        public ReadOnlyObservableCollection<string> Remotes { get; }
        public GitRepository CurrentRepository { get { return _repository; } internal set { _repository = value; } }
        public RemoteOperationStateSnapshot LatestOperationStateSnapshot { get; internal set; }
        public string UpstreamRemote { get { return _state?.UpstreamRemote ?? string.Empty; } }
        public string UpstreamBranch { get { return _state?.UpstreamBranch ?? string.Empty; } }
        public bool IsBusy
        {
            get { return _isBusy; }
            internal set
            {
                if (SetProperty(ref _isBusy, value) == true)
                {
                    NotifyState();
                }
            }
        }
        public bool IsLoading { get { return _isLoading; } internal set { SetProperty(ref _isLoading, value); } }
        public bool Prune { get { return _prune; } set { SetProperty(ref _prune, value); } }
        public bool HasUpstream { get { return _state != null && _state.HasUpstream; } }
        public bool CanFetch { get { return CanFetchAll && _remotes.Contains(SelectedRemote); } }
        public bool CanFetchAll { get { return _repository != null && _remotes.Count > 0; } }
        public bool CanSelectFetchRemote { get { return CanFetchAll; } }
        public bool CanPull { get { return CanFetchAll && _state != null && _state.IsDetached == false && _state.HeadHash.Length > 0; } }
        public bool CanPush
        {
            get
            {
                if (CanPushTo == false)
                {
                    return false;
                }
                if (_state.HasUpstream == false)
                {
                    return true;
                }
                if (_state.Ahead > 0)
                {
                    return true;
                }
                if (_tagPushCandidates == null)
                {
                    return false;
                }
                return _tagPushCandidates.Count > 0;
            }
        }
        public bool CanPushTo { get { return CanPull; } }
        public bool HasNoOutgoingPushCommits { get { return CanPushTo && _state.HasUpstream && _state.Ahead == 0; } }
        public string PushAvailabilityText
        {
            get
            {
                if (HasNoOutgoingPushCommits == false)
                {
                    return string.Empty;
                }
                if (_tagPushCandidatesStatus != null)
                {
                    return _tagPushCandidatesStatus.GetText(_strings);
                }
                if (_tagPushCandidates == null)
                {
                    return _strings.GetString("RemoteTagPushCandidatesChecking");
                }
                return GetNoNewCommitsText().GetText(_strings);
            }
        }

        internal LocalizedText GetNoNewCommitsText()
        {
            if (_state.Behind > 0)
            {
                return new LocalizedText("RemotePushNoNewCommitsBehind", _state.Behind);
            }
            return new LocalizedText("RemotePushNoNewCommits");
        }
        public bool CanCancel { get { return _executionPresenter.CanCancel; } }
        public bool ShowPullStrategies { get { return _showPullStrategies || (_state != null && _state.Ahead > 0 && _state.Behind > 0); } }
        public string CurrentBranchText
        {
            get
            {
                if (_state != null && _state.BranchName.Length > 0) { return _state.BranchName; }
                return _strings.GetString("RemoteDetachedOrNoCommits");
            }
        }
        public string UpstreamText
        {
            get
            {
                if (_state != null && _state.UpstreamName.Length > 0) { return _state.UpstreamName; }
                return _strings.GetString("RemoteNoUpstream");
            }
        }
        public string AheadBehindText
        {
            get
            {
                if (_state == null || _state.HasUpstream == false) { return _strings.GetString("RemoteAheadBehindUnavailable"); }
                if (_state.Ahead < 0 || _state.Behind < 0) { return _strings.GetString("RemoteAheadBehindUnavailable"); }
                return $"↑{_state.Ahead} ↓{_state.Behind}";
            }
        }
        public string StatusText
        {
            get
            {
                if (_statusTextLocalization != null)
                {
                    return _statusTextLocalization.GetText(_strings);
                }
                return _statusText;
            }
            internal set
            {
                _readFailure = null;
                _statusTextLocalization = null; SetProperty(ref _statusText, value);
            }
        }
        public string OperationOutcomeText
        {
            get
            {
                if (_operationOutcomeTextLocalization != null)
                {
                    return _operationOutcomeTextLocalization.GetText(_strings);
                }
                return _operationOutcomeText;
            }
            private set
            {
                _operationOutcomeTextLocalization = null; SetProperty(ref _operationOutcomeText, value);
            }
        }
        public RemoteOperationOutcome LastOperationOutcome
        {
            get { return _lastOperationOutcome; }
            internal set
            {
                if (SetProperty(ref _lastOperationOutcome, value) == false)
                {
                    return;
                }
                switch (value)
                {
                    case RemoteOperationOutcome.Running: SetLocalizedOperationOutcomeText(new LocalizedText("RemoteOutcomeRunning")); break;
                    case RemoteOperationOutcome.Succeeded: SetLocalizedOperationOutcomeText(new LocalizedText("RemoteOutcomeSucceeded")); break;
                    case RemoteOperationOutcome.Failed: SetLocalizedOperationOutcomeText(new LocalizedText("RemoteOutcomeFailed")); break;
                    case RemoteOperationOutcome.Canceled: SetLocalizedOperationOutcomeText(new LocalizedText("RemoteOutcomeCanceled")); break;
                    case RemoteOperationOutcome.PartiallySucceeded: SetLocalizedOperationOutcomeText(new LocalizedText("RemoteOutcomePartiallySucceeded")); break;
                    case RemoteOperationOutcome.RefreshFailed: SetLocalizedOperationOutcomeText(new LocalizedText("RemoteOutcomeRefreshFailed")); break;
                    case RemoteOperationOutcome.NoNewCommits: SetLocalizedOperationOutcomeText(new LocalizedText("RemotePushNoNewCommits")); break;
                    default: OperationOutcomeText = string.Empty; break;
                }
            }
        }
        public string OperationStageText
        {
            get
            {
                if (_operationStageTextLocalization != null)
                {
                    return _operationStageTextLocalization.GetText(_strings);
                }
                return _operationStageText;
            }
            internal set
            {
                _operationStageTextLocalization = null; SetProperty(ref _operationStageText, value);
            }
        }
        public string TransferStatusText
        {
            get
            {
                if (_transferStatusTextLocalization != null)
                {
                    return _transferStatusTextLocalization.GetText(_strings);
                }
                return _transferStatusText;
            }
            internal set
            {
                _transferStatusTextLocalization = null; SetProperty(ref _transferStatusText, value);
            }
        }
        public string OperationDetailsText
        {
            get
            {
                if (_operationDetailLines == null)
                {
                    return _operationDetailsText;
                }
                string lines = string.Join(Environment.NewLine, _operationDetailLines.Select(line => line.GetText(_strings)));
                if (_operationDetailsText.Length == 0)
                {
                    return lines;
                }
                return lines + Environment.NewLine + Environment.NewLine + _operationDetailsText;
            }
            internal set { SetOperationDetails(value); }
        }
        public bool HasOperationDiagnostic { get { return OperationDetailsText.Length > 0; } }

        internal void SetOperationDetails(string details, IReadOnlyList<LocalizedText> lines = null)
        {
            _operationDetailsText = details;
            _operationDetailLines = lines;
            NotifyOperationDetailsChanged();
        }

        internal void NotifyOperationDetailsChanged()
        {
            OnPropertyChanged(nameof(OperationDetailsText));
            OnPropertyChanged(nameof(HasOperationDiagnostic));
        }
        public string SelectedRemote
        {
            get { return _selectedRemote; }
            set
            {
                if (SetProperty(ref _selectedRemote, value) == false)
                {
                    return;
                }
                if (_repository != null)
                {
                    if (string.IsNullOrEmpty(value))
                    {
                        _selectedRemotesByRepository.Remove(_repository.RootPath);
                    }
                    else
                    {
                        _selectedRemotesByRepository[_repository.RootPath] = value;
                    }
                }
                NotifyState();
            }
        }
        public Task SetRepositoryAsync(GitRepository repository, CancellationToken cancellationToken = default, bool propagateReadError = false)
        {
            return _executionPresenter.SetRepositoryAsync(repository, cancellationToken, propagateReadError);
        }

        public void BindRepository(GitRepository repository)
        {
            string selectedRemote = string.Empty;
            if (repository != null)
            {
                if (_selectedRemotesByRepository.TryGetValue(repository.RootPath, out string rememberedRemote))
                {
                    selectedRemote = rememberedRemote;
                }
            }
            InvalidatePendingRequests();
            _repository = repository;
            LatestOperationStateSnapshot = null;
            _state = null;
            _tagPushCandidates = null;
            _tagPushCandidatesStatus = null;
            OnPropertyChanged(nameof(RemoteState));
            GitRemoteState failedState = _autoFetchFailure.State;
            if (repository == null)
            {
                AutoFetchError = null;
            }
            else if (failedState != null)
            {
                if (_selectedRemotesByRepository.Comparer.Equals(repository.RootPath, failedState.RepositoryRoot) == false)
                {
                    AutoFetchError = null;
                }
                else if (repository.CurrentBranch != failedState.BranchName)
                {
                    AutoFetchError = null;
                }
            }
            _remotes.Clear();
            SelectedRemote = selectedRemote;
            _showPullStrategies = false;
            LastOperationOutcome = RemoteOperationOutcome.None;
            OperationStageText = string.Empty;
            TransferStatusText = string.Empty;
            OperationDetailsText = string.Empty;
            IsBusy = false;
            IsLoading = false;
            NotifyState();
            if (repository == null)
            {
                SetLocalizedStatusText(new LocalizedText("RemoteSelectRepository"));
                return;
            }
            SetLocalizedStatusText(new LocalizedText("RemoteLoadingState"));
        }

        public void InvalidatePendingRequests()
        {
            _executionPresenter.InvalidatePendingRequests();
        }

        public bool ApplyOperationStateSnapshot(RemoteOperationStateSnapshot snapshot)
        {
            return _executionPresenter.ApplyOperationStateSnapshot(snapshot);
        }

        public Task RefreshAsync()
        {
            return _executionPresenter.RefreshAsync();
        }

        public Task<bool> FetchAsync(bool fetchAll)
        {
            return _executionPresenter.FetchAsync(fetchAll);
        }

        public Task<IReadOnlyList<string>> GetRemoteBranchesAsync(string remote)
        {
            return _executionPresenter.GetRemoteBranchesAsync(remote);
        }

        public Task ValidatePushTargetAsync(string remote, string branch)
        {
            return _executionPresenter.ValidatePushTargetAsync(remote, branch);
        }

        public Task<bool> PullAsync(GitPullStrategy strategy, string remote, string branch, bool includeSubmodules = false, CancellationToken cancellationToken = default)
        {
            return _executionPresenter.PullAsync(strategy, remote, branch, includeSubmodules, cancellationToken);
        }

        internal Task<GitPushTarget> GetPushTargetAsync(GitRepository repository, string remote, string branch, bool includeSubmodules)
        {
            return _executionPresenter.GetPushTargetAsync(repository, remote, branch, includeSubmodules);
        }

        internal Task<GitPushTarget> GetUpstreamPushTargetAsync(GitRepository repository, bool includeSubmodules)
        {
            return _executionPresenter.GetUpstreamPushTargetAsync(repository, includeSubmodules);
        }

        public Task<bool> PushAsync(GitPushTarget target, bool targetConfirmed, string expectedCommitHash = null, CancellationToken cancellationToken = default)
        {
            return _executionPresenter.PushAsync(target, targetConfirmed, expectedCommitHash, cancellationToken);
        }

        public Task<bool> PrepareUpstreamPushAsync(string remote, string branch, string expectedCommitHash = null, CancellationToken cancellationToken = default)
        {
            return _executionPresenter.PrepareUpstreamPushAsync(remote, branch, expectedCommitHash, cancellationToken);
        }

        public void Cancel()
        {
            _executionPresenter.Cancel();
        }

        internal void ReportCompletionFailure(Exception exception)
        {
            _executionPresenter.ReportCompletionFailure(exception);
        }

        internal void SetTagPushCandidates(IReadOnlyList<GitTag> candidates, LocalizedText status)
        {
            _tagPushCandidates = candidates;
            _tagPushCandidatesStatus = status;
            OnPropertyChanged(nameof(CanPush));
            OnPropertyChanged(nameof(PushAvailabilityText));
        }

        internal void NotifyState()
        {
            OnPropertyChanged(nameof(CurrentBranchText));
            OnPropertyChanged(nameof(UpstreamText));
            OnPropertyChanged(nameof(UpstreamRemote));
            OnPropertyChanged(nameof(UpstreamBranch));
            OnPropertyChanged(nameof(AheadBehindText));
            OnPropertyChanged(nameof(IncomingCommitCount));
            OnPropertyChanged(nameof(OutgoingCommitCount));
            OnPropertyChanged(nameof(HasOutgoingCommits));
            OnPropertyChanged(nameof(HasIncomingCommits));
            OnPropertyChanged(nameof(HasUpstream));
            OnPropertyChanged(nameof(CanFetch));
            OnPropertyChanged(nameof(CanFetchAll));
            OnPropertyChanged(nameof(CanSelectFetchRemote));
            OnPropertyChanged(nameof(CanPull));
            OnPropertyChanged(nameof(CanPush));
            OnPropertyChanged(nameof(CanPushTo));
            OnPropertyChanged(nameof(HasNoOutgoingPushCommits));
            OnPropertyChanged(nameof(PushAvailabilityText));
            OnPropertyChanged(nameof(CanCancel));
            OnPropertyChanged(nameof(ShowPullStrategies));
        }

        internal static bool ConfirmsUpstream(GitRemoteState fetchedState, GitRemoteState refreshedState)
        {
            if (refreshedState.HasUpstream == false)
            {
                return false;
            }
            if (refreshedState.Ahead < 0)
            {
                return false;
            }
            if (refreshedState.Behind < 0)
            {
                return false;
            }
            return MatchesUpstream(fetchedState, refreshedState);
        }

        private static bool MatchesUpstream(GitRemoteState expected, GitRemoteState current)
        {
            if (expected.BranchName != current.BranchName)
            {
                return false;
            }
            if (expected.UpstreamRemote != current.UpstreamRemote)
            {
                return false;
            }
            if (expected.UpstreamBranch != current.UpstreamBranch)
            {
                return false;
            }
            return expected.UpstreamName == current.UpstreamName;
        }

        internal void ApplyState(GitRemoteState state, bool confirmsUpstream = false)
        {
            _state = state;
            if (confirmsUpstream)
            {
                AutoFetchError = null;
            }
            else if (_autoFetchFailure.State is GitRemoteState failedState)
            {
                if (MatchesUpstream(failedState, state) == false)
                {
                    AutoFetchError = null;
                }
            }
            _tagPushCandidates = null;
            _tagPushCandidatesStatus = null;
            _remotes.Clear();
            foreach (string remote in state.Remotes) { _remotes.Add(remote); }
            if (_remotes.Contains(SelectedRemote))
            {
                NotifyState();
                OnPropertyChanged(nameof(RemoteState));
                return;
            }
            if (state.HasUpstream == true)
            {
                SelectedRemote = state.UpstreamRemote;
            }
            else
            {
                SelectedRemote = string.Empty;
                if (state.Remotes.Count == 1)
                {
                    SelectedRemote = state.Remotes[0];
                }
            }
            NotifyState();
            OnPropertyChanged(nameof(RemoteState));
        }

    }
}
