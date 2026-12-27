using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Bough.App.Commands;
using Bough.App.Localization;
using Bough.App.ViewModels.Models;
using Bough.App.Presenters;
using Bough.Core.Git;
using Bough.Core.Interfaces;
using Bough.Core.Git.Models;
using Bough.App.Internals;

namespace Bough.App.ViewModels
{
    public class ReferenceExplorerViewModel : ViewModelBase
    {
        private readonly GitReferenceService _referenceService;
        private readonly ReferenceSnapshotPresenter _snapshotPresenter;
        private readonly ReferenceBranchPresenter _branchPresenter;
        private readonly ReferenceMutationPresenter _mutationPresenter;
        private readonly ITerminalLauncher _terminalLauncher;
        private readonly RepositoryFolderLauncher _folderLauncher;
        private readonly PullRequestLauncher _pullRequestLauncher;
        private readonly StringHelper _stringHelper;
        private readonly GitErrorLocalizer _errorLocalizer;
        private readonly ObservableCollection<GitLocalBranch> _branches;
        private readonly ObservableCollection<GitRemote> _remotes;
        private readonly ObservableCollection<GitTag> _tags;
        private readonly ObservableCollection<GitSubmodule> _submodules;
        private readonly ObservableCollection<ReferenceTreeNode> _treeRoots;
        private readonly Dictionary<string, Dictionary<string, bool>> _expansionByRepository;
        private GitRepository _repository;
        private ReferenceTreeNode _selectedTreeNode;
        private string _currentBranch;
        private string _statusMessage;
        private string _branchSwitchFailureMessage;
        private string _pendingBranchSwitchMessage;
        private string _remoteCheckoutWarning;
        private bool _isBusy;
        private int _branchChangeVersion;
        private bool _branchChangeInProgress;
        private string _branchChangeTarget;
        private LocalizedText _tagPushStatus;
        private object _statusFailure;
        private object _branchSwitchFailure;
        private readonly StashViewModel _stashViewModel;

        public ReferenceExplorerViewModel(GitReferenceService referenceService, GitCommitActionService actionService, ITerminalLauncher terminalLauncher, RepositoryFolderLauncher folderLauncher, PullRequestLauncher pullRequestLauncher, StashViewModel stashViewModel, StringHelper stringHelper, GitOperationQueue operationQueue)
        {
            _referenceService = referenceService;
            _snapshotPresenter = new ReferenceSnapshotPresenter(referenceService);
            _branchPresenter = new ReferenceBranchPresenter(referenceService, operationQueue);
            _mutationPresenter = new ReferenceMutationPresenter(referenceService, actionService, operationQueue);
            _terminalLauncher = terminalLauncher;
            _folderLauncher = folderLauncher;
            _pullRequestLauncher = pullRequestLauncher;
            _stringHelper = stringHelper;
            _errorLocalizer = new GitErrorLocalizer(stringHelper);
            _branches = [];
            _remotes = [];
            _tags = [];
            _submodules = [];
            _treeRoots = [];
            StringComparer pathComparer = StringComparer.Ordinal;
            if (OperatingSystem.IsWindows() == true)
            {
                pathComparer = StringComparer.OrdinalIgnoreCase;
            }
            _expansionByRepository = new Dictionary<string, Dictionary<string, bool>>(pathComparer);
            Branches = new ReadOnlyObservableCollection<GitLocalBranch>(_branches);
            Remotes = new ReadOnlyObservableCollection<GitRemote>(_remotes);
            Tags = new ReadOnlyObservableCollection<GitTag>(_tags);
            _stashViewModel = stashViewModel;
            Stashes = stashViewModel.Stashes;
            _stashViewModel.StashesChanged += RefreshStashNodes;
            Submodules = new ReadOnlyObservableCollection<GitSubmodule>(_submodules);
            TreeRoots = new ReadOnlyObservableCollection<ReferenceTreeNode>(_treeRoots);
            _currentBranch = string.Empty;
            _statusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
            _branchSwitchFailureMessage = string.Empty;
            _pendingBranchSwitchMessage = string.Empty;
            _remoteCheckoutWarning = string.Empty;
            RefreshCommand = new AsyncRelayCommand(RefreshAsync, CanUseRepository);
            OpenTerminalCommand = new RelayCommand(OpenTerminal, CanUseRepository);
            OpenFolderCommand = new RelayCommand(OpenFolder, CanUseRepository);
        }

        private int _referenceBindingVersion;
        private int _referenceMutationRequest;
        public event Action<string> ReferenceRefreshRequired;
        public event Action<GitRepository> RepositoryChanged;
        public event Action<string> TagCommitSelected;
        public event Action StashesRequested;
        public event Action<string> StashSelected;
        public event Action<GitRepository, GitSubmodule> SubmoduleOpenRequested;
        public event Action<GitRepository, string> TagPushCompleted;
        public event Action<string> ActionCompleted;
        // Carries the action's own result and the message that also explains the failed read.
        public event Action<string, string> ActionRefreshFailed;
        // Carries the push result and, when the tag candidates could not be read again, the message that explains it.
        public event Action<LocalizedText, LocalizedText> TagPushReported;
        public GitRepository CurrentRepository { get { return _repository; } }
        internal int ReferenceBindingVersion { get { return _referenceBindingVersion; } }
        public StringHelper Strings { get { return _stringHelper; } }

        internal void ReportActionError(Exception exception)
        {
            SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(exception));
        }
        public string ReferenceText(string name)
        {
            return _stringHelper.GetString(name);
        }

        public string ReferenceTitle { get { return _stringHelper.GetString("ReferenceTitle"); } }
        public string ReferenceTreeAccessibleName { get { return _stringHelper.GetString("ReferenceTreeAccessibleName"); } }

        public ReadOnlyObservableCollection<GitLocalBranch> Branches { get; }
        public ReadOnlyObservableCollection<GitRemote> Remotes { get; }
        public ReadOnlyObservableCollection<GitTag> Tags { get; }
        public ReadOnlyObservableCollection<GitStashEntry> Stashes { get; }
        public ReadOnlyObservableCollection<GitSubmodule> Submodules { get; }
        public ReadOnlyObservableCollection<ReferenceTreeNode> TreeRoots { get; }
        public AsyncRelayCommand RefreshCommand { get; }
        public RelayCommand OpenTerminalCommand { get; }
        public RelayCommand OpenFolderCommand { get; }
        public bool HasUsableRepository { get { return CanUseRepository(); } }
        public bool IsBranchChangeInProgress { get { return _branchChangeInProgress; } }

        public bool HasSubmodules { get { return Submodules.Count > 0; } }
        public bool HasBranches { get { return Branches.Count > 0; } }
        public bool HasRemotes { get { return Remotes.Count > 0; } }
        public bool HasTags { get { return Tags.Count > 0; } }
        public bool HasStashes { get { return Stashes.Count > 0; } }
        public bool HasNoBranches { get { return Branches.Count == 0; } }
        public bool HasNoRemotes { get { return Remotes.Count == 0; } }
        public bool HasNoTags { get { return Tags.Count == 0; } }
        public bool HasNoStashes { get { return _stashViewModel.HasNoStashes; } }

        public ReferenceTreeNode SelectedTreeNode
        {
            get { return _selectedTreeNode; }
            set { SetProperty(ref _selectedTreeNode, value); }
        }

        public string CurrentBranch
        {
            get { return _currentBranch; }
            private set
            {
                if (SetProperty(ref _currentBranch, value))
                {
                    OnPropertyChanged(nameof(CurrentBranchDisplay));
                }
            }
        }
        public string CurrentBranchDisplay
        {
            get
            {
                if (CurrentBranch == "Detached HEAD")
                {
                    return _stringHelper.GetString("ReferenceDetachedHead");
                }
                return CurrentBranch;
            }
        }

        public string StatusMessage
        {
            get { return _statusMessage; }
            private set
            {
                _tagPushStatus = null;
                _statusFailure = null;
                if (SetProperty(ref _statusMessage, value))
                {
                    OnPropertyChanged(nameof(HasStatusMessage));
                }
            }
        }
        public bool HasStatusMessage { get { return string.IsNullOrWhiteSpace(StatusMessage) == false; } }

        private void SetFailureStatusMessage(string message)
        {
            StatusMessage = message;
            _statusFailure = new object();
        }

        // The main window keeps a finished action's result, because every refresh replaces the status text here.
        private void ReportActionCompleted(string message)
        {
            StatusMessage = string.Empty;
            ActionCompleted?.Invoke(message);
        }

        private void ReportActionRefreshFailed(string actionResult, string message)
        {
            StatusMessage = string.Empty;
            ActionRefreshFailed?.Invoke(actionResult, message);
        }

        private void ReportBranchReadFailure(string successMessage, Exception error)
        {
            string message = _stringHelper.Format("MutationCompletedReadFailed", _errorLocalizer.GetDisplayMessage(error));
            if (IsUnexpectedBranch(error) == true)
            {
                BranchSwitchFailureMessage = message;
                StatusMessage = message;
                return;
            }
            ReportActionRefreshFailed(successMessage, message);
        }

        // The command finished on another branch, so the requested change must not be reported as a success.
        private bool IsUnexpectedBranch(Exception error)
        {
            if (error is GitException gitException)
            {
                if (gitException.ErrorCode == "ReferenceBranchSwitchMismatch")
                {
                    return true;
                }
                return gitException.ErrorCode == "ReferenceSwitchUnexpectedCurrent";
            }
            return false;
        }

        internal void AddWorkMessages(List<WorkMessage> messages)
        {
            if (_branchSwitchFailure != null)
            {
                messages.Add(new WorkMessage(_branchSwitchFailure, BranchSwitchFailureMessage));
            }
            if (_statusFailure != null)
            {
                messages.Add(new WorkMessage(_statusFailure, StatusMessage));
            }
        }

        public string BranchSwitchFailureMessage
        {
            get { return _branchSwitchFailureMessage; }
            private set
            {
                _branchSwitchFailure = null;
                if (value.Length > 0)
                {
                    _branchSwitchFailure = new object();
                }
                if (SetProperty(ref _branchSwitchFailureMessage, value) == true)
                {
                    OnPropertyChanged(nameof(HasBranchSwitchFailure));
                }
            }
        }
        public bool HasBranchSwitchFailure { get { return BranchSwitchFailureMessage.Length > 0; } }
        public string PendingBranchSwitchMessage
        {
            get { return _pendingBranchSwitchMessage; }
            private set
            {
                if (SetProperty(ref _pendingBranchSwitchMessage, value))
                {
                    OnPropertyChanged(nameof(HasPendingBranchSwitch));
                }
            }
        }
        public bool HasPendingBranchSwitch { get { return PendingBranchSwitchMessage.Length > 0; } }
        public string RemoteCheckoutWarning { get { return _remoteCheckoutWarning; } }

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (SetProperty(ref _isBusy, value) == true)
                {
                    RefreshCommand.NotifyCanExecuteChanged();
                    OpenTerminalCommand.NotifyCanExecuteChanged();
                    OpenFolderCommand.NotifyCanExecuteChanged();
                    OnPropertyChanged(nameof(HasUsableRepository));
                }
            }
        }

        public async Task SetRepositoryAsync(GitRepository repository, bool propagateReadError = false)
        {
            BindRepository(repository);
            if (repository == null)
            {
                return;
            }

            await RefreshCoreAsync(propagateReadError);
        }

        public void BindRepository(GitRepository repository)
        {
            _referenceBindingVersion++;
            bool differentRepository = _repository == null || repository == null;
            if (_repository != null && repository != null)
            {
                StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                differentRepository = string.Equals(_repository.RootPath, repository.RootPath, comparison) == false;
            }
            if (differentRepository)
            {
                _branchChangeVersion++;
                _branchChangeInProgress = false;
                _branchChangeTarget = null;
                PendingBranchSwitchMessage = string.Empty;
                BranchSwitchFailureMessage = string.Empty;
            }
            _snapshotPresenter.BindRepository(repository);
            IsBusy = _branchChangeInProgress;
            _repository = repository;
            RefreshCommand.NotifyCanExecuteChanged();
            OpenTerminalCommand.NotifyCanExecuteChanged();
            OpenFolderCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(HasUsableRepository));
            ClearItems();
            _remoteCheckoutWarning = string.Empty;
            if (repository == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
                return;
            }

            StatusMessage = _stringHelper.GetString("ReferenceLoading");
        }

        public void InvalidatePendingRequests()
        {
            _snapshotPresenter.Invalidate();
            _snapshotPresenter.InvalidateTagPushCandidates();
            _snapshotPresenter.CancelSubmoduleOpen();
            IsBusy = _branchChangeInProgress;
        }

        public Task<string> PrepareSubmoduleOpenAsync(GitRepository parentRepository, GitSubmodule submodule, CancellationToken cancellationToken = default)
        {
            return _snapshotPresenter.PrepareSubmoduleOpenAsync(parentRepository, submodule, cancellationToken);
        }

        public void OpenSubmodule(GitRepository parentRepository, GitSubmodule submodule)
        {
            if (parentRepository == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
                return;
            }
            if (submodule == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchMenuRepositoryChanged");
                return;
            }
            if (CanRunMenuAction(parentRepository.RootPath) == false)
            {
                return;
            }
            SubmoduleOpenRequested?.Invoke(parentRepository, submodule);
        }

        public async Task RefreshAsync()
        {
            await RefreshCoreAsync();
        }

        internal async Task RefreshAsync(bool updateStatus)
        {
            await RefreshCoreAsync(propagateReadError: true, updateStatus: updateStatus);
        }

        private async Task<bool> RefreshCoreAsync(bool propagateReadError = false, bool updateStatus = true)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return false;
            }

            IsBusy = true;
            if (updateStatus == true)
            {
                StatusMessage = _stringHelper.GetString("ReferenceLoading");
            }
            ReferenceSnapshotResult result = await _snapshotPresenter.LoadAsync(repository);
            if (result.IsCurrent == false)
            {
                if (_snapshotPresenter.HasActiveLoad == false)
                {
                    IsBusy = _branchChangeInProgress;
                }
                return false;
            }
            if (_repository != repository)
            {
                return false;
            }
            try
            {
                if (result.Error != null)
                {
                    ShowStashSection();
                    if (updateStatus == true)
                    {
                        SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(result.Error));
                    }
                    if (propagateReadError)
                    {
                        ExceptionDispatchInfo.Capture(result.Error).Throw();
                    }
                    return false;
                }
                if (result.Snapshot == null)
                {
                    return false;
                }
                GitReferenceSnapshot snapshot = result.Snapshot;
                _repository = new GitRepository(repository.RootPath, repository.DisplayName, snapshot.CurrentBranch);

                string selectedKey = SelectedTreeNode?.Key;
                ClearItems();
                CurrentBranch = snapshot.CurrentBranch;
                foreach (GitLocalBranch branch in snapshot.Branches) { _branches.Add(branch); }
                foreach (GitRemote remote in snapshot.Remotes) { _remotes.Add(remote); }
                foreach (GitTag tag in snapshot.Tags) { _tags.Add(tag); }
                foreach (GitSubmodule submodule in snapshot.Submodules) { _submodules.Add(submodule); }
                NotifyEmptyStates();
                BuildTree(selectedKey);
                if (updateStatus == true)
                {
                    StatusMessage = string.Empty;
                }
                return true;
            }
            finally
            {
                if (_snapshotPresenter.RequestVersion == result.RequestVersion)
                {
                    if (_branchChangeInProgress == false)
                    {
                        IsBusy = false;
                    }
                }
            }
        }

        public async Task SwitchBranchAsync(GitLocalBranch branch)
        {
            if (_repository == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
                BranchSwitchFailureMessage = StatusMessage;
                return;
            }
            if (branch == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchBranchRequired");
                BranchSwitchFailureMessage = StatusMessage;
                return;
            }
            await QueueBranchSwitchAsync(_repository, branch.Name,
                _stringHelper.Format("ReferenceSwitchSucceeded", branch.Name));
        }

        public async Task SwitchMenuBranchAsync(string repositoryRoot, GitLocalBranch branch)
        {
            if (_repository == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
                BranchSwitchFailureMessage = StatusMessage;
                return;
            }
            StringComparison pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(_repository.RootPath, repositoryRoot, pathComparison) == false)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchMenuRepositoryChanged");
                BranchSwitchFailureMessage = StatusMessage;
                return;
            }
            if (branch == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchBranchRequired");
                BranchSwitchFailureMessage = StatusMessage;
                return;
            }
            await SwitchBranchAsync(branch);
        }

        private async Task<bool> QueueBranchSwitchAsync(GitRepository repository, string branchName, string successMessage)
        {
            int bindingVersion = _referenceBindingVersion;
            GitOperationQueueState state = _branchPresenter.GetQueueState(repository.RootPath);
            if (state.IsRunning)
            {
                if (PendingBranchSwitchMessage.Length == 0)
                {
                    PendingBranchSwitchMessage = _stringHelper.Format("ReferenceSwitchPending", branchName, state.RunningOperationName);
                }
            }
            BranchSwitchFailureMessage = string.Empty;
            try
            {
                return await _branchPresenter.SwitchAsync(repository, branchName, _stringHelper.Format("ReferenceSwitchOperationRunning", branchName), action => RunBranchChangeCoreAsync(action, successMessage, branchName, repository, bindingVersion));
            }
            catch (Exception exception)
            {
                bool mutationSucceeded = false;
                Exception error = exception;
                if (exception is GitException gitException)
                {
                    if (gitException.ErrorCode == GitCommitActionService.StateReadFailedCode)
                    {
                        mutationSucceeded = true;
                        error = gitException.InnerException ?? gitException;
                        ReferenceRefreshRequired?.Invoke(repository.RootPath);
                    }
                }
                if (IsCurrentRepository(repository.RootPath) == false)
                {
                    return mutationSucceeded;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return mutationSucceeded;
                }
                if (mutationSucceeded)
                {
                    ReportBranchReadFailure(successMessage, error);
                    return true;
                }
                BranchSwitchFailureMessage = _stringHelper.Format("ReferenceSwitchFailed", branchName, CurrentBranchDisplay, _errorLocalizer.GetDisplayMessage(error));
                StatusMessage = BranchSwitchFailureMessage;
                return false;
            }
            finally
            {
                if (IsCurrentRepository(repository.RootPath))
                {
                    if (bindingVersion == _referenceBindingVersion)
                    {
                        if (_branchChangeInProgress == false)
                        {
                            PendingBranchSwitchMessage = string.Empty;
                        }
                    }
                }
            }
        }
        private bool IsCurrentRepository(string repositoryRoot)
        {
            if (_repository == null)
            {
                return false;
            }
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(_repository.RootPath, repositoryRoot, comparison);
        }

        public bool IsRemoteDefaultBranch(GitRemoteBranch branch)
        {
            if (branch == null)
            {
                return false;
            }
            foreach (GitRemote remote in _remotes)
            {
                if (remote.Name != branch.RemoteName)
                {
                    continue;
                }
                return remote.DefaultBranch == branch.Name;
            }
            return false;
        }

        public async Task<bool> DeleteLocalBranchAsync(string repositoryRoot, GitLocalBranch branch)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return false;
            }
            if (branch == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchBranchRequired");
                return false;
            }

            GitRepository repository = _repository;
            return await QueueBranchDeletionAsync(repository,
                _stringHelper.Format("ReferenceLocalBranchDeleted", branch.Name),
                applyResult => _mutationPresenter.DeleteLocalBranchAsync(repository, branch,
                    _stringHelper.Format("ReferenceDeletingBranch", branch.Name), applyResult));
        }

        public async Task<bool> DeleteRemoteBranchAsync(string repositoryRoot, GitRemoteBranch branch)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return false;
            }
            if (branch == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceRemoteBranchRequired");
                return false;
            }

            GitRepository repository = _repository;
            return await QueueBranchDeletionAsync(repository,
                _stringHelper.Format("ReferenceRemoteBranchDeleted", branch.FullName),
                applyResult => _mutationPresenter.DeleteRemoteBranchAsync(repository, branch,
                    _stringHelper.Format("ReferenceDeletingBranch", branch.FullName), applyResult));
        }

        private async Task<bool> QueueBranchDeletionAsync(GitRepository repository, string successMessage,
            Func<Func<Task<bool>>, Task<bool>> execute, string refreshFailureKey = "ReferenceBranchDeleteRefreshFailed")
        {
            int bindingVersion = _referenceBindingVersion;
            int request = ++_referenceMutationRequest;
            bool mutationSucceeded = false;
            bool snapshotPublished = false;
            Exception readError = null;
            try
            {
                bool succeeded = await execute(async () =>
                {
                    mutationSucceeded = true;
                    try
                    {
                        if (IsCurrentRepository(repository.RootPath) == false)
                        {
                            return true;
                        }
                        if (bindingVersion != _referenceBindingVersion)
                        {
                            return true;
                        }
                        if (request != _referenceMutationRequest)
                        {
                            return true;
                        }
                        Task<bool> refresh = RefreshCoreAsync();
                        int snapshotRequest = _snapshotPresenter.RequestVersion;
                        bool refreshed = await refresh;
                        if (IsCurrentRepository(repository.RootPath) == false)
                        {
                            return true;
                        }
                        if (bindingVersion != _referenceBindingVersion)
                        {
                            return true;
                        }
                        if (request != _referenceMutationRequest)
                        {
                            return true;
                        }
                        if (snapshotRequest != _snapshotPresenter.RequestVersion)
                        {
                            return true;
                        }
                        if (refreshed)
                        {
                            ReportActionCompleted(successMessage);
                            RepositoryChanged?.Invoke(_repository);
                            snapshotPublished = true;
                        }
                        else
                        {
                            ReportActionRefreshFailed(successMessage, _stringHelper.Format(refreshFailureKey, successMessage, StatusMessage));
                        }
                        return true;
                    }
                    catch (Exception exception)
                    {
                        readError = exception;
                        return true;
                    }
                });
                if (readError != null)
                {
                    ExceptionDispatchInfo.Capture(readError).Throw();
                }
                return succeeded;
            }
            catch (Exception exception)
            {
                if (IsCurrentRepository(repository.RootPath) == false)
                {
                    return mutationSucceeded;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return mutationSucceeded;
                }
                if (request != _referenceMutationRequest)
                {
                    return mutationSucceeded;
                }
                if (mutationSucceeded)
                {
                    ReportActionRefreshFailed(successMessage, _stringHelper.Format(refreshFailureKey, successMessage, _errorLocalizer.GetDisplayMessage(exception)));
                    return true;
                }
                Task<bool> refresh = RefreshCoreAsync();
                int snapshotRequest = _snapshotPresenter.RequestVersion;
                try
                {
                    await refresh;
                }
                catch (Exception)
                {
                    // Keep the original mutation error when the recovery read also fails.
                }
                if (IsCurrentRepository(repository.RootPath) == false)
                {
                    return false;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return false;
                }
                if (request != _referenceMutationRequest)
                {
                    return false;
                }
                if (snapshotRequest != _snapshotPresenter.RequestVersion)
                {
                    return false;
                }
                SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(exception));
                return false;
            }
            finally
            {
                if (mutationSucceeded)
                {
                    if (snapshotPublished == false)
                    {
                        ReferenceRefreshRequired?.Invoke(repository.RootPath);
                    }
                }
            }
        }

        public async Task<GitRemoteTagDeletionPreview> GetRemoteTagDeletionPreviewAsync(string repositoryRoot, GitTag tag,
            string remoteName, CancellationToken cancellationToken = default)
        {
            if (_repository == null)
            {
                throw new GitException("ReferenceSwitchRepositoryRequired", null, Array.Empty<object>());
            }
            if (IsCurrentRepository(repositoryRoot) == false)
            {
                throw new GitException("ReferenceSwitchMenuRepositoryChanged", null, Array.Empty<object>());
            }
            GitRepository repository = _repository;
            GitRemoteTagDeletionPreview preview = await _mutationPresenter.GetRemoteTagDeletionPreviewAsync(repository, tag, remoteName, cancellationToken);
            if (_repository != repository)
            {
                throw new GitException("ReferenceSwitchMenuRepositoryChanged", null, Array.Empty<object>());
            }
            return preview;
        }

        public Task<bool> DeleteLocalTagAsync(string repositoryRoot, GitTag tag, string operationName, string successMessage)
        {
            return RunTagDeletionAsync(repositoryRoot, successMessage,
                (repository, applyResult) => _mutationPresenter.DeleteLocalTagAsync(repository, tag, operationName, applyResult));
        }

        public Task<IReadOnlyList<GitTag>> GetTagPushCandidatesAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken = default)
        {
            return _snapshotPresenter.GetTagPushCandidatesAsync(repository, remoteName, null, cancellationToken);
        }

        internal Task<IReadOnlyList<GitTag>> GetTagPushCandidatesAsync(GitRepository repository, string remoteName, GitTag selectedTag, CancellationToken cancellationToken)
        {
            return _snapshotPresenter.GetTagPushCandidatesAsync(repository, remoteName, selectedTag, cancellationToken);
        }

        public async Task<LocalizedText> PushTagAsync(GitRepository repository, GitTag tag, string remoteName)
        {
            if (repository == null)
            {
                return new LocalizedText("ReferenceSwitchRepositoryRequired");
            }
            string repositoryRoot = repository.RootPath;
            if (_repository == null)
            {
                return new LocalizedText("ReferenceSwitchRepositoryRequired");
            }
            if (IsCurrentRepository(repositoryRoot) == false)
            {
                return new LocalizedText("ReferenceSwitchMenuRepositoryChanged");
            }
            if (tag == null)
            {
                return new LocalizedText("ReferenceNoTags");
            }
            int bindingVersion = _referenceBindingVersion;
            int requestVersion = ++_referenceMutationRequest;
            LocalizedText result;
            LocalizedText failure = null;
            LocalizedText refreshFailure = null;
            try
            {
                bool pushed = await _mutationPresenter.PushTagAsync(repository, tag, remoteName, _stringHelper.Format("TagPushProgress", tag.Name, remoteName));
                result = new LocalizedText("TagPushAlreadyPresent", tag.Name, remoteName);
                if (pushed == true)
                {
                    result = new LocalizedText("TagPushSucceeded", tag.Name, remoteName);
                }
            }
            catch (Exception exception)
            {
                result = new LocalizedText(exception);
                failure = result;
            }
            if (failure == null)
            {
                try
                {
                    TagPushCompleted?.Invoke(repository, remoteName);
                }
                catch (Exception exception)
                {
                    refreshFailure = new LocalizedText("TagPushCandidatesRefreshFailed", result, new LocalizedText(exception));
                }
            }
            if (IsCurrentRepository(repositoryRoot) == false)
            {
                return failure;
            }
            if (bindingVersion != _referenceBindingVersion)
            {
                return failure;
            }
            if (requestVersion != _referenceMutationRequest)
            {
                return failure;
            }
            if (failure == null)
            {
                StatusMessage = string.Empty;
                TagPushReported?.Invoke(result, refreshFailure);
                return null;
            }
            StatusMessage = failure.GetText(_stringHelper);
            _tagPushStatus = failure;
            _statusFailure = failure;
            return failure;
        }

        public Task<bool> DeleteRemoteTagAsync(string repositoryRoot, GitRemoteTagDeletionPreview preview, string operationName, string successMessage)
        {
            return RunTagDeletionAsync(repositoryRoot, successMessage,
                (repository, applyResult) => _mutationPresenter.DeleteRemoteTagAsync(repository, preview, operationName, applyResult));
        }

        private Task<bool> RunTagDeletionAsync(string repositoryRoot, string successMessage,
            Func<GitRepository, Func<Task<bool>>, Task<bool>> execute)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return Task.FromResult(false);
            }
            GitRepository repository = _repository;
            return QueueBranchDeletionAsync(repository, successMessage,
                applyResult => execute(repository, applyResult), "TagDeleteRefreshFailed");
        }

        public Task<bool> RenameLocalBranchAsync(GitReferenceRenameRequest request, string operationName,
            Func<GitReferenceRenameResult, string> describeResult, Func<string, string, string> describeRefreshFailure)
        {
            return RunReferenceRenameAsync(request, describeResult, describeRefreshFailure,
                (repository, applyResult) => _mutationPresenter.RenameLocalBranchAsync(repository, request, operationName, applyResult));
        }

        public Task<bool> RenameLocalTagAsync(GitReferenceRenameRequest request, string operationName,
            Func<GitReferenceRenameResult, string> describeResult, Func<string, string, string> describeRefreshFailure)
        {
            return RunReferenceRenameAsync(request, describeResult, describeRefreshFailure,
                (repository, applyResult) => _mutationPresenter.RenameLocalTagAsync(repository, request, operationName, applyResult));
        }

        private async Task<bool> RunReferenceRenameAsync(GitReferenceRenameRequest request,
            Func<GitReferenceRenameResult, string> describeResult, Func<string, string, string> describeRefreshFailure,
            Func<GitRepository, Func<GitReferenceRenameResult, Task<bool>>, Task<bool>> execute)
        {
            if (CanRunMenuAction(request.RepositoryRoot) == false)
            {
                return false;
            }
            GitRepository repository = _repository;
            int bindingVersion = _referenceBindingVersion;
            int operation = ++_referenceMutationRequest;
            GitReferenceRenameResult completed = null;
            bool snapshotPublished = false;
            Exception readError = null;
            try
            {
                bool succeeded = await execute(repository, async result =>
                {
                    completed = result;
                    try
                    {
                        if (IsCurrentRepository(request.RepositoryRoot) == false)
                        {
                            return true;
                        }
                        if (bindingVersion != _referenceBindingVersion)
                        {
                            return true;
                        }
                        if (operation != _referenceMutationRequest)
                        {
                            return true;
                        }
                        string message = describeResult(result);
                        if (result.ReadError != null)
                        {
                            ReportActionRefreshFailed(message, describeRefreshFailure(message, _errorLocalizer.GetDisplayMessage(result.ReadError)));
                            return true;
                        }
                        _repository = result.Repository;
                        Task<bool> refresh = RefreshCoreAsync();
                        int snapshotRequest = _snapshotPresenter.RequestVersion;
                        bool refreshed = await refresh;
                        if (IsCurrentRepository(request.RepositoryRoot) == false)
                        {
                            return true;
                        }
                        if (bindingVersion != _referenceBindingVersion)
                        {
                            return true;
                        }
                        if (operation != _referenceMutationRequest)
                        {
                            return true;
                        }
                        if (snapshotRequest != _snapshotPresenter.RequestVersion)
                        {
                            return true;
                        }
                        if (refreshed)
                        {
                            ReportActionCompleted(message);
                            RepositoryChanged?.Invoke(_repository);
                            snapshotPublished = true;
                        }
                        else
                        {
                            ReportActionRefreshFailed(message, describeRefreshFailure(message, StatusMessage));
                        }
                        return true;
                    }
                    catch (Exception exception)
                    {
                        readError = exception;
                        return true;
                    }
                });
                if (readError != null)
                {
                    ExceptionDispatchInfo.Capture(readError).Throw();
                }
                return succeeded;
            }
            catch (Exception exception)
            {
                if (IsCurrentRepository(request.RepositoryRoot) == false)
                {
                    return completed != null;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return completed != null;
                }
                if (operation != _referenceMutationRequest)
                {
                    return completed != null;
                }
                if (completed != null)
                {
                    string message = describeResult(completed);
                    ReportActionRefreshFailed(message, describeRefreshFailure(message, _errorLocalizer.GetDisplayMessage(exception)));
                    return true;
                }
                Task<bool> refresh = RefreshCoreAsync();
                int snapshotRequest = _snapshotPresenter.RequestVersion;
                try
                {
                    await refresh;
                }
                catch (Exception)
                {
                    // Keep the original mutation error when the recovery read also fails.
                }
                if (IsCurrentRepository(request.RepositoryRoot) == false)
                {
                    return false;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return false;
                }
                if (operation != _referenceMutationRequest)
                {
                    return false;
                }
                if (snapshotRequest != _snapshotPresenter.RequestVersion)
                {
                    return false;
                }
                SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(exception));
                return false;
            }
            finally
            {
                if (completed != null)
                {
                    if (completed.Changed)
                    {
                        if (snapshotPublished == false)
                        {
                            ReferenceRefreshRequired?.Invoke(request.RepositoryRoot);
                        }
                    }
                }
            }
        }

        public async Task<bool> CreateFromBranchAsync(string repositoryRoot, GitLocalBranch branch, string newName)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return false;
            }
            if (branch == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSourceBranchRequired");
                return false;
            }
            return await RunBranchChangeAsync(
                (requested, operationName, runAndApply) => _mutationPresenter.CreateFromBranchAsync(requested, branch, newName, operationName, runAndApply),
                _stringHelper.Format("ReferenceBranchCreated", newName), newName);
        }

        public async Task<bool> TrackMenuRemoteAsync(string repositoryRoot, GitRemoteBranch branch, string localName)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return false;
            }
            if (branch == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceRemoteBranchRequired");
                return false;
            }
            GitRepository repository = _repository;
            int request = _snapshotPresenter.RequestVersion;
            try
            {
                IReadOnlyList<GitLocalBranch> localBranches = await _referenceService.GetLocalBranchesAsync(repository);
                if (request != _snapshotPresenter.RequestVersion)
                {
                    return false;
                }
                if (_repository != repository)
                {
                    return false;
                }
                foreach (GitLocalBranch localBranch in localBranches)
                {
                    if (localBranch.Name != localName)
                    {
                        continue;
                    }
                    StatusMessage = _stringHelper.Format("RemoteCheckoutExistingLocal", localName);
                    return false;
                }
            }
            catch (Exception exception)
            {
                if (request == _snapshotPresenter.RequestVersion)
                {
                    SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(exception));
                }
                return false;
            }
            return await RunBranchChangeAsync(
                (requested, operationName, runAndApply) => _mutationPresenter.TrackRemoteAsync(requested, branch, localName, operationName, runAndApply),
                _stringHelper.Format("ReferenceRemoteTrackingSwitched", branch.FullName, localName), localName);
        }

        public async Task<bool> PrepareRemoteBranchCheckoutAsync(string repositoryRoot, GitRemoteBranch branch)
        {
            _remoteCheckoutWarning = string.Empty;
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return false;
            }
            if (branch == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceRemoteBranchRequired");
                return false;
            }
            BranchSwitchFailureMessage = string.Empty;
            GitRepository repository = _repository;
            int request = _snapshotPresenter.RequestVersion;
            using CancellationTokenSource cancellation = new();
            _snapshotPresenter.TrackExternal(cancellation);
            IsBusy = true;
            try
            {
                IReadOnlyList<GitLocalBranch> localBranches = await _referenceService.GetLocalBranchesAsync(repository, cancellation.Token);
                if (request != _snapshotPresenter.RequestVersion)
                {
                    return false;
                }
                if (_repository != repository)
                {
                    return false;
                }

                GitLocalBranch trackingBranch = null;
                int trackingCount = 0;
                bool nameExists = false;
                string trackingNames = string.Empty;
                string upstreamRemoteRef = $"refs/heads/{branch.Name}";
                foreach (GitLocalBranch localBranch in localBranches)
                {
                    if (localBranch.Name == branch.Name)
                    {
                        nameExists = true;
                    }
                    if (localBranch.UpstreamRemoteName != branch.RemoteName)
                    {
                        continue;
                    }
                    if (localBranch.UpstreamRemoteRef != upstreamRemoteRef)
                    {
                        continue;
                    }
                    trackingBranch = localBranch;
                    trackingCount++;
                    if (trackingNames.Length > 0)
                    {
                        trackingNames += ", ";
                    }
                    trackingNames += localBranch.Name;
                }
                if (trackingCount > 1)
                {
                    StatusMessage = _stringHelper.Format("RemoteCheckoutMultipleTracking", branch.FullName, trackingNames);
                    BranchSwitchFailureMessage = StatusMessage;
                    return false;
                }
                if (trackingBranch != null)
                {
                    bool canTreatAsCurrent = trackingBranch.IsCurrent;
                    GitOperationQueueState queueState = _branchPresenter.GetQueueState(repository.RootPath);
                    if (queueState.IsRunning)
                    {
                        canTreatAsCurrent = false;
                    }
                    if (queueState.PendingCount > 0)
                    {
                        canTreatAsCurrent = false;
                    }
                    if (canTreatAsCurrent)
                    {
                        StatusMessage = _stringHelper.Format("RemoteCheckoutAlreadyCurrent", trackingBranch.Name);
                        return false;
                    }
                    await QueueBranchSwitchAsync(repository, trackingBranch.Name,
                        _stringHelper.Format("ReferenceRemoteTrackingSwitched", branch.FullName, trackingBranch.Name));
                    return false;
                }
                if (nameExists)
                {
                    _remoteCheckoutWarning = _stringHelper.Format("RemoteCheckoutExistingLocal", branch.Name);
                }
                return true;
            }
            catch (Exception exception)
            {
                if (request == _snapshotPresenter.RequestVersion)
                {
                    StatusMessage = _stringHelper.Format("ReferenceRemoteCheckoutFailed", branch.FullName, CurrentBranchDisplay, _errorLocalizer.GetDisplayMessage(exception));
                    BranchSwitchFailureMessage = StatusMessage;
                }
                return false;
            }
            finally
            {
                _snapshotPresenter.ReleaseExternal(cancellation);
                if (request == _snapshotPresenter.RequestVersion)
                {
                    IsBusy = false;
                }
            }
        }

        private bool CanRunMenuAction(string repositoryRoot)
        {
            if (_repository == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
                BranchSwitchFailureMessage = StatusMessage;
                return false;
            }
            StringComparison pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(_repository.RootPath, repositoryRoot, pathComparison) == false)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchMenuRepositoryChanged");
                BranchSwitchFailureMessage = StatusMessage;
                return false;
            }
            return true;
        }

        public void OpenPullRequest(string repositoryRoot, GitLocalBranch localBranch, GitRemoteBranch remoteBranch)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return;
            }
            try
            {
                GitRemote remote;
                string sourceBranch;
                if (remoteBranch != null)
                {
                    remote = _remotes.FirstOrDefault(item => item.Name == remoteBranch.RemoteName);
                    sourceBranch = remoteBranch.Name;
                }
                else
                {
                    ResolveLocalPullRequestSource(localBranch, out remote, out sourceBranch);
                }
                if (remote == null)
                {
                    throw new GitException("PullRequestRemoteMissing", null, Array.Empty<object>());
                }
                _pullRequestLauncher.Open(remote, sourceBranch);
                StatusMessage = _stringHelper.Format("PullRequestPageOpened", sourceBranch);
            }
            catch (Exception exception)
            {
                SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(exception));
            }
        }

        private void ResolveLocalPullRequestSource(GitLocalBranch branch, out GitRemote remote, out string sourceBranch)
        {
            if (branch == null)
            {
                throw new GitException("ReferenceSourceBranchRequired", null, Array.Empty<object>());
            }
            remote = null;
            sourceBranch = branch.Name;
            if (branch.UpstreamRemoteName.Length > 0 && branch.UpstreamRemoteRef.StartsWith("refs/heads/", StringComparison.Ordinal) == true)
            {
                remote = _remotes.FirstOrDefault(item => item.Name == branch.UpstreamRemoteName);
                string upstreamBranch = branch.UpstreamRemoteRef["refs/heads/".Length..];
                sourceBranch = upstreamBranch;
                if (remote?.Branches.Any(item => item.Name == upstreamBranch) == true)
                {
                    return;
                }
                throw new GitException("PullRequestPushRequired", null, branch.Name);
            }

            List<GitRemote> candidates = _remotes.Where(item => item.Branches.Any(remoteBranch => remoteBranch.Name == branch.Name && remoteBranch.CommitHash == branch.CommitHash)).ToList();
            if (candidates.Count == 1)
            {
                remote = candidates[0];
                return;
            }
            GitRemote origin = candidates.FirstOrDefault(item => item.Name == "origin");
            if (origin != null)
            {
                remote = origin;
                return;
            }
            if (candidates.Count > 1)
            {
                throw new GitException("PullRequestRemoteAmbiguous", null, branch.Name);
            }
            throw new GitException("PullRequestPushRequired", null, branch.Name);
        }

        public void SelectTag(GitTag tag)
        {
            if (tag == null)
            {
                return;
            }
            if (string.IsNullOrEmpty(tag.CommitHash) == true)
            {
                StatusMessage = _stringHelper.Format("ReferenceTagNoCommit", tag.Name);
                return;
            }

            TagCommitSelected?.Invoke(tag.CommitHash);
            StatusMessage = _stringHelper.Format("ReferenceTagNavigate", tag.Name);
        }

        public void OpenStashes()
        {
            StashesRequested?.Invoke();
        }

        public void SelectStash(GitStashEntry stash)
        {
            if (stash != null)
            {
                StashSelected?.Invoke(stash.CommitHash);
            }
        }

        public async Task<bool> CreateBranchFromSectionAsync(string repositoryRoot, string name)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return false;
            }
            return await RunBranchChangeAsync(
                (requested, operationName, runAndApply) => _mutationPresenter.CreateBranchAsync(requested, name, operationName, runAndApply),
                _stringHelper.Format("ReferenceBranchCreatedAndSwitched", name), name);
        }

        public async Task<bool> CreateTagFromSectionAsync(string repositoryRoot, string name)
        {
            if (CanRunMenuAction(repositoryRoot) == false)
            {
                return false;
            }

            GitRepository repository = _repository;
            string operationName = $"{_stringHelper.GetString("ReferenceCreateTag")} {name}";
            string success = _stringHelper.Format("ReferenceLocalTagCreated", name.Trim());
            return await QueueBranchDeletionAsync(repository, success,
                applyResult => _mutationPresenter.CreateTagAsync(repository, name, operationName, applyResult),
                "ReferenceTagRefreshFailed");
        }

        private async Task<bool> RunBranchChangeAsync(Func<GitRepository, string, ReferenceBranchRunner, Task<bool>> execute,
            string successMessage, string targetBranch)
        {
            GitRepository requestedRepository = _repository;
            int bindingVersion = _referenceBindingVersion;
            if (requestedRepository == null)
            {
                StatusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
                BranchSwitchFailureMessage = StatusMessage;
                return false;
            }
            try
            {
                string operationName = _stringHelper.Format("ReferenceSwitchOperationRunning", targetBranch);
                return await execute(requestedRepository, operationName,
                    action => RunBranchChangeCoreAsync(action, successMessage, targetBranch, requestedRepository, bindingVersion));
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception exception)
            {
                bool mutationSucceeded = false;
                Exception error = exception;
                if (exception is GitException gitException)
                {
                    if (gitException.ErrorCode == GitCommitActionService.StateReadFailedCode)
                    {
                        mutationSucceeded = true;
                        error = gitException.InnerException ?? gitException;
                        ReferenceRefreshRequired?.Invoke(requestedRepository.RootPath);
                    }
                }
                if (IsCurrentRepository(requestedRepository.RootPath) == false)
                {
                    return mutationSucceeded;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return mutationSucceeded;
                }
                if (mutationSucceeded)
                {
                    ReportBranchReadFailure(successMessage, error);
                    return true;
                }
                BranchSwitchFailureMessage = _stringHelper.Format("ReferenceSwitchFailed", targetBranch, CurrentBranchDisplay, _errorLocalizer.GetDisplayMessage(error));
                StatusMessage = BranchSwitchFailureMessage;
                return false;
            }
        }

        private async Task<bool> RunBranchChangeCoreAsync(Func<Task<GitRepository>> action, string successMessage, string targetBranch,
            GitRepository original, int bindingVersion)
        {
            if (IsCurrentRepository(original.RootPath) == false)
            {
                await action();
                ReferenceRefreshRequired?.Invoke(original.RootPath);
                return true;
            }
            if (bindingVersion != _referenceBindingVersion)
            {
                await action();
                ReferenceRefreshRequired?.Invoke(original.RootPath);
                return true;
            }
            if (_branchChangeInProgress)
            {
                StatusMessage = _stringHelper.Format("ReferenceSwitchOperationBusy", targetBranch, CurrentBranchDisplay);
                BranchSwitchFailureMessage = StatusMessage;
                return false;
            }

            StringComparison pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            int operation = ++_branchChangeVersion;
            bool mutationSucceeded = false;
            bool snapshotPublished = false;
            _branchChangeInProgress = true;
            _branchChangeTarget = targetBranch;
            _snapshotPresenter.Invalidate();
            IsBusy = true;
            BranchSwitchFailureMessage = string.Empty;
            StatusMessage = _stringHelper.Format("ReferenceSwitchOperationRunning", targetBranch);
            try
            {
                GitRepository updated = await action();
                mutationSucceeded = true;
                if (operation != _branchChangeVersion)
                {
                    return true;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return true;
                }
                if (_repository == null)
                {
                    return true;
                }
                if (string.Equals(_repository.RootPath, original.RootPath, pathComparison) == false)
                {
                    return true;
                }
                _repository = updated;
                Task<bool> refresh = RefreshCoreAsync();
                int snapshotRequest = _snapshotPresenter.RequestVersion;
                bool refreshed = await refresh;
                if (operation != _branchChangeVersion)
                {
                    return true;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return true;
                }
                if (_repository == null)
                {
                    return true;
                }
                if (string.Equals(_repository.RootPath, original.RootPath, pathComparison) == false)
                {
                    return true;
                }
                if (snapshotRequest != _snapshotPresenter.RequestVersion)
                {
                    return true;
                }
                if (refreshed == true)
                {
                    BranchSwitchFailureMessage = string.Empty;
                    ReportActionCompleted(successMessage);
                    RepositoryChanged?.Invoke(_repository);
                    snapshotPublished = true;
                }
                else
                {
                    ReportActionRefreshFailed(successMessage, _stringHelper.Format("ReferenceSwitchRefreshFailed", targetBranch, StatusMessage));
                }
                return true;
            }
            catch (Exception exception)
            {
                Exception error = exception;
                if (exception is GitException gitException)
                {
                    if (gitException.ErrorCode == GitCommitActionService.StateReadFailedCode)
                    {
                        mutationSucceeded = true;
                        error = gitException.InnerException ?? gitException;
                    }
                }
                if (operation != _branchChangeVersion)
                {
                    return mutationSucceeded;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return mutationSucceeded;
                }
                if (_repository == null)
                {
                    return mutationSucceeded;
                }
                if (string.Equals(_repository.RootPath, original.RootPath, pathComparison) == false)
                {
                    return mutationSucceeded;
                }
                if (mutationSucceeded)
                {
                    ReportBranchReadFailure(successMessage, error);
                    return true;
                }
                Task<bool> refresh = RefreshCoreAsync();
                int snapshotRequest = _snapshotPresenter.RequestVersion;
                bool refreshed = await refresh;
                if (operation != _branchChangeVersion)
                {
                    return false;
                }
                if (bindingVersion != _referenceBindingVersion)
                {
                    return false;
                }
                if (_repository == null)
                {
                    return false;
                }
                if (string.Equals(_repository.RootPath, original.RootPath, pathComparison) == false)
                {
                    return false;
                }
                if (snapshotRequest != _snapshotPresenter.RequestVersion)
                {
                    return false;
                }
                string currentBranch = CurrentBranchDisplay;
                if (refreshed == false)
                {
                    currentBranch = _stringHelper.GetString("ReferenceSwitchCurrentUnknown");
                }
                BranchSwitchFailureMessage = _stringHelper.Format("ReferenceSwitchFailed", targetBranch, currentBranch, _errorLocalizer.GetDisplayMessage(error));
                StatusMessage = BranchSwitchFailureMessage;
                return false;
            }
            finally
            {
                if (operation == _branchChangeVersion)
                {
                    _branchChangeInProgress = false;
                    _branchChangeTarget = null;
                    IsBusy = _snapshotPresenter.HasActiveLoad;
                }
                if (mutationSucceeded)
                {
                    if (snapshotPublished == false)
                    {
                        ReferenceRefreshRequired?.Invoke(original.RootPath);
                    }
                }
            }
        }

        private void OpenTerminal()
        {
            try
            {
                _terminalLauncher.Open(_repository);
                StatusMessage = _stringHelper.Format("ReferenceTerminalOpened", _repository.RootPath);
            }
            catch (Exception exception)
            {
                SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(exception));
            }
        }

        private void OpenFolder()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }
            if (IsBusy == true)
            {
                return;
            }
            try
            {
                _folderLauncher.Open(repository);
                StatusMessage = _stringHelper.Format("ReferenceFolderOpened", repository.RootPath);
            }
            catch (Exception exception)
            {
                SetFailureStatusMessage(_errorLocalizer.GetDisplayMessage(exception));
            }
        }

        private void ClearItems()
        {
            _branches.Clear();
            _remotes.Clear();
            _tags.Clear();
            _submodules.Clear();
            _treeRoots.Clear();
            SelectedTreeNode = null;
            CurrentBranch = string.Empty;
            NotifyEmptyStates();
        }

        private void BuildTree(string selectedKey)
        {
            _treeRoots.Clear();
            SelectedTreeNode = null;
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }

            Dictionary<string, bool> expanded = GetExpansionStates(repository);
            string branchesHeading = ReferenceText("ReferenceBranchesHeading");
            ReferenceTreeNode branches = CreateTreeNode(expanded, "branches", branchesHeading, "⎇", branchesHeading, ReferenceTreeNodeKind.Section, null, false, true, true, ReferenceText("ReferenceCreateBranch"));
            if (_branches.Count == 0)
            {
                string emptyText = ReferenceText("ReferenceNoBranches");
                branches.Children.Add(CreateTreeNode(expanded, "branches:empty", emptyText, string.Empty, emptyText, ReferenceTreeNodeKind.Empty, null, false, false, false));
            }
            string currentBranchText = ReferenceText("ReferenceCurrentBranch");
            foreach (GitLocalBranch branch in _branches)
            {
                string icon = "○";
                if (branch.IsCurrent == true)
                {
                    icon = "●";
                }
                branches.Children.Add(CreateTreeNode(expanded, "branch:" + branch.Name, branch.Name, icon, $"{branch.Name}\n{branch.CommitHash}", ReferenceTreeNodeKind.Branch, branch, branch.IsCurrent, false, false, null, currentBranchText));
            }
            _treeRoots.Add(branches);

            string tagsHeading = ReferenceText("ReferenceTagsHeading");
            ReferenceTreeNode tags = CreateTreeNode(expanded, "tags", tagsHeading, "◇", tagsHeading, ReferenceTreeNodeKind.Section, null, false, false, true, ReferenceText("ReferenceCreateTag"));
            if (_tags.Count == 0)
            {
                string emptyText = ReferenceText("ReferenceNoTags");
                tags.Children.Add(CreateTreeNode(expanded, "tags:empty", emptyText, string.Empty, emptyText, ReferenceTreeNodeKind.Empty, null, false, false, false));
            }
            foreach (GitTag tag in _tags)
            {
                tags.Children.Add(CreateTreeNode(expanded, "tag:" + tag.Name, tag.Name, string.Empty, $"{tag.Name}\n{tag.CommitHash}", ReferenceTreeNodeKind.Tag, tag, false, false, false));
            }
            _treeRoots.Add(tags);

            string remotesHeading = ReferenceText("ReferenceRemotesHeading");
            ReferenceTreeNode remotes = CreateTreeNode(expanded, "remotes", remotesHeading, "☁", remotesHeading, ReferenceTreeNodeKind.Section, null, false, false, true);
            if (_remotes.Count == 0)
            {
                string emptyText = ReferenceText("ReferenceNoRemotes");
                remotes.Children.Add(CreateTreeNode(expanded, "remotes:empty", emptyText, string.Empty, emptyText, ReferenceTreeNodeKind.Empty, null, false, false, false));
            }
            foreach (GitRemote remote in _remotes)
            {
                ReferenceTreeNode remoteNode = CreateTreeNode(expanded, "remote:" + remote.Name, remote.Name, "⌁", $"{remote.Name}\n{remote.Url}", ReferenceTreeNodeKind.Remote, remote, false, false, true);
                if (remote.Branches.Count == 0)
                {
                    remoteNode.Children.Add(CreateTreeNode(expanded, "remote:empty:" + remote.Name, ReferenceText("ReferenceNoTrackingBranches"), string.Empty, remote.Name, ReferenceTreeNodeKind.Empty, null, false, false, false));
                }
                foreach (GitRemoteBranch branch in remote.Branches)
                {
                    remoteNode.Children.Add(CreateTreeNode(expanded, "remote-branch:" + branch.FullName, branch.Name, "○", $"{branch.FullName}\n{branch.CommitHash}", ReferenceTreeNodeKind.RemoteBranch, branch, false, false, false));
                }
                remotes.Children.Add(remoteNode);
            }
            _treeRoots.Add(remotes);

            _treeRoots.Add(CreateStashSection(expanded));

            if (_submodules.Count > 0)
            {
                string submodulesHeading = ReferenceText("ReferenceSubmodulesHeading");
                ReferenceTreeNode submodules = CreateTreeNode(expanded, "submodules", submodulesHeading, "▧", submodulesHeading, ReferenceTreeNodeKind.Section, null, false, false, true);
                foreach (GitSubmodule submodule in _submodules)
                {
                    string state = _stringHelper.GetString(submodule.State);
                    string tip = _stringHelper.Format("ReferenceSubmoduleTooltip", submodule.Path, state, submodule.Url, submodule.ExpectedCommit, submodule.CheckedOutCommit);
                    submodules.Children.Add(CreateTreeNode(expanded, "submodule:" + submodule.Path, submodule.Path, string.Empty, tip, ReferenceTreeNodeKind.Submodule, submodule, false, false, false));
                }
                _treeRoots.Add(submodules);
            }

            if (selectedKey != null)
            {
                foreach (ReferenceTreeNode section in _treeRoots)
                {
                    ReferenceTreeNode match = FindTreeNode(section, selectedKey);
                    if (match != null)
                    {
                        SelectedTreeNode = match;
                        break;
                    }
                }
            }
        }

        // The stash view is opened from this section, so it stays available when the references cannot be read.
        private void ShowStashSection()
        {
            if (_treeRoots.Any(root => root.IsStashSection == true) == true)
            {
                return;
            }
            _treeRoots.Add(CreateStashSection(GetExpansionStates(_repository)));
        }

        private ReferenceTreeNode CreateStashSection(Dictionary<string, bool> expanded)
        {
            string heading = ReferenceText("StashesHeading");
            ReferenceTreeNode stashes = CreateTreeNode(expanded, "stashes", heading, "▣", heading, ReferenceTreeNodeKind.Section, null, false, false, true);
            AddStashNodes(stashes, expanded);
            return stashes;
        }

        // Replaces only the stash rows so that branches, tags and their selection stay untouched.
        // While the references are being read there is no section yet; it is added with the rows when that read ends.
        private void RefreshStashNodes()
        {
            OnPropertyChanged(nameof(HasStashes));
            OnPropertyChanged(nameof(HasNoStashes));
            ReferenceTreeNode stashes = _treeRoots.FirstOrDefault(root => root.IsStashSection == true);
            if (stashes == null)
            {
                return;
            }

            string selectedKey = null;
            if (stashes.Children.Contains(SelectedTreeNode) == true)
            {
                selectedKey = SelectedTreeNode.Key;
                SelectedTreeNode = null;
            }
            stashes.Children.Clear();
            AddStashNodes(stashes, GetExpansionStates(_repository));
            if (selectedKey != null)
            {
                SelectedTreeNode = FindTreeNode(stashes, selectedKey);
            }
        }

        private void AddStashNodes(ReferenceTreeNode stashes, Dictionary<string, bool> expanded)
        {
            if (HasNoStashes == true)
            {
                string emptyText = ReferenceText("NoStashes");
                stashes.Children.Add(CreateTreeNode(expanded, "stashes:empty", emptyText, string.Empty, emptyText, ReferenceTreeNodeKind.Empty, null, false, false, false));
            }
            foreach (GitStashEntry stash in Stashes)
            {
                stashes.Children.Add(CreateTreeNode(expanded, "stash:" + stash.CommitHash, stash.DisplayText, string.Empty, $"{stash.DisplayText}\n{stash.CommitHash}", ReferenceTreeNodeKind.Stash, stash, false, false, false));
            }
        }

        private Dictionary<string, bool> GetExpansionStates(GitRepository repository)
        {
            if (_expansionByRepository.TryGetValue(repository.RootPath, out Dictionary<string, bool> expanded) == false)
            {
                expanded = new Dictionary<string, bool>(StringComparer.Ordinal);
                _expansionByRepository.Add(repository.RootPath, expanded);
            }
            return expanded;
        }

        public override void RefreshLocalization()
        {
            if (_tagPushStatus != null)
            {
                LocalizedText status = _tagPushStatus;
                object failure = _statusFailure;
                StatusMessage = status.GetText(_stringHelper);
                _tagPushStatus = status;
                _statusFailure = failure;
            }
            else
            {
                if (_repository == null)
                {
                    StatusMessage = _stringHelper.GetString("ReferenceSwitchRepositoryRequired");
                }
            }
            foreach (ReferenceTreeNode root in _treeRoots)
            {
                RefreshTreeLocalization(root);
            }
            base.RefreshLocalization();
        }

        private void RefreshTreeLocalization(ReferenceTreeNode node)
        {
            string labelKey = string.Empty;
            string actionText = node.ActionText;
            switch (node.Key)
            {
                case "branches": labelKey = "ReferenceBranchesHeading"; actionText = ReferenceText("ReferenceCreateBranch"); break;
                case "tags": labelKey = "ReferenceTagsHeading"; actionText = ReferenceText("ReferenceCreateTag"); break;
                case "remotes": labelKey = "ReferenceRemotesHeading"; break;
                case "stashes": labelKey = "StashesHeading"; break;
                case "submodules": labelKey = "ReferenceSubmodulesHeading"; break;
                case "branches:empty": labelKey = "ReferenceNoBranches"; break;
                case "tags:empty": labelKey = "ReferenceNoTags"; break;
                case "remotes:empty": labelKey = "ReferenceNoRemotes"; break;
                case "stashes:empty": labelKey = "NoStashes"; break;
            }
            string label = node.Label;
            string toolTipText = node.ToolTipText;
            if (labelKey.Length > 0)
            {
                label = ReferenceText(labelKey);
                toolTipText = label;
            }
            if (node.Key.StartsWith("remote:empty:", StringComparison.Ordinal))
            {
                label = ReferenceText("ReferenceNoTrackingBranches");
            }
            if (node.Target is GitSubmodule submodule)
            {
                string state = _stringHelper.GetString(submodule.State);
                toolTipText = _stringHelper.Format("ReferenceSubmoduleTooltip", submodule.Path, state, submodule.Url, submodule.ExpectedCommit, submodule.CheckedOutCommit);
            }
            node.UpdateLocalization(label, toolTipText, actionText, ReferenceText("ReferenceCurrentBranch"));
            foreach (ReferenceTreeNode child in node.Children)
            {
                RefreshTreeLocalization(child);
            }
        }

        private static ReferenceTreeNode CreateTreeNode(Dictionary<string, bool> expanded, string key, string label, string icon, string toolTipText, ReferenceTreeNodeKind kind, object target, bool isCurrent, bool isBranchSection, bool defaultExpanded, string actionText = null, string currentBranchText = null)
        {
            bool isExpanded = defaultExpanded;
            if (expanded.TryGetValue(key, out bool saved) == true)
            {
                isExpanded = saved;
            }
            return new ReferenceTreeNode(key, label, icon, toolTipText, kind, target, isCurrent, isBranchSection, isExpanded,
                delegate(ReferenceTreeNode node, bool value) { expanded[node.Key] = value; }, actionText, currentBranchText);
        }

        private static ReferenceTreeNode FindTreeNode(ReferenceTreeNode parent, string key)
        {
            if (parent.Key == key)
            {
                return parent;
            }
            foreach (ReferenceTreeNode child in parent.Children)
            {
                ReferenceTreeNode match = FindTreeNode(child, key);
                if (match != null)
                {
                    return match;
                }
            }
            return null;
        }

        private void NotifyEmptyStates()
        {
            OnPropertyChanged(nameof(HasBranches));
            OnPropertyChanged(nameof(HasNoBranches));
            OnPropertyChanged(nameof(HasRemotes));
            OnPropertyChanged(nameof(HasNoRemotes));
            OnPropertyChanged(nameof(HasTags));
            OnPropertyChanged(nameof(HasNoTags));
            OnPropertyChanged(nameof(HasStashes));
            OnPropertyChanged(nameof(HasNoStashes));
            OnPropertyChanged(nameof(HasSubmodules));
        }

        private bool CanUseRepository()
        {
            if (_repository == null)
            {
                return false;
            }
            if (IsBusy)
            {
                return false;
            }
            return true;
        }

    }
}
