using Bough.App.Commands;
using Bough.App.Interfaces;
using Bough.App.Localization;
using Bough.App.Presenters;
using Bough.Core.Conflicts;
using Bough.Core.Git;
using Bough.Core.Internals;
using Avalonia.Threading;
using Dignus.DependencyInjection.Attributes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Bough.Core.Conflicts.Models;
using Bough.App.ViewModels.Models;
using Bough.Core.Git.Models;
using Bough.App.Internals;

namespace Bough.App.ViewModels
{
    [Injectable(Dignus.DependencyInjection.LifeScope.Singleton)]
    public class ConflictResolutionViewModel : ViewModelBase
    {
        private LocalizedText _statusMessageLocalization;
        private LocalizedText _currentChoiceTextLocalization;
        private LocalizedText _currentFilePathLocalization;
        internal void SetLocalizedStatusMessage(LocalizedText text)
        {
            StatusMessage = text.GetText(_stringHelper);
            _statusMessageLocalization = text;
        }

        private void SetLocalizedCurrentChoiceText(LocalizedText text)
        {
            CurrentChoiceText = text.GetText(_stringHelper);
            _currentChoiceTextLocalization = text;
        }

        private void SetLocalizedCurrentFilePath(LocalizedText text)
        {
            CurrentFilePath = text.GetText(_stringHelper);
            _currentFilePathLocalization = text;
        }

        private readonly GitOperationQueue _operationQueue;
        private readonly StringHelper _stringHelper;
        private readonly GitErrorLocalizer _errorLocalizer;
        private readonly ConflictStagePresenter _stagePresenter;
        private readonly ConflictLoadPresenter _loadPresenter;

        private readonly StringComparison _pathComparison;
        private readonly Dictionary<int, ResolutionChoiceType> _choices;
        private GitRepository _repository;
        private GitConflictFile _currentConflict;
        private ConflictDocument _document;
        private ConflictFileItem _selectedFile;
        private int _currentHunkIndex;
        private int _requestVersion;
        private int _loadVersion;
        private string _currentFilePath;
        private LocalizedText _oursSource;
        private LocalizedText _theirsSource;
        private string _oursText;
        private string _theirsText;
        private string _baseText;
        private string _resultText;
        private string _loadedResultText;
        private string _renderedResultText;
        private string _statusMessage;
        private string _currentChoiceText;
        private ConflictStageResult _stageResult;
        private ConflictBatchStageResult _batchStageResult;
        private ConflictBatchStageResult _batchStageResultBeforeRefresh;
        private bool _isBatchStaging;
        private string _queueStatusText = string.Empty;
        private bool _hasDocument;
        private bool _isBusy;
        private bool _isRebaseConflict;
        private bool _isRevertInProgress;
        private bool _isRevertConflict;
        private bool _isResultFileDeleted;
        private bool _loadedResultFileDeleted;
        private int _activeSaveCount;
        private bool _resolutionConfirmationPending;
        private int _resolutionEditVersion;

        public ConflictResolutionViewModel(GitRepositoryService repositoryService, GitOperationQueue operationQueue, ConflictParser parser, StringHelper stringHelper, GitErrorLocalizer errorLocalizer)
        {
            _operationQueue = operationQueue;
            _stringHelper = stringHelper;
            _errorLocalizer = errorLocalizer;
            _stagePresenter = new ConflictStagePresenter(repositoryService, operationQueue, parser, this);
            _loadPresenter = new ConflictLoadPresenter(repositoryService, parser, stringHelper, this);
            _pathComparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows())
            {
                _pathComparison = StringComparison.OrdinalIgnoreCase;
            }
            _choices = [];
            ConflictFiles = [];
            SetLocalizedCurrentFilePath(new LocalizedText("SelectConflictFile"));
            _oursSource = new LocalizedText("CurrentChange");
            _theirsSource = new LocalizedText("IncomingChange");
            _oursText = string.Empty;
            _theirsText = string.Empty;
            _baseText = string.Empty;
            _resultText = string.Empty;
            _loadedResultText = string.Empty;
            _renderedResultText = string.Empty;
            SetLocalizedStatusMessage(new LocalizedText("OpenRepositoryToFindConflicts"));
            SetLocalizedCurrentChoiceText(new LocalizedText("NoChoiceYet"));
            _operationQueue.StateChanged += OnGitOperationQueueStateChanged;

            PreviousHunkCommand = new RelayCommand(PreviousHunk, CanMoveToPreviousHunk);
            NextHunkCommand = new RelayCommand(NextHunk, CanMoveToNextHunk);
            ChooseOursCommand = new AsyncRelayCommand(ChooseOursAsync, CanResolveCurrentHunk);
            ChooseTheirsCommand = new AsyncRelayCommand(ChooseTheirsAsync, CanResolveCurrentHunk);
            ChooseBothCommand = new AsyncRelayCommand(ChooseBothAsync, CanResolveCurrentHunk);
            RemoveBothCommand = new AsyncRelayCommand(RemoveBothAsync, CanResolveCurrentHunk);
        }

        public StringHelper Strings { get { return _stringHelper; } }
        public ObservableCollection<ConflictFileItem> ConflictFiles { get; }
        public RelayCommand PreviousHunkCommand { get; }
        public RelayCommand NextHunkCommand { get; }
        public AsyncRelayCommand ChooseOursCommand { get; }
        public AsyncRelayCommand ChooseTheirsCommand { get; }
        public AsyncRelayCommand ChooseBothCommand { get; }
        public AsyncRelayCommand RemoveBothCommand { get; }
        public bool IsSaving { get { return _activeSaveCount > 0; } }
        public bool HasStageResult { get { return StageResult != null; } }
        public bool HasGeneralStatus { get { return StageResult == null; } }
        public ConflictStageResult StageResult { get { return _stageResult; } }
        public ConflictBatchStageResult BatchStageResult { get { return _batchStageResult; } }
        public bool HasBatchStageResult { get { return _batchStageResult != null; } }
        public bool HasBatchStageIssues { get { return _batchStageResult != null && _batchStageResult.HasIssues; } }

        // The conflict window shows these results itself, so the text stays empty.
        internal void AddWorkMessages(List<WorkMessage> messages)
        {
            if (_stageResult != null)
            {
                if (_stageResult.Succeeded == false)
                {
                    messages.Add(new WorkMessage(_stageResult, new LocalizedText(string.Empty)));
                }
            }
            if (HasBatchStageIssues == true)
            {
                messages.Add(new WorkMessage(_batchStageResult, new LocalizedText(string.Empty)));
            }
        }

        public bool IsBatchStaging { get { return _isBatchStaging; } }
        internal int ConflictRequestVersion { get { return _requestVersion; } }
        internal int ConflictLoadVersion
        {
            get { return _loadVersion; }
            set { _loadVersion = value; }
        }
        internal bool IsRevertOperationInProgress { get { return _isRevertInProgress; } }
        internal GitRepository CurrentRepository { get { return _repository; } }
        internal GitConflictFile StageConflict { get { return _currentConflict; } }
        public string QueueStatusText { get { return _queueStatusText; } }
        public bool HasQueueStatus { get { return _queueStatusText.Length > 0; } }
        public bool HasUnsavedConflictEdits
        {
            get { return HasDocument && (ResultText != _loadedResultText || IsResultFileDeleted != _loadedResultFileDeleted); }
        }
        public string OursFileStatusText
        {
            get
            {
                if (_currentConflict == null)
                {
                    return string.Empty;
                }
                if (_currentConflict.HasOurs)
                {
                    return string.Empty;
                }
                return _stringHelper.GetString("WorktreeStatusDeleted");
            }
        }
        public string TheirsFileStatusText
        {
            get
            {
                if (_currentConflict == null)
                {
                    return string.Empty;
                }
                if (_currentConflict.HasTheirs)
                {
                    return string.Empty;
                }
                return _stringHelper.GetString("WorktreeStatusDeleted");
            }
        }
        public string ResultFileStatusText
        {
            get
            {
                if (IsResultFileDeleted)
                {
                    return _stringHelper.GetString("WorktreeStatusDeleted");
                }
                return string.Empty;
            }
        }
        public bool IsResultFileDeleted
        {
            get { return _isResultFileDeleted; }
            private set
            {
                if (SetProperty(ref _isResultFileDeleted, value) == false)
                {
                    return;
                }
                SetStageResult(null);
                _resolutionEditVersion++;
                OnPropertyChanged(nameof(ResultFileStatusText));
                OnPropertyChanged(nameof(HasUnsavedConflictEdits));
            }
        }
        public string FilesToResolveText { get { return _stringHelper.GetString("FilesToResolve"); } }
        public string WindowTitle { get { return _stringHelper.GetString("ConflictWindowTitle"); } }
        public string DiscardResolutionTitle { get { return _stringHelper.GetString("DiscardResolutionTitle"); } }
        public string DiscardResolutionCloseMessage { get { return _stringHelper.GetString("DiscardResolutionCloseConflictMessage"); } }
        public string DiscardResolutionConfirmText { get { return _stringHelper.GetString("DiscardResolutionConfirm"); } }
        public string PreviousButtonText { get { return _stringHelper.GetString("PreviousButton"); } }
        public string NextButtonText { get { return _stringHelper.GetString("NextButton"); } }
        public string FinalFileText { get { return _stringHelper.GetString("FinalFile"); } }
        public string FinalFileHintText { get { return _stringHelper.GetString("FinalFileHint"); } }
        public string SaveAndStageText { get { return _stringHelper.GetString("SaveAndStage"); } }
        public bool IsRebaseConflict { get { return _isRebaseConflict; } }
        public string RebaseProgressLabel { get { return _stringHelper.GetString("RebaseProgressLabel"); } }
        public string CurrentChangeLabel
        {
            get
            {
                if (_isRebaseConflict)
                {
                    return _stringHelper.GetString("RebaseTargetChange");
                }
                return _stringHelper.GetString("CurrentChange");
            }
        }
        public string IncomingChangeLabel
        {
            get
            {
                if (_isRebaseConflict)
                {
                    return _stringHelper.GetString("RebaseReplayChange");
                }
                if (_isRevertConflict)
                {
                    return _stringHelper.GetString("RevertIncomingChange");
                }
                return _stringHelper.GetString("IncomingChange");
            }
        }
        public string UseCurrentChangeLabel
        {
            get
            {
                if (_isRebaseConflict)
                {
                    return _stringHelper.GetString("RebaseUseTarget");
                }
                return _stringHelper.GetString("UseCurrentChange");
            }
        }
        public string UseIncomingChangeLabel
        {
            get
            {
                if (_isRebaseConflict)
                {
                    return _stringHelper.GetString("RebaseUseReplay");
                }
                if (_isRevertConflict)
                {
                    return _stringHelper.GetString("RevertUseIncomingChange");
                }
                return _stringHelper.GetString("UseIncomingChange");
            }
        }
        public string UseBothLabel { get { return _stringHelper.GetString("UseBoth"); } }
        public string UseBothTooltip
        {
            get
            {
                if (_isRebaseConflict)
                {
                    return _stringHelper.GetString("RebaseBothOrderTip");
                }
                return null;
            }
        }
        public string RemoveBothLabel { get { return _stringHelper.GetString("RemoveBoth"); } }
        public string ConflictBatchCurrentFileText { get { return _stringHelper.Format("ConflictBatchAllFilesScope", ConflictFiles.Count); } }
        public string ConflictBatchTooltip { get { return _stringHelper.GetString("ConflictBatchStageTooltip"); } }
        public string ConflictBatchReplaceEditsTitle { get { return _stringHelper.GetString("ConflictBatchReplaceEditsTitle"); } }
        public string ConflictBatchReplaceEditsMessage { get { return _stringHelper.GetString("ConflictBatchReplaceEditsMessage"); } }
        public string ConflictBatchRemoveButtonText { get { return _stringHelper.GetString("ConflictBatchRemoveAndStage"); } }
        public string ConflictBatchApplyButtonText { get { return _stringHelper.GetString("ConflictBatchStageAction"); } }
        public string ConflictSelectionSummaryText
        {
            get
            {
                if (_document == null)
                {
                    return string.Empty;
                }
                if (_document.Hunks.Count == 0)
                {
                    return string.Empty;
                }

                int selectedCount = _document.Hunks.Count - RemainingHunkCount;
                return _stringHelper.Format("ConflictSelectionSummary", selectedCount, _document.Hunks.Count);
            }
        }
        public string ConflictCountText { get { return _stringHelper.Format("ConflictFileCount", ConflictFiles.Count); } }
        public bool CanApplyRemaining
        {
            get
            {
                if (_repository == null)
                {
                    return false;
                }
                if (IsBusy)
                {
                    return false;
                }
                if (IsBatchStaging)
                {
                    return false;
                }
                if (_resolutionConfirmationPending == true)
                {
                    return false;
                }
                return ConflictFiles.Count > 0;
            }
        }

        private int RemainingHunkCount
        {
            get
            {
                if (_document == null)
                {
                    return 0;
                }

                int remainingCount = 0;
                foreach (ConflictHunk hunk in _document.Hunks)
                {
                    if (_choices.ContainsKey(hunk.Id))
                    {
                        continue;
                    }
                    remainingCount++;
                }
                return remainingCount;
            }
        }

        public string CurrentFilePath
        {
            get
            {
                if (_currentFilePathLocalization != null)
                {
                    return _currentFilePathLocalization.GetText(_stringHelper);
                }
                return _currentFilePath;
            }
            private set { _currentFilePathLocalization = null; SetProperty(ref _currentFilePath, value); }
        }

        public string OursSource { get { return _oursSource.GetText(_stringHelper); } }

        public string TheirsSource { get { return _theirsSource.GetText(_stringHelper); } }

        public string OursText
        {
            get { return _oursText; }
            private set { SetProperty(ref _oursText, value); }
        }

        public string TheirsText
        {
            get { return _theirsText; }
            private set { SetProperty(ref _theirsText, value); }
        }

        public string BaseText
        {
            get { return _baseText; }
            private set { SetProperty(ref _baseText, value); }
        }

        public string ResultText
        {
            get { return _resultText; }
            set
            {
                if (SetProperty(ref _resultText, value) == true)
                {
                    _resolutionEditVersion++;
                    IsResultFileDeleted = false;
                    SetStageResult(null);
                    OnPropertyChanged(nameof(HasUnsavedConflictEdits));
                }
            }
        }

        public string StatusMessage
        {
            get
            {
                if (_statusMessageLocalization != null)
                {
                    return _statusMessageLocalization.GetText(_stringHelper);
                }
                return _statusMessage;
            }
            private set { _statusMessageLocalization = null; SetProperty(ref _statusMessage, value); }
        }

        public string CurrentChoiceText
        {
            get
            {
                if (_currentChoiceTextLocalization != null)
                {
                    return _currentChoiceTextLocalization.GetText(_stringHelper);
                }
                return _currentChoiceText;
            }
            private set { _currentChoiceTextLocalization = null; SetProperty(ref _currentChoiceText, value); }
        }

        public bool HasDocument
        {
            get { return _hasDocument; }
            private set
            {
                if (SetProperty(ref _hasDocument, value) == true)
                {
                    NotifyCommandStates();
                    NotifyBatchState();
                }
            }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            internal set
            {
                if (SetProperty(ref _isBusy, value) == true)
                {
                    NotifyCommandStates();
                    NotifyBatchState();
                }
            }
        }

        public string CurrentHunkText
        {
            get
            {
                if (_document == null)
                {
                    return _stringHelper.GetString("NoConflictHunks");
                }
                if (_document.Hunks.Count == 0)
                {
                    return _stringHelper.GetString("NoConflictHunks");
                }
                ConflictHunk hunk = _document.Hunks[_currentHunkIndex];
                return _stringHelper.Format("ConflictHunkPosition", _currentHunkIndex + 1, _document.Hunks.Count, hunk.StartLine);
            }
        }

        public Func<ConflictFileItem, Task<bool>> ConfirmFileChangeAsync { get; set; }
        internal Func<Task<bool>> ConfirmChoiceEditDiscardAsync { get; set; }
        internal Func<int, Task<bool>> ConfirmBatchRemoveAsync { get; set; }

        public ConflictFileItem SelectedFile
        {
            get { return _selectedFile; }
            set
            {
                if (ReferenceEquals(_selectedFile, value))
                {
                    return;
                }
                if (value == null)
                {
                    OnPropertyChanged(nameof(SelectedFile));
                    return;
                }
                _ = SelectFileAsync(value);
            }
        }

        private async Task SelectFileAsync(ConflictFileItem file)
        {
            if (IsBusy)
            {
                OnPropertyChanged(nameof(SelectedFile));
                return;
            }
            GitRepository repository = _repository;
            int request = ++_loadVersion;
            string draftText = ResultText;
            bool draftDeleted = IsResultFileDeleted;
            if (HasUnsavedConflictEdits)
            {
                if (ConfirmFileChangeAsync == null)
                {
                    OnPropertyChanged(nameof(SelectedFile));
                    return;
                }
                bool discard = await ConfirmFileChangeAsync(file);
                if (request != _loadVersion)
                {
                    return;
                }
                if (ReferenceEquals(_repository, repository) == false)
                {
                    return;
                }
                if (draftText != ResultText)
                {
                    OnPropertyChanged(nameof(SelectedFile));
                    return;
                }
                if (draftDeleted != IsResultFileDeleted)
                {
                    OnPropertyChanged(nameof(SelectedFile));
                    return;
                }
                if (discard == false)
                {
                    OnPropertyChanged(nameof(SelectedFile));
                    return;
                }
            }
            if (ConflictFiles.Contains(file) == false)
            {
                OnPropertyChanged(nameof(SelectedFile));
                return;
            }
            if (IsBusy)
            {
                OnPropertyChanged(nameof(SelectedFile));
                return;
            }
            ClearDocument();
            SetSelectedFile(file);
            await LoadConflictAsync(file);
        }

        public void SetCompletion(IConflictStageCompletion completion)
        {
            if (completion == null)
            {
                throw new ArgumentNullException(nameof(completion));
            }
            _stagePresenter.SetCompletion(completion);
        }

        public void BindRepository(GitRepository repository)
        {
            if (ReferenceEquals(_repository, repository) == true)
            {
                return;
            }
            bool rootChanged = false;
            if (_repository == null)
            {
                rootChanged = true;
            }
            else if (repository == null)
            {
                rootChanged = true;
            }
            else if (_repository.RootPath != repository.RootPath)
            {
                rootChanged = true;
            }

            _repository = repository;
            // A refresh binds the same repository again while the remaining files are still being staged.
            // It does not answer a failure either, so the reason stays until the new list of conflicts is known.
            bool keepBatch = rootChanged == false && (IsBatchStaging || HasBatchStageIssues);
            if (keepBatch == false)
            {
                _stagePresenter.InvalidateBatch();
            }
            _batchStageResultBeforeRefresh = _batchStageResult;
            ConflictStageResult failure = null;
            if (rootChanged == false)
            {
                failure = GetStageFailure();
            }
            if (repository == null)
            {
                SetQueueStatusText(string.Empty);
            }
            else
            {
                ApplyGitOperationQueueState(_operationQueue.GetState(repository.RootPath));
            }
            _requestVersion++;
            _stagePresenter.Invalidate();
            SetStageResult(failure);
            _loadVersion++;
            IsBusy = IsBatchStaging;
            if (rootChanged == false)
            {
                return;
            }

            _isRevertInProgress = false;
            SetSelectedFile(null);
            ConflictFiles.Clear();
            OnPropertyChanged(nameof(ConflictCountText));
            ClearDocument();
            SetLocalizedStatusMessage(new LocalizedText("OpenRepositoryToFindConflicts"));
        }

        public void SetRevertState(GitRepository repository, GitRevertState state)
        {
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (state == null)
            {
                return;
            }
            if (string.Equals(state.RepositoryRoot, repository.RootPath, _pathComparison) == false)
            {
                return;
            }
            _isRevertInProgress = state.IsInProgress;
            if (HasDocument == false)
            {
                return;
            }
            if (HasUnsavedConflictEdits)
            {
                if (_isRevertInProgress == false)
                {
                    return;
                }
            }
            bool wasRevert = _isRevertConflict;
            _isRevertConflict = _isRevertInProgress;
            if (_isRevertConflict)
            {
                _theirsSource = new LocalizedText("RevertIncomingIndexSource");
            }
            else if (wasRevert)
            {
                _theirsSource = new LocalizedText("ConflictIncomingIndexStage3");
            }
            NotifyChangeLabels();
            RefreshLocalization();
        }

        public void DiscardClosedWindowEdits()
        {
            ClearDocument();
            if (IsBatchStaging == false)
            {
                SetBatchStageResult(null);
            }
        }

        public async Task<bool> ApplyPathsAsync(GitRepository repository, IReadOnlyList<string> paths, Func<GitConflictFile> getConflictToPreserve = null)
        {
            if (ReferenceEquals(_repository, repository) == false)
            {
                return false;
            }

            GitConflictFile conflictToPreserve = getConflictToPreserve?.Invoke();
            int request = ++_requestVersion;
            ConflictStageResult failure = GetStageFailure();
            _stagePresenter.Invalidate();
            if (failure != null)
            {
                if (paths.Contains(failure.Path) == true)
                {
                    SetStageResult(failure);
                }
            }
            RemoveSettledBatchResult(paths);
            string previousPath = _currentConflict?.RelativePath ?? _selectedFile?.RelativePath ?? string.Empty;
            bool preserveDraft = HasUnsavedConflictEdits;
            SetSelectedFile(null);
            ConflictFiles.Clear();
            foreach (string path in paths)
            {
                ConflictFiles.Add(new ConflictFileItem(path, _stringHelper));
            }
            OnPropertyChanged(nameof(ConflictCountText));
            NotifyCommandStates();
            NotifyBatchState();

            if (ConflictFiles.Count == 0)
            {
                if (HasUnsavedConflictEdits == true)
                {
                    SetLocalizedStatusMessage(new LocalizedText("ConflictResolvedExternallyWithUnsavedEdits"));
                    return true;
                }
                ClearDocument();
                SetLocalizedStatusMessage(new LocalizedText("NoUnresolvedConflicts"));
                return true;
            }

            ConflictFileItem previousFile = ConflictFiles.FirstOrDefault(file => file.RelativePath == previousPath);
            if (preserveDraft)
            {
                SetSelectedFile(previousFile);
                if (previousFile == null)
                {
                    SetLocalizedStatusMessage(new LocalizedText("ConflictResolvedExternallyWithUnsavedEdits"));
                }
                return true;
            }
            if (conflictToPreserve != null)
            {
                if (ReferenceEquals(_currentConflict, conflictToPreserve))
                {
                    if (previousFile != null)
                    {
                        SetSelectedFile(previousFile);
                        return true;
                    }
                }
            }
            ConflictFileItem nextFile = previousFile ?? ConflictFiles[0];
            SetSelectedFile(nextFile);
            Task conflictLoadTask = _loadPresenter.LoadCoreAsync(nextFile);
            int loadVersion = _loadVersion;
            try
            {
                await conflictLoadTask;
            }
            catch (GitException exception) when (IsFileWithoutText(exception) == true)
            {
                if (request != _requestVersion)
                {
                    return false;
                }
                if (ReferenceEquals(_repository, repository) == false)
                {
                    return false;
                }
                if (loadVersion != _loadVersion)
                {
                    return true;
                }
                // The list is still valid. Only this file has no text to show, so the other files can be opened.
                ConflictStageResult stageFailure = GetStageFailure();
                ClearDocument();
                if (stageFailure != null)
                {
                    SetStageResult(stageFailure);
                }
                SetLocalizedStatusMessage(new LocalizedText(exception));
                return true;
            }
            catch (Exception exception)
            {
                if (request != _requestVersion)
                {
                    throw;
                }
                if (ReferenceEquals(_repository, repository) == false)
                {
                    throw;
                }
                if (loadVersion != _loadVersion)
                {
                    throw;
                }
                if (ReferenceEquals(_selectedFile, nextFile) == false)
                {
                    throw;
                }
                SetLocalizedStatusMessage(new LocalizedText(exception));
                throw;
            }
            if (request != _requestVersion)
            {
                return false;
            }
            return ReferenceEquals(_repository, repository);
        }

        private static bool IsFileWithoutText(GitException exception)
        {
            if (exception.ErrorCode == "ConflictBinaryFileCannotEdit")
            {
                return true;
            }
            return exception.ErrorCode == "RepositoryConflictInvalidUtf8";
        }

        private ConflictStageResult GetStageFailure()
        {
            if (_stageResult == null)
            {
                return null;
            }
            if (_stageResult.WasStaged == true)
            {
                return null;
            }
            return _stageResult;
        }

        // Only a result that is older than the refresh is removed. A batch that ends now still has to show its result.
        private void RemoveSettledBatchResult(IReadOnlyList<string> paths)
        {
            if (_batchStageResult == null)
            {
                return;
            }
            if (ReferenceEquals(_batchStageResult, _batchStageResultBeforeRefresh) == false)
            {
                return;
            }
            IEnumerable<string> openPaths = _batchStageResult.Files.Where(file => file.WasStaged == false)
                .Select(file => file.Path).Concat(_batchStageResult.Excluded.Keys);
            if (openPaths.Any(path => paths.Contains(path)) == true)
            {
                return;
            }
            SetBatchStageResult(null);
        }

        public void SelectPath(string path)
        {
            ConflictFileItem file = ConflictFiles.FirstOrDefault(item => item.RelativePath == path);
            if (file == null)
            {
                return;
            }
            SelectedFile = file;
        }

        private void SetSelectedFile(ConflictFileItem file)
        {
            _selectedFile = file;
            OnPropertyChanged(nameof(SelectedFile));
        }

        private Task LoadConflictAsync(ConflictFileItem file)
        {
            return _loadPresenter.LoadAsync(file);
        }

        private static LocalizedText DescribeSource(object label, string revision)
        {
            if (string.IsNullOrEmpty(revision) == true)
            {
                return LocalizedText.Lines(label);
            }
            return new LocalizedText("ConflictSourceWithRevision", label, revision);
        }

        private LocalizedText GetOursSource(GitConflictFile conflict)
        {
            if (_isRebaseConflict == true)
            {
                return DescribeSource(new LocalizedText("RebaseTargetSource"), conflict.OursRevision);
            }
            if (_repository.CurrentBranch == "Detached HEAD")
            {
                return DescribeSource(new LocalizedText("ReferenceDetachedHead"), conflict.OursRevision);
            }
            return DescribeSource(_repository.CurrentBranch, conflict.OursRevision);
        }

        private LocalizedText GetTheirsSource(GitConflictFile conflict)
        {
            if (_isRevertConflict == true)
            {
                return new LocalizedText("RevertIncomingIndexSource");
            }
            if (conflict.TheirsRevision == null)
            {
                return new LocalizedText("ConflictIncomingIndexStage3");
            }
            if (_isRebaseConflict == true)
            {
                return DescribeSource(new LocalizedText("RebaseReplaySource"), conflict.TheirsRevision);
            }
            return DescribeSource(new LocalizedText("IncomingChange"), conflict.TheirsRevision);
        }

        internal void ApplyConflictDocument(GitConflictFile conflict, ConflictDocument document, string initialResult,
            bool isRebaseConflict)
        {
            _document = document;
            _currentConflict = conflict;
            OnPropertyChanged(nameof(OursFileStatusText));
            OnPropertyChanged(nameof(TheirsFileStatusText));
            ConflictStageResult failure = GetStageFailure();
            _stagePresenter.Invalidate();
            _isRebaseConflict = isRebaseConflict;
            _isRevertConflict = _isRevertInProgress;
            if (isRebaseConflict)
            {
                _isRevertConflict = false;
            }
            NotifyChangeLabels();
            _choices.Clear();
            _currentHunkIndex = 0;
            CurrentFilePath = conflict.RelativePath;
            _oursSource = GetOursSource(conflict);
            _theirsSource = GetTheirsSource(conflict);
            OnPropertyChanged(nameof(OursSource));
            OnPropertyChanged(nameof(TheirsSource));
            BaseText = conflict.BaseText;
            _renderedResultText = initialResult;
            ResultText = initialResult;
            IsResultFileDeleted = document.IsWholeFileConflict && conflict.WorkingFileExists == false;
            _loadedResultText = ResultText;
            _loadedResultFileDeleted = IsResultFileDeleted;
            OnPropertyChanged(nameof(HasUnsavedConflictEdits));
            // Reading the file again is not an edit, so the reason of a failed stage stays.
            SetStageResult(failure);
            HasDocument = true;
            ShowCurrentHunk();
            SetLocalizedStatusMessage(new LocalizedText("ResolveConflictsPrompt", _document.Hunks.Count));
        }

        private Task ChooseOursAsync()
        {
            return ResolveCurrentAsync(ResolutionChoiceType.Ours);
        }

        private Task ChooseTheirsAsync()
        {
            return ResolveCurrentAsync(ResolutionChoiceType.Theirs);
        }

        private Task ChooseBothAsync()
        {
            return ResolveCurrentAsync(ResolutionChoiceType.Both);
        }

        private Task RemoveBothAsync()
        {
            return ResolveCurrentAsync(ResolutionChoiceType.Remove);
        }

        private async Task ResolveCurrentAsync(ResolutionChoiceType choice)
        {
            if (CanResolveCurrentHunk() == false)
            {
                return;
            }
            GitRepository repository = _repository;
            GitConflictFile conflict = _currentConflict;
            ConflictFileItem selectedFile = _selectedFile;
            ConflictDocument document = _document;
            int hunkIndex = _currentHunkIndex;
            ConflictHunk hunk = document.Hunks[hunkIndex];
            int request = _requestVersion;
            int loadVersion = _loadVersion;
            int editVersion = _resolutionEditVersion;
            string draftText = ResultText;
            bool draftDeleted = IsResultFileDeleted;
            if (draftText != _renderedResultText)
            {
                Func<Task<bool>> confirm = ConfirmChoiceEditDiscardAsync;
                if (confirm == null)
                {
                    return;
                }
                SetResolutionConfirmationPending(true);
                bool confirmed;
                try
                {
                    confirmed = await confirm();
                }
                finally
                {
                    SetResolutionConfirmationPending(false);
                }
                if (confirmed == false)
                {
                    return;
                }
                if (ReferenceEquals(ConfirmChoiceEditDiscardAsync, confirm) == false)
                {
                    return;
                }
            }
            if (CanResolveCurrentHunk() == false)
            {
                return;
            }
            if (request != _requestVersion)
            {
                return;
            }
            if (loadVersion != _loadVersion)
            {
                return;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return;
            }
            if (ReferenceEquals(_currentConflict, conflict) == false)
            {
                return;
            }
            if (ReferenceEquals(_selectedFile, selectedFile) == false)
            {
                return;
            }
            if (ReferenceEquals(_document, document) == false)
            {
                return;
            }
            if (_currentHunkIndex != hunkIndex)
            {
                return;
            }
            if (ReferenceEquals(_document.Hunks[hunkIndex], hunk) == false)
            {
                return;
            }
            if (ResultText != draftText)
            {
                return;
            }
            if (IsResultFileDeleted != draftDeleted)
            {
                return;
            }
            if (_resolutionEditVersion != editVersion)
            {
                return;
            }
            _choices[hunk.Id] = choice;
            _resolutionEditVersion++;
            _renderedResultText = document.Render(_choices);
            ResultText = _renderedResultText;
            IsResultFileDeleted = IsDeletedChoice(choice);
            CurrentChoiceText = GetChoiceName(choice);
            int resolvedCount = _choices.Values.Count(selectedChoice => selectedChoice != ResolutionChoiceType.Unresolved);
            SetLocalizedStatusMessage(new LocalizedText("ConflictsSelectedNotice", resolvedCount, document.Hunks.Count));
            NotifyBatchState();
        }

        private void SetResolutionConfirmationPending(bool value)
        {
            _resolutionConfirmationPending = value;
            NotifyCommandStates();
            NotifyBatchState();
        }

        private bool IsDeletedChoice(ResolutionChoiceType choice)
        {
            if (_document.IsWholeFileConflict == false)
            {
                return false;
            }
            switch (choice)
            {
                case ResolutionChoiceType.Ours:
                    return _currentConflict.HasOurs == false;
                case ResolutionChoiceType.Theirs:
                    return _currentConflict.HasTheirs == false;
                case ResolutionChoiceType.Both:
                    return _currentConflict.HasOurs == false && _currentConflict.HasTheirs == false;
                case ResolutionChoiceType.Remove:
                    return _currentConflict.HasOurs == false || _currentConflict.HasTheirs == false;
                default:
                    return false;
            }
        }

        public async Task<ConflictBatchStageResult> ApplyRemainingAndStageAsync(ResolutionChoiceType choice, string operationName)
        {
            if (CanApplyRemaining == false)
            {
                return null;
            }
            if (choice != ResolutionChoiceType.Remove)
            {
                return await _stagePresenter.ApplyRemainingAndStageAsync(choice, operationName);
            }
            Func<int, Task<bool>> confirm = ConfirmBatchRemoveAsync;
            if (confirm == null)
            {
                return null;
            }
            GitRepository repository = _repository;
            ConflictFileItem[] files = ConflictFiles.ToArray();
            ConflictFileItem selectedFile = _selectedFile;
            GitConflictFile conflict = _currentConflict;
            ConflictDocument document = _document;
            int request = _requestVersion;
            int loadVersion = _loadVersion;
            int editVersion = _resolutionEditVersion;
            string draftText = ResultText;
            bool draftDeleted = IsResultFileDeleted;

            SetResolutionConfirmationPending(true);
            bool confirmed;
            try
            {
                confirmed = await confirm(files.Length);
            }
            finally
            {
                SetResolutionConfirmationPending(false);
            }
            if (confirmed == false)
            {
                return null;
            }
            if (ReferenceEquals(ConfirmBatchRemoveAsync, confirm) == false)
            {
                return null;
            }
            if (CanApplyRemaining == false)
            {
                return null;
            }
            if (request != _requestVersion)
            {
                return null;
            }
            if (loadVersion != _loadVersion)
            {
                return null;
            }
            if (ReferenceEquals(_repository, repository) == false)
            {
                return null;
            }
            if (ConflictFiles.SequenceEqual(files) == false)
            {
                return null;
            }
            if (ReferenceEquals(_selectedFile, selectedFile) == false)
            {
                return null;
            }
            if (ReferenceEquals(_currentConflict, conflict) == false)
            {
                return null;
            }
            if (ReferenceEquals(_document, document) == false)
            {
                return null;
            }
            if (ResultText != draftText)
            {
                return null;
            }
            if (IsResultFileDeleted != draftDeleted)
            {
                return null;
            }
            if (_resolutionEditVersion != editVersion)
            {
                return null;
            }
            return await _stagePresenter.ApplyRemainingAndStageAsync(choice, operationName);
        }

        internal ConflictBatchFileSnapshot CaptureBatchFile()
        {
            if (_currentConflict == null)
            {
                return null;
            }
            if (_document == null)
            {
                return null;
            }
            return new ConflictBatchFileSnapshot(_currentConflict, _document, _choices, ResultText,
                _renderedResultText, IsResultFileDeleted);
        }

        internal void ApplyBatchStageBaseline(ConflictBatchFileSnapshot snapshot,
            IReadOnlyDictionary<int, ResolutionChoiceType> choices, string savedText, bool deleteFile)
        {
            if (ReferenceEquals(_currentConflict, snapshot.Conflict) == false)
            {
                return;
            }
            MarkStageSaved(snapshot.Conflict, savedText, deleteFile);
            if (ResultText != snapshot.ResultText)
            {
                return;
            }
            if (IsResultFileDeleted != snapshot.DeleteFile)
            {
                return;
            }
            if (_choices.Count != snapshot.Choices.Count)
            {
                return;
            }
            foreach (KeyValuePair<int, ResolutionChoiceType> choice in snapshot.Choices)
            {
                if (_choices.TryGetValue(choice.Key, out ResolutionChoiceType current) == false)
                {
                    return;
                }
                if (current != choice.Value)
                {
                    return;
                }
            }
            _choices.Clear();
            foreach (KeyValuePair<int, ResolutionChoiceType> choice in choices)
            {
                _choices.Add(choice.Key, choice.Value);
            }
            _renderedResultText = savedText;
            ResultText = savedText;
            IsResultFileDeleted = deleteFile;
            ShowCurrentHunk();
        }

        internal void SetBatchStageResult(ConflictBatchStageResult result)
        {
            if (SetProperty(ref _batchStageResult, result, nameof(BatchStageResult)) == false)
            {
                return;
            }
            OnPropertyChanged(nameof(HasBatchStageResult));
            OnPropertyChanged(nameof(HasBatchStageIssues));
        }

        internal void SetBatchStaging(bool value)
        {
            SetProperty(ref _isBatchStaging, value, nameof(IsBatchStaging));
            NotifyBatchState();
        }

        private void PreviousHunk()
        {
            if (CanMoveToPreviousHunk() == false)
            {
                return;
            }
            _currentHunkIndex--;
            ShowCurrentHunk();
        }

        private void NextHunk()
        {
            if (CanMoveToNextHunk() == false)
            {
                return;
            }
            _currentHunkIndex++;
            ShowCurrentHunk();
        }

        private void ShowCurrentHunk()
        {
            if (_document == null)
            {
                return;
            }
            ConflictHunk hunk = _document.Hunks[_currentHunkIndex];
            OursText = hunk.OursText;
            TheirsText = hunk.TheirsText;
            SetLocalizedCurrentChoiceText(new LocalizedText("NoChoiceYet"));
            if (_choices.TryGetValue(hunk.Id, out ResolutionChoiceType choice) == true)
            {
                CurrentChoiceText = GetChoiceName(choice);
            }
            OnPropertyChanged(nameof(CurrentHunkText));
            NotifyCommandStates();
            NotifyBatchState();
        }

        public Task<ConflictStageResult> SaveAndStageAsync(string operationName)
        {
            return _stagePresenter.SaveAndStageAsync(operationName);
        }

        internal void SetStageResult(ConflictStageResult result)
        {
            if (SetProperty(ref _stageResult, result, nameof(StageResult)) == false)
            {
                return;
            }
            OnPropertyChanged(nameof(HasStageResult));
            OnPropertyChanged(nameof(HasGeneralStatus));
        }

        internal void MarkStageSaved(GitConflictFile conflict, string resultText, bool deleteFile)
        {
            if (ReferenceEquals(_currentConflict, conflict) == false)
            {
                return;
            }
            // The saved snapshot becomes the baseline; later edits stay in ResultText.
            _loadedResultText = resultText;
            _loadedResultFileDeleted = deleteFile;
            OnPropertyChanged(nameof(HasUnsavedConflictEdits));
        }

        internal void BeginStageRequest(bool ownsView)
        {
            _activeSaveCount++;
            OnPropertyChanged(nameof(IsSaving));
            if (ownsView)
            {
                _loadVersion++;
                IsBusy = true;
            }
        }

        internal void EndStageRequest(bool ownsView)
        {
            _activeSaveCount--;
            OnPropertyChanged(nameof(IsSaving));
            if (ownsView)
            {
                IsBusy = IsBatchStaging;
            }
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
            if (string.Equals(_repository.RootPath, state.RepositoryRoot, _pathComparison) == false)
            {
                return;
            }
            string status = state.RunningOperationName;
            if (state.PendingCount > 0)
            {
                if (status.Length > 0)
                {
                    status += " · ";
                }
                status += $"+{state.PendingCount}";
            }
            SetQueueStatusText(status);
        }

        private void SetQueueStatusText(string status)
        {
            if (_queueStatusText == status)
            {
                return;
            }
            _queueStatusText = status;
            OnPropertyChanged(nameof(QueueStatusText));
            OnPropertyChanged(nameof(HasQueueStatus));
        }

        private void ClearDocument()
        {
            _document = null;
            _currentHunkIndex = 0;
            _currentConflict = null;
            OnPropertyChanged(nameof(OursFileStatusText));
            OnPropertyChanged(nameof(TheirsFileStatusText));
            _stagePresenter.Invalidate();
            _isRebaseConflict = false;
            _isRevertConflict = false;
            NotifyChangeLabels();
            _choices.Clear();
            HasDocument = false;
            SetLocalizedCurrentFilePath(new LocalizedText("SelectConflictFile"));
            _oursSource = new LocalizedText("CurrentChange");
            _theirsSource = new LocalizedText("IncomingChange");
            OnPropertyChanged(nameof(OursSource));
            OnPropertyChanged(nameof(TheirsSource));
            OursText = string.Empty;
            TheirsText = string.Empty;
            BaseText = string.Empty;
            ResultText = string.Empty;
            IsResultFileDeleted = false;
            _loadedResultText = string.Empty;
            _loadedResultFileDeleted = false;
            _renderedResultText = string.Empty;
            OnPropertyChanged(nameof(HasUnsavedConflictEdits));
            SetLocalizedCurrentChoiceText(new LocalizedText("NoChoiceYet"));
            OnPropertyChanged(nameof(CurrentHunkText));
            NotifyBatchState();
        }

        private bool CanMoveToPreviousHunk()
        {
            if (HasDocument == false)
            {
                return false;
            }
            if (_document == null)
            {
                return false;
            }
            if (_currentHunkIndex >= _document.Hunks.Count)
            {
                return false;
            }
            return _currentHunkIndex > 0;
        }

        private bool CanMoveToNextHunk()
        {
            if (HasDocument == false)
            {
                return false;
            }
            if (_document == null)
            {
                return false;
            }
            return _currentHunkIndex < _document.Hunks.Count - 1;
        }

        private bool CanResolveCurrentHunk()
        {
            if (_resolutionConfirmationPending == true)
            {
                return false;
            }
            if (HasDocument == false)
            {
                return false;
            }
            if (_document == null)
            {
                return false;
            }
            if (_currentHunkIndex < 0)
            {
                return false;
            }
            return _currentHunkIndex < _document.Hunks.Count;
        }

        public bool CanSaveAndStage
        {
            get
            {
                if (HasDocument == false)
                {
                    return false;
                }
                if (ConflictFiles.Count == 0)
                {
                    return false;
                }
                if (_currentConflict == null)
                {
                    return false;
                }
                return ConflictFiles.Any(file => file.RelativePath == _currentConflict.RelativePath);
            }
        }

        private void NotifyCommandStates()
        {
            PreviousHunkCommand.NotifyCanExecuteChanged();
            NextHunkCommand.NotifyCanExecuteChanged();
            ChooseOursCommand.NotifyCanExecuteChanged();
            ChooseTheirsCommand.NotifyCanExecuteChanged();
            ChooseBothCommand.NotifyCanExecuteChanged();
            RemoveBothCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(CanSaveAndStage));
        }

        private void NotifyBatchState()
        {
            OnPropertyChanged(nameof(ConflictBatchCurrentFileText));
            OnPropertyChanged(nameof(ConflictSelectionSummaryText));
            OnPropertyChanged(nameof(CanApplyRemaining));
        }

        private void NotifyChangeLabels()
        {
            OnPropertyChanged(nameof(IsRebaseConflict));
            OnPropertyChanged(nameof(CurrentChangeLabel));
            OnPropertyChanged(nameof(IncomingChangeLabel));
            OnPropertyChanged(nameof(UseCurrentChangeLabel));
            OnPropertyChanged(nameof(UseIncomingChangeLabel));
            OnPropertyChanged(nameof(UseBothTooltip));
        }

        public override void RefreshLocalization()
        {
            if (_document != null)
            {
                ConflictHunk hunk = _document.Hunks[_currentHunkIndex];
                if (_choices.TryGetValue(hunk.Id, out ResolutionChoiceType choice))
                {
                    CurrentChoiceText = GetChoiceName(choice);
                }
            }
            foreach (ConflictFileItem file in ConflictFiles)
            {
                file.RefreshLocalization();
            }
            base.RefreshLocalization();
        }

        private string GetChoiceName(ResolutionChoiceType choice)
        {
            switch (choice)
            {
                case ResolutionChoiceType.Ours:
                    return UseCurrentChangeLabel;
                case ResolutionChoiceType.Theirs:
                    return UseIncomingChangeLabel;
                case ResolutionChoiceType.Both:
                    return _stringHelper.GetString("UseBoth");
                case ResolutionChoiceType.Remove:
                    return _stringHelper.GetString("RemoveBoth");
                default:
                    return _stringHelper.GetString("NoChoiceYet");
            }
        }
    }
}
