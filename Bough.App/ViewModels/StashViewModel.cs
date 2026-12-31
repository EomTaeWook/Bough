using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Bough.App.Commands;
using Bough.App.Interfaces;
using Bough.App.Localization;
using Bough.Core.Git;
using Bough.App.ViewModels.Models;
using Bough.Core.Git.Models;
using Bough.App.Internals;
using Bough.App.Presenters;

namespace Bough.App.ViewModels
{
    public class StashViewModel : ViewModelBase
    {
        private static readonly string[] _conflictErrorCodes = new string[] { "StashApplyConflict", "StashApplyResolveConflictsFirst" };
        private LocalizedText _statusTextLocalization;
        private LocalizedText _errorTextLocalization;
        private IReadOnlyList<LocalizedText> _mutationErrors = Array.Empty<LocalizedText>();
        private LocalizedText _previewError;
        private void SetLocalizedStatusText(LocalizedText text)
        {
            StatusText = text.GetText(_stringHelper);
            _statusTextLocalization = text;
            // The same result can come twice in a row, and the second one has to be shown too.
            OnPropertyChanged(nameof(StatusText));
        }

        private void SetLocalizedErrorText(LocalizedText text)
        {
            ErrorText = text.GetText(_stringHelper);
            _errorTextLocalization = text;
        }

        private readonly GitStashService _stashService;
        private readonly GitWorkingTreeService _workingTreeService;
        private readonly StashMutationPresenter _mutationPresenter;
        private readonly StashPreviewPresenter _previewPresenter;
        private readonly StringHelper _stringHelper;
        private readonly GitErrorLocalizer _errorLocalizer;
        private readonly ObservableCollection<GitStashEntry> _stashes;
        private readonly ObservableCollection<string> _previewFiles;
        private readonly ObservableCollection<string> _stashTargets;
        private readonly List<string> _submoduleChanges;
        private GitRepository _repository;
        private GitWorktreeStatus _workingStatus;
        private GitStashEntry _selectedStash;
        private GitStashEntry _pendingDrop;
        private string _stashMessage;
        private string _previewDiff;
        private bool _hasLargeDiff;
        private bool _canLoadLargeDiff;
        private string _errorText;
        private string _statusText;
        private string _firstConflictPath;
        private int _excludedUntrackedCount;
        private bool _includeUntracked;
        private bool _isBusy;
        private bool _isMutating;
        private int _requestVersion;
        private bool _hasLoadedList;
        private Task<IReadOnlyList<GitStashEntry>> _listRequest;

        public StashViewModel(GitStashService stashService, GitWorkingTreeService workingTreeService, GitOperationQueue operationQueue,
            StringHelper stringHelper, GitErrorLocalizer errorLocalizer)
        {
            if (stashService == null)
            {
                throw new ArgumentNullException(nameof(stashService));
            }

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

            _stashService = stashService;
            _workingTreeService = workingTreeService;
            _mutationPresenter = new StashMutationPresenter(stashService, workingTreeService, operationQueue);
            _previewPresenter = new StashPreviewPresenter(this, stashService);
            _stringHelper = stringHelper;
            _errorLocalizer = errorLocalizer;
            _stashes = [];
            _previewFiles = [];
            _stashTargets = [];
            _submoduleChanges = [];
            Stashes = new ReadOnlyObservableCollection<GitStashEntry>(_stashes);
            PreviewFiles = new ReadOnlyObservableCollection<string>(_previewFiles);
            StashTargets = new ReadOnlyObservableCollection<string>(_stashTargets);
            _stashMessage = string.Empty;
            _previewDiff = string.Empty;
            _errorText = string.Empty;
            _statusText = string.Empty;
            RefreshCommand = new AsyncRelayCommand(RefreshAsync, CanRefresh);
            RequestDropCommand = new RelayCommand(RequestDrop, CanUseSelected);
            CancelDropCommand = new RelayCommand(CancelDrop);
            OpenResolveCommand = new RelayCommand(OpenResolve, CanOpenResolve);
            LoadLargeDiffCommand = new RelayCommand(LoadLargeDiff);
        }

        public event Action<string> ResolveRequested;
        // Raised once after the whole list is applied or cleared, not once per entry.
        public event Action StashesChanged;

        public ReadOnlyObservableCollection<GitStashEntry> Stashes { get; }

        public ReadOnlyObservableCollection<string> PreviewFiles { get; }

        public ReadOnlyObservableCollection<string> StashTargets { get; }

        public AsyncRelayCommand RefreshCommand { get; }

        public RelayCommand RequestDropCommand { get; }

        public RelayCommand CancelDropCommand { get; }

        public RelayCommand OpenResolveCommand { get; }

        public RelayCommand LoadLargeDiffCommand { get; }

        internal StringHelper Strings { get { return _stringHelper; } }
        public override void RefreshLocalization()
        {
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(ErrorText));
            base.RefreshLocalization();
        }
        public string HeadingText { get { return _stringHelper.GetString("StashesHeading"); } }

        public string SaveHeadingText { get { return _stringHelper.GetString("CreateStashHeading"); } }

        public string MessageLabelText { get { return _stringHelper.GetString("StashMessageLabel"); } }

        public string IncludeUntrackedText { get { return _stringHelper.GetString("StashIncludeUntracked"); } }

        public string SaveButtonText { get { return _stringHelper.GetString("CreateStashButton"); } }

        public string ApplyButtonText { get { return _stringHelper.GetString("ApplyStashButton"); } }

        public string PopButtonText { get { return _stringHelper.GetString("PopStashButton"); } }

        public string RequestDropText { get { return _stringHelper.GetString("RequestDropStashButton"); } }

        public string ConfirmDropText { get { return _stringHelper.GetString("ConfirmDropStashButton"); } }

        public string CancelDropText { get { return _stringHelper.GetString("CancelDropStashButton"); } }

        public string RefreshText { get { return _stringHelper.GetString("RefreshButton"); } }

        public string EmptyText { get { return _stringHelper.GetString("NoStashes"); } }

        public string PreviewFilesHeadingText { get { return _stringHelper.GetString("StashChangedFiles"); } }

        public string PreviewDiffHeadingText { get { return _stringHelper.GetString("StashDiffHeading"); } }

        public string CopyText { get { return _stringHelper.GetString("HistoryCopy"); } }

        public string LargeDiffNoticeText
        {
            get
            {
                if (CanLoadLargeDiff == true)
                {
                    return _stringHelper.GetString("LargeDiffNotShown");
                }
                return _stringHelper.GetString("LargeDiffOverMaximum");
            }
        }

        public string LoadLargeDiffText { get { return _stringHelper.GetString("LoadLargeDiff"); } }

        public string OpenResolveText { get { return _stringHelper.GetString("OpenResolve"); } }

        public string TargetSummaryText
        {
            get
            {
                if (_stashTargets.Count == 0)
                {
                    return _stringHelper.GetString("StashNothingToSave");
                }
                return _stringHelper.Format("StashTargetSummary", _stashTargets.Count);
            }
        }

        // The changes that stay in the working tree after saving.
        public string RemainingChangesText
        {
            get
            {
                List<string> lines = [];
                if (_submoduleChanges.Count > 0)
                {
                    lines.Add(_stringHelper.Format("StashSubmodulesStay", string.Join(", ", _submoduleChanges)));
                }
                if (_excludedUntrackedCount > 0)
                {
                    lines.Add(_stringHelper.Format("StashUntrackedNotIncluded", _excludedUntrackedCount));
                }
                return string.Join(Environment.NewLine, lines);
            }
        }

        public bool HasRemainingChanges { get { return RemainingChangesText.Length > 0; } }

        public bool HasStashes { get { return _stashes.Count > 0; } }

        // An unread list is not an empty one.
        public bool HasNoStashes { get { return _hasLoadedList == true && _stashes.Count == 0; } }

        public bool HasError { get { return ErrorText.Length > 0; } }

        internal void DismissError() { ErrorText = string.Empty; }

        internal LocalizedText LastResult { get { return _statusTextLocalization; } }

        internal void AddWorkMessages(List<WorkMessage> messages)
        {
            if (_mutationErrors.Count > 0)
            {
                messages.Add(new WorkMessage(_mutationErrors, LocalizedText.Lines(_mutationErrors.ToArray())));
                return;
            }
            if (_errorTextLocalization != null)
            {
                messages.Add(new WorkMessage(_errorTextLocalization, _errorTextLocalization));
            }
        }

        public bool HasDropConfirmation { get { return _pendingDrop != null; } }

        public bool HasConflicts { get { return _firstConflictPath != null; } }

        public bool CanSaveStash { get { return CanSave(); } }

        public bool CanUseSelectedStash { get { return CanUseSelected(); } }

        public bool CanConfirmDropStash { get { return CanConfirmDrop(); } }

        public string DropConfirmationText
        {
            get
            {
                if (_pendingDrop == null)
                {
                    return string.Empty;
                }

                return _stringHelper.Format("StashDropConfirmation", _pendingDrop.Name, _pendingDrop.Message);
            }
        }

        public string StashMessage
        {
            get { return _stashMessage; }
            set { SetProperty(ref _stashMessage, value); }
        }

        public bool IncludeUntracked
        {
            get { return _includeUntracked; }
            set
            {
                if (SetProperty(ref _includeUntracked, value) == true)
                {
                    UpdateTargets();
                }
            }
        }

        public GitStashEntry SelectedStash
        {
            get { return _selectedStash; }
            set
            {
                if (SetProperty(ref _selectedStash, value) == false)
                {
                    return;
                }

                CancelDrop();
                _previewPresenter.Invalidate();
                _previewFiles.Clear();
                PreviewDiff = string.Empty;
                HasLargeDiff = false;
                NotifyCommandStates();
                if (value != null)
                {
                    _previewPresenter.Request(value, false);
                }
            }
        }

        public string PreviewDiff
        {
            get { return _previewDiff; }
            private set { SetProperty(ref _previewDiff, value); }
        }

        public bool HasLargeDiff
        {
            get { return _hasLargeDiff; }
            private set { SetProperty(ref _hasLargeDiff, value); }
        }

        public bool CanLoadLargeDiff
        {
            get { return _canLoadLargeDiff; }
            private set
            {
                if (SetProperty(ref _canLoadLargeDiff, value) == true)
                {
                    OnPropertyChanged(nameof(LargeDiffNoticeText));
                }
            }
        }

        public string ErrorText
        {
            get
            {
                if (_mutationErrors.Count > 0)
                {
                    return string.Join(Environment.NewLine, _mutationErrors.Select(error => error.GetText(_stringHelper)));
                }
                if (_errorTextLocalization != null)
                {
                    return _errorTextLocalization.GetText(_stringHelper);
                }
                return _errorText;
            }
            private set
            {
                _errorTextLocalization = null;
                _mutationErrors = Array.Empty<LocalizedText>();
                if (SetProperty(ref _errorText, value) == true)
                {
                    OnPropertyChanged(nameof(HasError));
                }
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

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (SetProperty(ref _isBusy, value) == true)
                {
                    NotifyCommandStates();
                }
            }
        }

        public void Clear()
        {
            _requestVersion++;
            _previewPresenter.Invalidate();
            _repository = null;
            _workingStatus = null;
            _listRequest = null;
            _hasLoadedList = false;
            SelectedStash = null;
            _stashes.Clear();
            _previewFiles.Clear();
            _stashTargets.Clear();
            PreviewDiff = string.Empty;
            HasLargeDiff = false;
            ErrorText = string.Empty;
            StatusText = string.Empty;
            _firstConflictPath = null;
            _isMutating = false;
            IsBusy = false;
            OnPropertyChanged(nameof(HasConflicts));
            UpdateCollectionState();
        }

        public void InvalidatePendingRequests()
        {
            _requestVersion++;
            _previewPresenter.Invalidate();
            if (_isMutating == false)
            {
                IsBusy = false;
            }
        }

        // Reads the list once for the reference tree. Opening the stash view takes over the running read.
        internal async Task LoadListAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }
            if (_hasLoadedList == true)
            {
                return;
            }
            if (_listRequest != null)
            {
                return;
            }
            if (IsBusy == true)
            {
                return;
            }

            Task<IReadOnlyList<GitStashEntry>> request = _stashService.GetStashesAsync(repository);
            _listRequest = request;
            IReadOnlyList<GitStashEntry> entries;
            try
            {
                entries = await request;
            }
            catch (Exception)
            {
                if (ReferenceEquals(_listRequest, request) == false)
                {
                    return;
                }
                _listRequest = null;
                throw;
            }
            if (ReferenceEquals(_listRequest, request) == false)
            {
                return;
            }
            _listRequest = null;
            ApplyEntries(entries);
        }

        private Task<IReadOnlyList<GitStashEntry>> TakeListRequest(GitRepository repository)
        {
            Task<IReadOnlyList<GitStashEntry>> request = _listRequest;
            _listRequest = null;
            if (request != null)
            {
                return request;
            }
            return _stashService.GetStashesAsync(repository);
        }

        public async Task LoadAsync(GitRepository repository)
        {
            BindRepository(repository);
            if (_workingStatus != null)
            {
                await LoadAsync(repository, _workingStatus);
                return;
            }

            await RefreshAsync();
        }

        public async Task LoadAsync(GitRepository repository, GitWorktreeStatus status)
        {
            SetWorktreeStatus(repository, status);
            _requestVersion++;
            _previewPresenter.Invalidate();
            await RefreshCoreAsync(repository, _requestVersion, status);
        }

        public void SetWorktreeStatus(GitRepository repository, GitWorktreeStatus status)
        {
            if (status == null)
            {
                throw new ArgumentNullException(nameof(status));
            }

            BindRepository(repository);
            _workingStatus = status;
            _firstConflictPath = status.Files.FirstOrDefault(file => file.IsConflict)?.Path;
            OnPropertyChanged(nameof(HasConflicts));
            ClearResolvedConflictError();
            UpdateTargets();
            NotifyCommandStates();
        }

        // The request to resolve the conflicts ends with the last conflict.
        private void ClearResolvedConflictError()
        {
            if (HasConflicts == true)
            {
                return;
            }
            if (GetConflictErrors().Length == 0)
            {
                return;
            }
            SetMutationErrors(_mutationErrors.Where(error => _conflictErrorCodes.Contains(error.ErrorCode) == false).ToArray());
        }

        private LocalizedText[] GetConflictErrors()
        {
            return _mutationErrors.Where(error => _conflictErrorCodes.Contains(error.ErrorCode)).ToArray();
        }

        // A read does not resolve a conflict, so only the other errors end when it starts.
        private void ClearErrorBeforeRead()
        {
            LocalizedText[] conflictErrors = GetConflictErrors();
            if (conflictErrors.Length == 0)
            {
                ErrorText = string.Empty;
                return;
            }
            if (conflictErrors.Length < _mutationErrors.Count)
            {
                SetMutationErrors(conflictErrors);
                return;
            }
            // The main window empties the message when the screen changes.
            OnPropertyChanged(nameof(ErrorText));
        }

        private void ApplyReadError(Exception exception)
        {
            LocalizedText[] conflictErrors = GetConflictErrors();
            if (conflictErrors.Length == 0)
            {
                SetLocalizedErrorText(new LocalizedText(exception));
                return;
            }
            SetMutationErrors([.. conflictErrors, new LocalizedText(exception)]);
        }

        public void BindRepository(GitRepository repository)
        {
            if (repository == null)
            {
                throw new ArgumentNullException(nameof(repository));
            }

            if (_repository != null)
            {
                if (_repository.RootPath == repository.RootPath)
                {
                    if (ReferenceEquals(_repository, repository) == false)
                    {
                        _previewPresenter.Invalidate();
                    }
                    _repository = repository;
                    _previewPresenter.RestartStopped();
                    NotifyCommandStates();
                    return;
                }
            }

            Clear();
            _repository = repository;
            StashMessage = string.Empty;
            IncludeUntracked = false;
            NotifyCommandStates();
        }

        public async Task RefreshAsync()
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }

            _requestVersion++;
            await RefreshCoreAsync(repository, _requestVersion, null);
        }

        private async Task RefreshCoreAsync(GitRepository repository, int requestVersion, GitWorktreeStatus knownStatus)
        {
            GitRepository boundRepository = _repository;
            _previewPresenter.Invalidate();
            IsBusy = true;
            ClearErrorBeforeRead();
            try
            {
                IReadOnlyList<GitStashEntry> entries = await TakeListRequest(repository);
                if (requestVersion != _requestVersion)
                {
                    return;
                }
                if (ReferenceEquals(boundRepository, _repository) == false)
                {
                    return;
                }

                GitWorktreeStatus status = knownStatus;
                if (status == null)
                {
                    status = await _workingTreeService.GetStatusAsync(repository);
                }

                if (requestVersion != _requestVersion)
                {
                    return;
                }
                if (ReferenceEquals(boundRepository, _repository) == false)
                {
                    return;
                }

                ApplyEntries(entries);
                SetWorktreeStatus(repository, status);
            }
            catch (Exception exception)
            {
                if (requestVersion != _requestVersion)
                {
                    return;
                }
                if (ReferenceEquals(boundRepository, _repository) == false)
                {
                    return;
                }
                ApplyReadError(exception);
            }
            finally
            {
                if (requestVersion == _requestVersion)
                {
                    _previewPresenter.RestartStopped();
                    if (_isMutating == false)
                    {
                        IsBusy = false;
                    }
                }
            }
        }

        public GitRepository CurrentRepository { get { return _repository; } }

        internal int RequestVersion { get { return _requestVersion; } }

        public void SuspendPreview() { _previewPresenter.Suspend(); }

        public void ResumePreview() { _previewPresenter.Resume(); }


        internal void ApplyPreviewDisplay(GitStashPreview preview)
        {
            _previewFiles.Clear();
            foreach (string file in preview.Files)
            {
                _previewFiles.Add(file);
            }
            PreviewDiff = preview.Diff;
            CanLoadLargeDiff = preview.CanLoadLargeDiff;
            HasLargeDiff = preview.IsDiffTooLarge;
        }

        // Only this one read shows the whole diff. Selecting the entry again goes back to the notice.
        private void LoadLargeDiff()
        {
            if (_selectedStash == null)
            {
                return;
            }
            HasLargeDiff = false;
            ClearPreviewError();
            _previewPresenter.Request(_selectedStash, true);
        }

        internal void ApplyPreviewError(Exception exception, bool loadLargeDiff)
        {
            ClearPreviewError();
            _previewError = new LocalizedText(exception);
            // The errors of other work stay above the one of the preview.
            if (_errorTextLocalization == null)
            {
                SetMutationErrors([.. _mutationErrors, _previewError]);
            }
            else
            {
                SetMutationErrors([_errorTextLocalization, _previewError]);
            }
            // The button comes back so that the user can try again.
            HasLargeDiff = loadLargeDiff;
        }

        private void ClearPreviewError()
        {
            LocalizedText previewError = _previewError;
            _previewError = null;
            if (previewError == null)
            {
                return;
            }
            // The user closed the message or other work replaced it.
            if (_mutationErrors.Contains(previewError) == false)
            {
                return;
            }
            SetMutationErrors(_mutationErrors.Where(error => ReferenceEquals(error, previewError) == false).ToArray());
        }

        private void UpdateTargets()
        {
            _stashTargets.Clear();
            _submoduleChanges.Clear();
            _excludedUntrackedCount = 0;
            if (_workingStatus != null)
            {
                foreach (GitWorktreeFile file in _workingStatus.Files)
                {
                    if (file.IsConflict == true)
                    {
                        continue;
                    }

                    if (file.IsSubmodule == true)
                    {
                        _submoduleChanges.Add(file.DisplayPath);
                        continue;
                    }

                    if (file.IsUntracked == true && IncludeUntracked == false)
                    {
                        _excludedUntrackedCount++;
                        continue;
                    }

                    _stashTargets.Add(file.DisplayPath);
                }
            }

            OnPropertyChanged(nameof(TargetSummaryText));
            OnPropertyChanged(nameof(RemainingChangesText));
            OnPropertyChanged(nameof(HasRemainingChanges));
            OnPropertyChanged(nameof(CanSaveStash));
        }

        public Task<StashMutationResult> SaveAsync(IStashMutationCompletion completion = null)
        {
            return RunMutationAsync(StashMutationKind.Save, null, completion);
        }

        public Task<StashMutationResult> ApplyAsync(IStashMutationCompletion completion = null)
        {
            return RunMutationAsync(StashMutationKind.Apply, SelectedStash, completion);
        }

        public Task<StashMutationResult> PopAsync(IStashMutationCompletion completion = null)
        {
            return RunMutationAsync(StashMutationKind.Pop, SelectedStash, completion);
        }

        private void RequestDrop()
        {
            _pendingDrop = SelectedStash;
            OnPropertyChanged(nameof(HasDropConfirmation));
            OnPropertyChanged(nameof(DropConfirmationText));
            OnPropertyChanged(nameof(CanConfirmDropStash));
        }

        public Task<StashMutationResult> ConfirmDropAsync(IStashMutationCompletion completion = null)
        {
            GitStashEntry entry = _pendingDrop;
            CancelDrop();
            return RunMutationAsync(StashMutationKind.Drop, entry, completion);
        }

        private void CancelDrop()
        {
            if (_pendingDrop == null)
            {
                return;
            }

            _pendingDrop = null;
            OnPropertyChanged(nameof(HasDropConfirmation));
            OnPropertyChanged(nameof(DropConfirmationText));
            OnPropertyChanged(nameof(CanConfirmDropStash));
        }

        private async Task<StashMutationResult> RunMutationAsync(StashMutationKind kind, GitStashEntry entry, IStashMutationCompletion completion)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return new StashMutationResult(null, kind, false, false, false, null, string.Empty);
            }

            string operationName;
            switch (kind)
            {
                case StashMutationKind.Save:
                    operationName = SaveButtonText;
                    break;
                case StashMutationKind.Apply:
                    operationName = ApplyButtonText;
                    break;
                case StashMutationKind.Pop:
                    operationName = PopButtonText;
                    break;
                case StashMutationKind.Drop:
                    operationName = ConfirmDropText;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }

            string message = StashMessage;
            bool includeUntracked = IncludeUntracked;
            GitWorktreeFile[] expectedFiles = _workingStatus?.Files.ToArray();
            return await _mutationPresenter.RunAsync(this, repository, kind, entry, message, includeUntracked, expectedFiles, operationName, completion);
        }

        public Task<StashMutationResult> RetrySaveRefreshAsync(StashMutationResult savedResult, IStashMutationCompletion completion = null)
        {
            return _mutationPresenter.RetrySaveRefreshAsync(this, savedResult, completion);
        }

        internal int BeginSavedRefresh(GitRepository repository)
        {
            if (IsCurrentRepository(repository) == true)
            {
                _requestVersion++;
                ErrorText = string.Empty;
                _previewPresenter.Invalidate();
                IsBusy = true;
            }
            return _requestVersion;
        }

        internal bool IsSavedRefreshCurrent(GitRepository repository, int requestVersion)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return true;
            }
            return requestVersion == _requestVersion;
        }

        internal void ApplySavedRefreshError(GitRepository repository, int requestVersion, IReadOnlyList<LocalizedText> errors)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (requestVersion != _requestVersion)
            {
                return;
            }
            SetMutationErrors(errors);
        }

        internal void EndSavedRefresh(GitRepository repository, int requestVersion)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (requestVersion != _requestVersion)
            {
                return;
            }
            _previewPresenter.RestartStopped();
            if (_isMutating == true)
            {
                return;
            }
            IsBusy = false;
        }

        internal bool BeginMutation(GitRepository repository)
        {
            bool active = IsCurrentRepository(repository);
            if (active == true)
            {
                _isMutating = true;
                IsBusy = true;
                ErrorText = string.Empty;
            }

            return active;
        }

        internal int InvalidateMutationReads(GitRepository repository, bool succeeded, bool worktreeMayHaveChanged, bool stashesMayHaveChanged)
        {
            bool invalidateReads = succeeded;
            if (worktreeMayHaveChanged == true)
            {
                invalidateReads = true;
            }
            if (stashesMayHaveChanged == true)
            {
                invalidateReads = true;
            }
            if (invalidateReads == true)
            {
                if (IsCurrentRepository(repository) == true)
                {
                    _requestVersion++;
                    _listRequest = null;
                    _previewPresenter.Invalidate();
                }
            }

            return _requestVersion;
        }

        internal void ApplyMutationSuccess(GitRepository repository, int requestVersion, StashMutationKind kind, string entryName, string message)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (requestVersion != _requestVersion)
            {
                return;
            }

            if (kind == StashMutationKind.Save)
            {
                if (StashMessage == message)
                {
                    StashMessage = string.Empty;
                }
                if (string.IsNullOrEmpty(entryName) == true)
                {
                    SetLocalizedStatusText(new LocalizedText("StashSavedWithoutDetails"));
                    return;
                }
                SetLocalizedStatusText(new LocalizedText("StashSavedNotice", entryName));
                return;
            }
            if (kind == StashMutationKind.Apply)
            {
                SetLocalizedStatusText(new LocalizedText("StashAppliedNotice", entryName));
                return;
            }
            if (kind == StashMutationKind.Pop)
            {
                SetLocalizedStatusText(new LocalizedText("StashPoppedNotice", entryName));
                return;
            }

            SetLocalizedStatusText(new LocalizedText("StashDroppedNotice", entryName));
        }

        internal void ApplyMutationEntries(GitRepository repository, int requestVersion, IReadOnlyList<GitStashEntry> entries)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (requestVersion != _requestVersion)
            {
                return;
            }

            ApplyEntries(entries);
        }

        internal void ApplyMutationStatus(GitRepository repository, int requestVersion, GitWorktreeStatus status)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (requestVersion != _requestVersion)
            {
                return;
            }

            SetWorktreeStatus(repository, status);
        }

        internal string GetMutationErrorText(Exception exception)
        {
            return _errorLocalizer.GetDisplayMessage(exception);
        }

        internal void ApplyMutationError(GitRepository repository, IReadOnlyList<LocalizedText> errors)
        {
            if (IsCurrentRepository(repository) == true)
            {
                SetMutationErrors(errors);
            }
        }

        private void SetMutationErrors(IReadOnlyList<LocalizedText> errors)
        {
            ErrorText = string.Join(Environment.NewLine, errors.Select(error => error.GetText(_stringHelper)));
            _mutationErrors = Array.AsReadOnly(errors.ToArray());
            OnPropertyChanged(nameof(ErrorText));
            OnPropertyChanged(nameof(HasError));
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

            _isMutating = false;
            _previewPresenter.RestartStopped();
            IsBusy = false;
        }

        private bool IsCurrentRepository(GitRepository repository)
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

        // The same commit can be listed more than once. A new entry changes the names, so the copies are counted from the oldest one.
        // When a copy is gone, the list does not tell which one, so no entry is returned instead of another copy.
        internal static GitStashEntry FindSameEntry(IReadOnlyList<GitStashEntry> previousEntries, GitStashEntry entry, IReadOnlyList<GitStashEntry> entries)
        {
            GitStashEntry[] previousCopies = previousEntries.Where(stash => stash.CommitHash == entry.CommitHash).ToArray();
            GitStashEntry[] copies = entries.Where(stash => stash.CommitHash == entry.CommitHash).ToArray();
            int previousIndex = Array.IndexOf(previousCopies, entry);
            if (previousIndex < 0)
            {
                return null;
            }
            if (copies.Length < previousCopies.Length)
            {
                return null;
            }
            return copies[previousIndex + copies.Length - previousCopies.Length];
        }

        private void ApplyEntries(IReadOnlyList<GitStashEntry> entries)
        {
            GitStashEntry selected = null;
            if (SelectedStash != null)
            {
                selected = FindSameEntry(_stashes, SelectedStash, entries);
            }
            SelectedStash = null;
            _hasLoadedList = true;
            _stashes.Clear();
            foreach (GitStashEntry stash in entries)
            {
                _stashes.Add(stash);
            }

            UpdateCollectionState();
            SelectedStash = selected;
        }

        private void OpenResolve()
        {
            if (_firstConflictPath != null)
            {
                ResolveRequested?.Invoke(_firstConflictPath);
            }
        }

        private void UpdateCollectionState()
        {
            OnPropertyChanged(nameof(HasStashes));
            OnPropertyChanged(nameof(HasNoStashes));
            NotifyCommandStates();
            StashesChanged?.Invoke();
        }

        private void NotifyCommandStates()
        {
            RefreshCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(CanSaveStash));
            OnPropertyChanged(nameof(CanUseSelectedStash));
            OnPropertyChanged(nameof(CanConfirmDropStash));
            RequestDropCommand.NotifyCanExecuteChanged();
            OpenResolveCommand.NotifyCanExecuteChanged();
        }

        private bool CanRefresh() { return _repository != null && IsBusy == false; }

        private bool CanSave() { return _repository != null && _stashTargets.Count > 0 && HasConflicts == false; }

        private bool CanUseSelected() { return SelectedStash != null; }

        private bool CanConfirmDrop() { return _pendingDrop != null && _repository != null; }

        private bool CanOpenResolve() { return HasConflicts == true && IsBusy == false; }
    }
}
