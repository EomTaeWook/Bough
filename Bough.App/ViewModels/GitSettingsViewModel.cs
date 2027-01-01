using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bough.App.Controls;
using Bough.App.Appearance;
using Bough.App.Commands;
using Bough.App.Interfaces;
using Bough.App.Localization;
using Bough.Core.Git;
using Bough.Core.Git.Models;
using Bough.Core.Internals;
using Bough.App.Infrastructure.Updates;
using Bough.App.Internals;
using Bough.App.Presenters;
using Bough.App.ViewModels.Models;

namespace Bough.App.ViewModels
{
    public class GitSettingsViewModel : ViewModelBase
    {
        private static readonly string _globalConfigQueueRoot = Path.Combine(Path.GetTempPath(), "Bough", "global-git-config-queue");
        private readonly GitSettingsService _settingsService;
        private readonly GitHubAccountService _gitHubAccountService;
        private readonly StringHelper _stringHelper;
        private readonly GitErrorLocalizer _errorLocalizer;
        private readonly AppearanceThemeService _appearanceTheme;
        private readonly LanguageSelectionPresenter _languagePresenter;
        private readonly GitOperationQueue _operationQueue;
        private readonly GitExecutablePresenter _gitExecutablePresenter;
        private readonly GitRemoteSettingsPresenter _remoteSettingsPresenter;
        private readonly RemoteAutoFetchSettingsPresenter _autoFetchPresenter;
        private readonly Dictionary<string, GitRemote> _remotes = new(StringComparer.Ordinal);
        private readonly ObservableCollection<GitHubRemoteAccountItem> _gitHubRemotes;
        private readonly Dictionary<string, string> _displayLabels = new();
        private GitRepository _repository;
        private string _accountRepositoryText = string.Empty;
        private string _gitPathInput;
        private string _gitVersion;
        private string _localName;
        private string _localEmail;
        private string _globalName;
        private string _globalEmail;
        private string _authorStatus;
        private string _statusMessage;
        private GitExecutableActionResult _gitPathResult;
        private readonly Dictionary<GitSettingsDisplayTarget, GitSettingsDisplayResult> _areaResults = new();
        private GitSettingsDisplayResult _displayResult;
        private GitSettingsDisplayResult _statusResult;
        private bool _isStatusDismissed;
        private string _accountStatusText = string.Empty;
        private string _appearanceStatus = string.Empty;
        private string _languageStatus = string.Empty;
        private bool _remoteOperationBusy;
        private bool _accountLoginRunning;
        private int _pendingAccountSelections;
        private int _pendingSaves;
        private CancellationTokenSource _accountCancellation;
        private GitSettingsSnapshot _loadedSettings;
        private GitSettingsDisplayResult _readFailure;
        private bool _isBusy;
        private bool _isSavingAutoFetchSettings;
        private int _requestVersion;
        private int _localNameEditVersion;
        private int _localEmailEditVersion;
        private int _globalNameEditVersion;
        private int _globalEmailEditVersion;

        public GitSettingsViewModel(GitSettingsService settingsService, GitHubAccountService gitHubAccountService, StringHelper stringHelper, AppearanceThemeService appearanceTheme, GitErrorLocalizer errorLocalizer, GitOperationQueue operationQueue, LanguageSelectionPresenter languagePresenter, ApplicationUpdateService applicationUpdateService, IApplicationUpdateRestart applicationUpdateRestart, RemoteAutoFetchSettingsPresenter autoFetchPresenter)
        {
            _settingsService = settingsService;
            _gitHubAccountService = gitHubAccountService;
            _stringHelper = stringHelper;
            AppUpdate = new AppUpdateViewModel(stringHelper, applicationUpdateService, applicationUpdateRestart);
            _errorLocalizer = errorLocalizer;
            _appearanceTheme = appearanceTheme;
            _languagePresenter = languagePresenter;
            _operationQueue = operationQueue;
            _gitExecutablePresenter = new GitExecutablePresenter(settingsService);
            _remoteSettingsPresenter = new GitRemoteSettingsPresenter(gitHubAccountService, operationQueue);
            _autoFetchPresenter = autoFetchPresenter;
            _appearanceTheme.ThemeChanged += OnAppearanceThemeChanged;
            _settingsService.DefaultPullStrategyChanged += OnDefaultPullStrategyChanged;
            _gitPathInput = settingsService.ConfiguredGitPath;
            _gitVersion = string.Empty;
            _localName = string.Empty;
            _localEmail = string.Empty;
            _globalName = string.Empty;
            _globalEmail = string.Empty;
            _authorStatus = string.Empty;
            _statusMessage = string.Empty;
            _gitHubRemotes = [];
            GitHubRemotes = new ReadOnlyObservableCollection<GitHubRemoteAccountItem>(_gitHubRemotes);
            TestGitCommand = new AsyncRelayCommand(TestGitAsync, CanRun);
            SaveGitPathCommand = new AsyncRelayCommand(SaveGitPathAsync, CanRun);
            RefreshCommand = new AsyncRelayCommand(RefreshAsync, CanUseRepository);
            SaveLocalAuthorCommand = new QueuedAsyncRelayCommand(SaveLocalAuthorAsync, CanQueueRepositoryMutation, exception => ShowDisplayError(GitSettingsDisplayTarget.Status, exception));
            SaveGlobalAuthorCommand = new QueuedAsyncRelayCommand(SaveGlobalAuthorAsync, CanQueueRepositoryMutation, exception => ShowDisplayError(GitSettingsDisplayTarget.Status, exception));
        }

        public event Action<LocalizedText> EarlierActionFailed;
        public AppUpdateViewModel AppUpdate { get; }
        public GitRepository CurrentRepository { get { return _repository; } }
        public string AccountRepositoryText { get { return _accountRepositoryText; } }
        public ReadOnlyObservableCollection<GitHubRemoteAccountItem> GitHubRemotes { get; }
        public string AccountStatusText { get { return _accountStatusText; } private set { SetProperty(ref _accountStatusText, value); } }
        public string AppearanceHeading { get { return GetDisplayLabel(nameof(AppearanceHeading)); } }
        public string LanguageHeading { get { return GetDisplayLabel(nameof(LanguageHeading)); } }
        public string LanguageDescription { get { return GetDisplayLabel(nameof(LanguageDescription)); } }
        public string KoreanLanguageLabel { get { return GetDisplayLabel(nameof(KoreanLanguageLabel)); } }
        public string EnglishLanguageLabel { get { return GetDisplayLabel(nameof(EnglishLanguageLabel)); } }
        public string LanguageStatus { get { return _languageStatus; } private set { SetProperty(ref _languageStatus, value); } }
        public bool IsKoreanLanguage { get { return _stringHelper.Language == StringLanguage.Korean; } }
        public bool IsEnglishLanguage { get { return _stringHelper.Language == StringLanguage.English; } }
        public string AppearanceDescription { get { return GetDisplayLabel(nameof(AppearanceDescription)); } }
        public string AppearanceLightLabel { get { return GetDisplayLabel(nameof(AppearanceLightLabel)); } }
        public string AppearanceDarkLabel { get { return GetDisplayLabel(nameof(AppearanceDarkLabel)); } }
        public string AppearanceSystemLabel { get { return GetDisplayLabel(nameof(AppearanceSystemLabel)); } }
        public string DefaultPullStrategyHeading { get { return GetDisplayLabel(nameof(DefaultPullStrategyHeading)); } }
        public string DefaultPullStrategyDescription { get { return GetDisplayLabel(nameof(DefaultPullStrategyDescription)); } }
        public string DefaultPullScopeHeading { get { return GetDisplayLabel(nameof(DefaultPullScopeHeading)); } }
        public string DefaultPullRepositoryLabel { get { return GetDisplayLabel(nameof(DefaultPullRepositoryLabel)); } }
        public string DefaultPullSubmodulesLabel { get { return GetDisplayLabel(nameof(DefaultPullSubmodulesLabel)); } }
        public string DefaultPushScopeHeading { get { return GetDisplayLabel(nameof(DefaultPushScopeHeading)); } }
        public string DefaultPushScopeDescription { get { return GetDisplayLabel(nameof(DefaultPushScopeDescription)); } }
        public string PushAfterCommitHeading { get { return GetDisplayLabel(nameof(PushAfterCommitHeading)); } }
        public string PushAfterCommitDescription { get { return GetDisplayLabel(nameof(PushAfterCommitDescription)); } }
        public string PushAfterCommitEnabledLabel { get { return GetDisplayLabel(nameof(PushAfterCommitEnabledLabel)); } }
        public string AutoFetchHeading { get { return GetDisplayLabel(nameof(AutoFetchHeading)); } }
        public string AutoFetchDescription { get { return GetDisplayLabel(nameof(AutoFetchDescription)); } }
        public string AutoFetchEnabledLabel { get { return GetDisplayLabel(nameof(AutoFetchEnabledLabel)); } }
        public string AutoFetchIntervalLabel { get { return GetDisplayLabel(nameof(AutoFetchIntervalLabel)); } }
        public string AutoFetch1MinuteLabel { get { return GetDisplayLabel(nameof(AutoFetch1MinuteLabel)); } }
        public string AutoFetch5MinuteLabel { get { return GetDisplayLabel(nameof(AutoFetch5MinuteLabel)); } }
        public string AutoFetch10MinuteLabel { get { return GetDisplayLabel(nameof(AutoFetch10MinuteLabel)); } }
        public string AutoFetch30MinuteLabel { get { return GetDisplayLabel(nameof(AutoFetch30MinuteLabel)); } }
        public string PullStrategyFastForwardOnlyLabel { get { return GetDisplayLabel(nameof(PullStrategyFastForwardOnlyLabel)); } }
        public string PullStrategyMergeLabel { get { return GetDisplayLabel(nameof(PullStrategyMergeLabel)); } }
        public string PullStrategyRebaseLabel { get { return GetDisplayLabel(nameof(PullStrategyRebaseLabel)); } }
        public string SettingsTitle { get { return GetDisplayLabel(nameof(SettingsTitle)); } }
        public string GitSettingsHint { get { return GetDisplayLabel(nameof(GitSettingsHint)); } }
        public string RefreshLabel { get { return GetDisplayLabel(nameof(RefreshLabel)); } }
        public string GitExecutableHeading { get { return GetDisplayLabel(nameof(GitExecutableHeading)); } }
        public string GitPathHint { get { return GetDisplayLabel(nameof(GitPathHint)); } }
        public string GitPathPlaceholder { get { return GetDisplayLabel(nameof(GitPathPlaceholder)); } }
        public string BrowseGitLabel { get { return GetDisplayLabel(nameof(BrowseGitLabel)); } }
        public string TestGitLabel { get { return GetDisplayLabel(nameof(TestGitLabel)); } }
        public string SaveGitPathLabel { get { return GetDisplayLabel(nameof(SaveGitPathLabel)); } }
        public string CommitAuthorHeading { get { return GetDisplayLabel(nameof(CommitAuthorHeading)); } }
        public string LocalAuthorHeading { get { return GetDisplayLabel(nameof(LocalAuthorHeading)); } }
        public string SaveLocalAuthorLabel { get { return GetDisplayLabel(nameof(SaveLocalAuthorLabel)); } }
        public string GlobalAuthorHeading { get { return GetDisplayLabel(nameof(GlobalAuthorHeading)); } }
        public string SaveGlobalAuthorLabel { get { return GetDisplayLabel(nameof(SaveGlobalAuthorLabel)); } }
        public string AccountsHeading { get { return GetDisplayLabel(nameof(AccountsHeading)); } }
        public string AccountsDescription { get { return GetDisplayLabel(nameof(AccountsDescription)); } }
        public string AccountsPurpose { get { return GetDisplayLabel(nameof(AccountsPurpose)); } }
        public string AccountsQueueHint { get { return GetDisplayLabel(nameof(AccountsQueueHint)); } }
        public string GeneralTabLabel { get { return GetDisplayLabel(nameof(GeneralTabLabel)); } }
        public string GitTabLabel { get { return GetDisplayLabel(nameof(GitTabLabel)); } }
        public string AppUpdateTabLabel { get { return GetDisplayLabel(nameof(AppUpdateTabLabel)); } }

        private string GetDisplayLabel(string propertyName)
        {
            if (_displayLabels.TryGetValue(propertyName, out string value))
            {
                return value;
            }
            return string.Empty;
        }

        public void SetDisplayLabels(IReadOnlyDictionary<string, string> labels)
        {
            foreach (KeyValuePair<string, string> label in labels)
            {
                _displayLabels[label.Key] = label.Value;
                OnPropertyChanged(label.Key);
            }
        }

        public void SetAccountRepositoryText(string value)
        {
            SetProperty(ref _accountRepositoryText, value, nameof(AccountRepositoryText));
        }
        public string AppearanceStatus { get { return _appearanceStatus; } private set { SetProperty(ref _appearanceStatus, value); } }
        public bool IsLightAppearance { get { return _appearanceTheme.SelectedMode == AppearanceThemeMode.Light; } }
        public bool IsDarkAppearance { get { return _appearanceTheme.SelectedMode == AppearanceThemeMode.Dark; } }
        public bool IsSystemAppearance { get { return _appearanceTheme.SelectedMode == AppearanceThemeMode.System; } }
        public bool IsFastForwardOnlyPull { get { return _settingsService.DefaultPullStrategy == GitPullStrategy.FastForwardOnly; } }
        public bool IsMergePull { get { return _settingsService.DefaultPullStrategy == GitPullStrategy.Merge; } }
        public bool IsRebasePull { get { return _settingsService.DefaultPullStrategy == GitPullStrategy.Rebase; } }
        public bool IsDefaultPullRepositoryOnly { get { return DefaultPullIncludesSubmodules == false; } }
        public bool DefaultPullIncludesSubmodules { get { return _settingsService.DefaultPullIncludesSubmodules; } }
        public bool IsDefaultPushRepositoryOnly { get { return DefaultPushIncludesSubmodules == false; } }
        public bool DefaultPushIncludesSubmodules { get { return _settingsService.DefaultPushIncludesSubmodules; } }
        public bool PushAfterCommitEnabled { get { return _settingsService.PushAfterCommit; } }
        public bool AutoFetchEnabled
        {
            get
            {
                return _settingsService.AutoFetchEnabled;
            }
        }

        public int AutoFetchIntervalMinutes
        {
            get
            {
                return _settingsService.AutoFetchIntervalMinutes;
            }
        }

        public bool IsAutoFetch1Minute
        {
            get
            {
                return AutoFetchIntervalMinutes == 1;
            }
        }

        public bool IsAutoFetch5Minutes
        {
            get
            {
                return AutoFetchIntervalMinutes == 5;
            }
        }

        public bool IsAutoFetch10Minutes
        {
            get
            {
                return AutoFetchIntervalMinutes == 10;
            }
        }

        public bool IsAutoFetch30Minutes
        {
            get
            {
                return AutoFetchIntervalMinutes == 30;
            }
        }

        public bool CanChangeAutoFetchSettings
        {
            get
            {
                return _isSavingAutoFetchSettings == false;
            }
        }
        public bool IsRemoteOperationBusy { get { return _remoteOperationBusy; } }

        public async Task SelectLanguageAsync(StringLanguage language)
        {
            try
            {
                await _languagePresenter.SelectAsync(language);
                ShowDisplayResult(GitSettingsDisplayTarget.Language, "AppLanguageSaved");
            }
            catch (Exception exception)
            {
                ShowDisplayError(GitSettingsDisplayTarget.Language, exception);
            }
            finally
            {
                OnPropertyChanged(nameof(IsKoreanLanguage));
                OnPropertyChanged(nameof(IsEnglishLanguage));
            }
        }

        public async Task SelectAppearanceAsync(AppearanceThemeMode mode)
        {
            try
            {
                await _appearanceTheme.SetThemeAsync(mode);
                ShowDisplayResult(GitSettingsDisplayTarget.Appearance, string.Empty);
            }
            catch (Exception exception)
            {
                ShowDisplayError(GitSettingsDisplayTarget.Appearance, exception);
            }
        }

        private void OnAppearanceThemeChanged(AppearanceThemeMode mode)
        {
            OnPropertyChanged(nameof(IsLightAppearance));
            OnPropertyChanged(nameof(IsDarkAppearance));
            OnPropertyChanged(nameof(IsSystemAppearance));
        }

        public void SelectDefaultPullStrategy(GitPullStrategy strategy)
        {
            try
            {
                _settingsService.SaveDefaultPullStrategy(strategy);
                ShowDisplayResult(GitSettingsDisplayTarget.Status, "DefaultPullStrategySaved", strategy);
            }
            catch (Exception exception)
            {
                ShowDisplayError(GitSettingsDisplayTarget.Status, exception);
            }
        }

        public bool SelectDefaultPullScope(bool includeSubmodules)
        {
            if (DefaultPullIncludesSubmodules == includeSubmodules)
            {
                return true;
            }

            try
            {
                _settingsService.SaveDefaultPullIncludesSubmodules(includeSubmodules);
            }
            catch (Exception exception)
            {
                ShowDisplayError(GitSettingsDisplayTarget.Status, exception);
                return false;
            }

            OnPropertyChanged(nameof(IsDefaultPullRepositoryOnly));
            OnPropertyChanged(nameof(DefaultPullIncludesSubmodules));
            ShowDisplayResult(GitSettingsDisplayTarget.Status, "DefaultPullScopeSaved", includeSubmodules);
            return true;
        }

        public bool SelectDefaultPushScope(bool includeSubmodules)
        {
            if (DefaultPushIncludesSubmodules == includeSubmodules)
            {
                return true;
            }

            try
            {
                _settingsService.SaveDefaultPushIncludesSubmodules(includeSubmodules);
            }
            catch (Exception exception)
            {
                ShowDisplayError(GitSettingsDisplayTarget.Status, exception);
                return false;
            }

            OnPropertyChanged(nameof(IsDefaultPushRepositoryOnly));
            OnPropertyChanged(nameof(DefaultPushIncludesSubmodules));
            ShowDisplayResult(GitSettingsDisplayTarget.Status, "DefaultPushScopeSaved", includeSubmodules);
            return true;
        }

        public bool SelectPushAfterCommit(bool enabled)
        {
            if (PushAfterCommitEnabled == enabled)
            {
                return true;
            }

            try
            {
                _settingsService.SavePushAfterCommit(enabled);
            }
            catch (Exception exception)
            {
                ShowDisplayError(GitSettingsDisplayTarget.Status, exception);
                return false;
            }

            OnPropertyChanged(nameof(PushAfterCommitEnabled));
            ShowDisplayResult(GitSettingsDisplayTarget.Status, "PushAfterCommitSaved");
            return true;
        }

        public Task SelectAutoFetchSettingsAsync(bool enabled, int intervalMinutes)
        {
            return _autoFetchPresenter.SelectAsync(this, enabled, intervalMinutes);
        }

        public Task WaitForAutoFetchSettingsSaveAsync()
        {
            return _autoFetchPresenter.WaitForSaveAsync();
        }

        public void AttachAutoFetchSettings()
        {
            _autoFetchPresenter.Attach(this);
        }

        public void DetachAutoFetchSettings()
        {
            _autoFetchPresenter.Detach(this);
        }

        internal void SetAutoFetchSettingsSaving(bool value)
        {
            SetProperty(ref _isSavingAutoFetchSettings, value, nameof(CanChangeAutoFetchSettings));
        }

        internal void ApplyAutoFetchSettingsResult(GitSettingsDisplayResult result)
        {
            DisplayResult = result;
        }

        internal void RefreshAutoFetchSettings()
        {
            OnPropertyChanged(nameof(AutoFetchEnabled));
            OnPropertyChanged(nameof(AutoFetchIntervalMinutes));
            OnPropertyChanged(nameof(IsAutoFetch1Minute));
            OnPropertyChanged(nameof(IsAutoFetch5Minutes));
            OnPropertyChanged(nameof(IsAutoFetch10Minutes));
            OnPropertyChanged(nameof(IsAutoFetch30Minutes));
        }

        private void OnDefaultPullStrategyChanged(GitPullStrategy strategy)
        {
            OnPropertyChanged(nameof(IsFastForwardOnlyPull));
            OnPropertyChanged(nameof(IsMergePull));
            OnPropertyChanged(nameof(IsRebasePull));
        }

        public AsyncRelayCommand TestGitCommand { get; }
        public AsyncRelayCommand SaveGitPathCommand { get; }
        public AsyncRelayCommand RefreshCommand { get; }
        public QueuedAsyncRelayCommand SaveLocalAuthorCommand { get; }
        public QueuedAsyncRelayCommand SaveGlobalAuthorCommand { get; }
        public string GitPathInput
        {
            get { return _gitPathInput; }
            set
            {
                if (SetProperty(ref _gitPathInput, value) == false)
                {
                    return;
                }

                _gitExecutablePresenter.Invalidate();
                GitPathResult = null;
                GitVersion = string.Empty;
                DisplayResult = null;
                StatusMessage = string.Empty;
            }
        }
        public string GitVersion { get { return _gitVersion; } private set { SetProperty(ref _gitVersion, value); } }
        public GitExecutableActionResult GitPathResult
        {
            get { return _gitPathResult; }
            private set
            {
                if (value != null)
                {
                    _statusResult = null;
                    _isStatusDismissed = false;
                }
                SetProperty(ref _gitPathResult, value);
            }
        }
        public GitSettingsDisplayResult DisplayResult
        {
            get { return _displayResult; }
            private set
            {
                if (value == null)
                {
                    _statusResult = null;
                }
                else if (value.Target == GitSettingsDisplayTarget.Status)
                {
                    _statusResult = value;
                    _isStatusDismissed = false;
                }
                else if (value.Target == GitSettingsDisplayTarget.Account)
                {
                    value.Account.DisplayResult = value;
                }
                else
                {
                    _areaResults[value.Target] = value;
                }
                SetProperty(ref _displayResult, value);
            }
        }
        public GitSettingsDisplayResult StatusResult { get { return _statusResult; } }

        // Every area of the screen keeps its own last result, so all of them follow a change of the language.
        internal IReadOnlyList<GitSettingsDisplayResult> GetShownResults()
        {
            List<GitSettingsDisplayResult> results = new();
            if (_statusResult != null)
            {
                results.Add(_statusResult);
            }
            results.AddRange(_areaResults.Values);
            results.AddRange(_gitHubRemotes.Select(item => item.DisplayResult).Where(result => result != null));
            return results;
        }

        internal void AddWorkMessages(List<WorkMessage> messages)
        {
            if (_gitPathResult != null)
            {
                AddWorkMessage(messages, _gitPathResult, _gitPathResult.Error);
            }
            if (_statusResult != null)
            {
                AddWorkMessage(messages, _statusResult, _statusResult.Error);
                AddWorkMessage(messages, _statusResult, _statusResult.RefreshError);
            }
            if (_displayResult == null)
            {
                return;
            }
            if (ReferenceEquals(_displayResult, _statusResult) == true)
            {
                return;
            }
            AddWorkMessage(messages, _displayResult, _displayResult.Error);
            AddWorkMessage(messages, _displayResult, _displayResult.RefreshError);
        }

        private void AddWorkMessage(List<WorkMessage> messages, object result, Exception error)
        {
            if (error != null)
            {
                messages.Add(new WorkMessage(result, new LocalizedText(error)));
            }
        }

        // A path result clears the status result, so a status result is always the newer one.
        internal bool HasStatusError
        {
            get
            {
                if (_statusResult != null)
                {
                    if (_statusResult.Error != null)
                    {
                        return true;
                    }
                    return _statusResult.RefreshError != null;
                }
                if (_gitPathResult == null)
                {
                    return false;
                }
                return _gitPathResult.Error != null;
            }
        }

        // The view shows the kept results again in another language or when it opens, but only a new one after the user closed them.
        internal void DismissStatusMessage()
        {
            _isStatusDismissed = true;
            StatusMessage = string.Empty;
        }

        internal StringHelper Strings { get { return _stringHelper; } }
        internal GitErrorLocalizer Errors { get { return _errorLocalizer; } }

        public void SetGitPathStatusMessage(GitExecutableActionResult result, string message)
        {
            if (ReferenceEquals(GitPathResult, result) == false)
            {
                return;
            }
            if (_isStatusDismissed == true)
            {
                return;
            }

            StatusMessage = message;
        }

        public void SetDisplayMessage(GitSettingsDisplayResult result, string message)
        {
            if (result.Target == GitSettingsDisplayTarget.Status)
            {
                if (ReferenceEquals(StatusResult, result) == false)
                {
                    return;
                }
                if (_isStatusDismissed == true)
                {
                    return;
                }
                StatusMessage = message;
                return;
            }
            if (result.Target == GitSettingsDisplayTarget.Account)
            {
                if (ReferenceEquals(result.Account.DisplayResult, result) == true)
                {
                    result.Account.StatusText = message;
                }
                return;
            }
            _areaResults.TryGetValue(result.Target, out GitSettingsDisplayResult areaResult);
            if (ReferenceEquals(areaResult, result) == false)
            {
                return;
            }

            if (result.Target == GitSettingsDisplayTarget.Language)
            {
                LanguageStatus = message;
                return;
            }
            if (result.Target == GitSettingsDisplayTarget.Appearance)
            {
                AppearanceStatus = message;
                return;
            }
            AccountStatusText = message;
        }

        public void SetAuthorStatusText(string message)
        {
            AuthorStatus = message;
        }

        private void ShowDisplayResult(GitSettingsDisplayTarget target, string code, params object[] arguments)
        {
            DisplayResult = new GitSettingsDisplayResult(target, code, arguments, null, null);
        }

        private void ShowDisplayError(GitSettingsDisplayTarget target, Exception error)
        {
            DisplayResult = new GitSettingsDisplayResult(target, string.Empty, Array.Empty<object>(), error, null);
        }

        private void ShowAccountResult(GitHubRemoteAccountItem account, string code, params object[] arguments)
        {
            DisplayResult = new GitSettingsDisplayResult(GitSettingsDisplayTarget.Account, code, arguments, null, account);
        }

        private void ShowAccountError(GitHubRemoteAccountItem account, Exception error)
        {
            DisplayResult = new GitSettingsDisplayResult(GitSettingsDisplayTarget.Account, string.Empty, Array.Empty<object>(), error, account);
        }
        public string LocalName
        {
            get { return _localName; }
            set
            {
                if (SetProperty(ref _localName, value))
                {
                    _localNameEditVersion++;
                }
            }
        }
        public string LocalEmail
        {
            get { return _localEmail; }
            set
            {
                if (SetProperty(ref _localEmail, value))
                {
                    _localEmailEditVersion++;
                }
            }
        }
        public string GlobalName
        {
            get { return _globalName; }
            set
            {
                if (SetProperty(ref _globalName, value))
                {
                    _globalNameEditVersion++;
                }
            }
        }
        public string GlobalEmail
        {
            get { return _globalEmail; }
            set
            {
                if (SetProperty(ref _globalEmail, value))
                {
                    _globalEmailEditVersion++;
                }
            }
        }
        public string AuthorStatus { get { return _authorStatus; } private set { SetProperty(ref _authorStatus, value); } }
        public string StatusMessage { get { return _statusMessage; } private set { SetProperty(ref _statusMessage, value); } }

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (SetProperty(ref _isBusy, value) == true)
                {
                    TestGitCommand.NotifyCanExecuteChanged();
                    SaveGitPathCommand.NotifyCanExecuteChanged();
                    RefreshCommand.NotifyCanExecuteChanged();
                    SaveLocalAuthorCommand.NotifyCanExecuteChanged();
                    SaveGlobalAuthorCommand.NotifyCanExecuteChanged();
                    UpdateAccountAvailability();
                }
            }
        }

        // These actions read the settings again when they end, so another read must not take over their result.
        private bool HasRunningAction
        {
            get
            {
                if (_accountLoginRunning == true)
                {
                    return true;
                }
                if (_pendingAccountSelections > 0)
                {
                    return true;
                }
                return _pendingSaves > 0;
            }
        }

        // A refresh reads the saved values again and keeps the text being typed and the last result.
        public async Task RefreshRepositoryAsync(GitRepository repository)
        {
            if (IsCurrentRepository(repository) == false)
            {
                await SetRepositoryAsync(repository);
                return;
            }
            _repository = repository;
            OnPropertyChanged(nameof(CurrentRepository));
            if (HasRunningAction == true)
            {
                return;
            }
            await RefreshCoreAsync(false, keepInput: true);
        }

        public async Task SetRepositoryAsync(GitRepository repository)
        {
            if (HasRunningAction == true)
            {
                if (repository != null)
                {
                    if (IsCurrentRepository(repository) == true)
                    {
                        // Opening this screen again must not cancel a sign-in that waits for the browser.
                        _repository = repository;
                        OnPropertyChanged(nameof(CurrentRepository));
                        return;
                    }
                }
            }
            _requestVersion++;
            _accountCancellation?.Cancel();
            _repository = repository;
            OnPropertyChanged(nameof(CurrentRepository));
            DisplayResult = null;
            StatusMessage = string.Empty;
            SaveLocalAuthorCommand.NotifyCanExecuteChanged();
            SaveGlobalAuthorCommand.NotifyCanExecuteChanged();
            ClearRepositoryValues();
            if (repository == null)
            {
                IsBusy = false;
                return;
            }

            await RefreshCoreAsync(false);
        }

        public async Task RefreshAsync()
        {
            await RefreshCoreAsync(true);
        }

        public void SetRemoteOperationBusy(bool busy)
        {
            if (_remoteOperationBusy == busy)
            {
                return;
            }
            _remoteOperationBusy = busy;
            OnPropertyChanged(nameof(IsRemoteOperationBusy));
            UpdateAccountAvailability();
        }

        public async Task RemovePushUrlAsync(GitRepository repository, GitHubRemoteAccountItem item)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (_gitHubRemotes.Contains(item) == false)
            {
                ShowDisplayError(GitSettingsDisplayTarget.Status, new GitException("GitRemotePushUrlRemovalChanged", null, Array.Empty<object>()));
                return;
            }
            if (item.CanRemovePushUrl == false)
            {
                return;
            }
            _pendingSaves++;
            try
            {
                await _remoteSettingsPresenter.RemovePushUrlAsync(this, repository, item.RemoteName, item.PushUrlSettings, item.RemovePushUrlText);
            }
            finally
            {
                _pendingSaves--;
            }
        }

        internal void ShowPushUrlRemovalError(GitRepository repository, Exception exception)
        {
            // Other errors can hold the address with its secret, so only the fact is shown.
            GitException failure = new("GitRemotePushUrlRemovalFailed", null, Array.Empty<object>());
            if (exception is GitException gitException)
            {
                if (gitException.ErrorCode == "GitRemotePushUrlRemovalChanged")
                {
                    failure = gitException;
                }
            }
            if (IsCurrentRepository(repository) == false)
            {
                ReportEarlierFailure(repository, failure);
                return;
            }
            ShowDisplayError(GitSettingsDisplayTarget.Status, failure);
        }

        // The user moved on to another repository, so the main window keeps this failure until the user closes it.
        private void ReportEarlierFailure(GitRepository repository, Exception exception)
        {
            if (exception is OperationCanceledException)
            {
                return;
            }
            EarlierActionFailed?.Invoke(new LocalizedText("EarlierActionFailed", repository.DisplayName, new LocalizedText(exception)));
        }

        internal async Task RefreshAfterPushUrlRemovalAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken)
        {
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            int request = BeginAccountRefresh();
            bool refreshed = false;
            try
            {
                await RefreshAccountsAsync(repository, request, string.Empty, string.Empty, cancellationToken, true, true);
                refreshed = FindAccountRemote(remoteName)?.PushUrlSettings?.IsReadable == true;
            }
            catch (Exception)
            {
                // Git config was already changed. These reads may contain sensitive URL diagnostics.
            }
            if (request != _requestVersion)
            {
                return;
            }
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            if (refreshed == false)
            {
                DisplayResult = new GitSettingsDisplayResult(GitSettingsDisplayTarget.Status, "GitRemotePushUrlRemoved", new object[] { remoteName }, null, null, new GitException("GitRemotePushUrlRefreshFailed", null, Array.Empty<object>()));
                ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, "GitRemotePushUrlRefreshFailed");
                return;
            }
            ShowDisplayResult(GitSettingsDisplayTarget.Status, "GitRemotePushUrlRemoved", remoteName);
        }

        // A sign-in waits for the browser and ends with its own read, so it is neither canceled nor made out of date here.
        private int BeginAccountRefresh()
        {
            if (_accountLoginRunning == true)
            {
                return _requestVersion;
            }
            _accountCancellation?.Cancel();
            return ++_requestVersion;
        }

        public async Task SelectAccountAsync(GitHubRemoteAccountItem item, string userName)
        {
            if (item == null)
            {
                return;
            }
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }
            if (_gitHubRemotes.Contains(item) == false)
            {
                return;
            }
            if (item.IsSupported == false)
            {
                ShowAccountResult(item, item.UnavailableReasonCode);
                return;
            }
            string selectedName = userName?.Trim() ?? string.Empty;
            if (selectedName.Length == 0)
            {
                ShowAccountResult(item, "GitHubUserNameRequired");
                return;
            }
            string remoteName = item.RemoteName;
            string operationName = _stringHelper.Format("GitHubAccountSelecting", remoteName, selectedName);
            ShowAccountResult(item, "GcmOperationInProgress");
            _pendingAccountSelections++;
            UpdateAccountAvailability();
            try
            {
                await _operationQueue.EnqueueAsync(repository.RootPath, operationName, async token =>
                {
                    int request = 0;
                    if (IsCurrentRepository(repository))
                    {
                        request = BeginAccountRefresh();
                        IsBusy = true;
                    }
                    try
                    {
                        await _gitHubAccountService.SaveSelectedAccountAsync(repository, remoteName, item.FetchUrl, selectedName, token);
                        if (IsCurrentRepository(repository) == false)
                        {
                            return;
                        }
                        try
                        {
                            await RefreshAccountsAsync(repository, request, remoteName, selectedName, token, true, true);
                        }
                        catch (Exception exception)
                        {
                            if (request != _requestVersion)
                            {
                                return;
                            }
                            if (IsCurrentRepository(repository) == false)
                            {
                                return;
                            }
                            ShowAccountReadFailure(remoteName, item, "GitHubAccountSelected", exception, remoteName, selectedName);
                            return;
                        }
                        if (request != _requestVersion)
                        {
                            return;
                        }
                        if (IsCurrentRepository(repository) == false)
                        {
                            return;
                        }
                        GitHubRemoteAccountItem refreshed = FindAccountRemote(remoteName);
                        if (refreshed != null)
                        {
                            ShowAccountResult(refreshed, "GitHubAccountSelected", remoteName, selectedName);
                        }
                    }
                    finally
                    {
                        if (IsCurrentRepository(repository))
                        {
                            IsBusy = _accountLoginRunning;
                        }
                    }
                });
            }
            catch (Exception exception)
            {
                if (IsCurrentRepository(repository) == true)
                {
                    ShowAccountError(FindAccountRemote(remoteName) ?? item, exception);
                }
                else
                {
                    ReportEarlierFailure(repository, exception);
                }
            }
            finally
            {
                _pendingAccountSelections--;
                UpdateAccountAvailability();
            }
        }

        public async Task LoginAccountAsync(GitHubRemoteAccountItem item)
        {
            if (item == null)
            {
                return;
            }
            string requestedName = item.CandidateName?.Trim() ?? string.Empty;
            await RunAccountActionAsync(item, requestedName,
                (repository, token) => _gitHubAccountService.LoginAsync(repository, requestedName, token),
                "GcmLoginCompleted");
        }

        private async Task RunAccountActionAsync(GitHubRemoteAccountItem item, string candidateName,
            Func<GitRepository, CancellationToken, Task> action, string successCode)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }
            if (_gitHubRemotes.Contains(item) == false)
            {
                return;
            }
            if (item.CanChange == false)
            {
                return;
            }
            if (IsBusy)
            {
                return;
            }
            if (_remoteOperationBusy)
            {
                return;
            }

            _accountCancellation?.Cancel();
            using CancellationTokenSource cancellation = new();
            _accountCancellation = cancellation;
            int request = ++_requestVersion;
            _accountLoginRunning = true;
            IsBusy = true;
            UpdateAccountAvailability();
            ShowAccountResult(item, "GcmOperationInProgress");
            bool actionSucceeded = false;
            try
            {
                await action(repository, cancellation.Token);
                actionSucceeded = true;
                if (request != _requestVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                await RefreshAccountsAsync(repository, request, item.RemoteName, candidateName, cancellation.Token, true, true);
                if (request != _requestVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                GitHubRemoteAccountItem refreshed = FindAccountRemote(item.RemoteName);
                if (refreshed != null)
                {
                    ShowAccountResult(refreshed, successCode);
                }
            }
            catch (Exception exception)
            {
                if (request != _requestVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                GitHubRemoteAccountItem shownItem = FindAccountRemote(item.RemoteName) ?? item;
                if (actionSucceeded == true)
                {
                    ShowAccountReadFailure(item.RemoteName, item, successCode, exception);
                    return;
                }
                if (exception is OperationCanceledException)
                {
                    ShowAccountResult(shownItem, "GitHubAccountActionCanceled");
                    return;
                }
                ShowAccountError(shownItem, exception);
            }
            finally
            {
                if (_accountCancellation == cancellation)
                {
                    _accountCancellation = null;
                }
                _accountLoginRunning = false;
                UpdateAccountAvailability();
                if (request == _requestVersion)
                {
                    IsBusy = false;
                }
            }
        }

        // The action itself succeeded and only the read after it failed, so both are shown.
        private void ShowAccountReadFailure(string remoteName, GitHubRemoteAccountItem actionItem, string successCode, Exception exception, params object[] arguments)
        {
            GitHubRemoteAccountItem item = FindAccountRemote(remoteName) ?? actionItem;
            DisplayResult = new GitSettingsDisplayResult(GitSettingsDisplayTarget.Account, successCode, arguments, null, item, exception);
        }

        private async Task<bool> RefreshCoreAsync(bool reportSuccess, string savedCode = null, bool keepInput = false)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return false;
            }

            int request = ++_requestVersion;
            int localNameEditVersion = _localNameEditVersion;
            int localEmailEditVersion = _localEmailEditVersion;
            int globalNameEditVersion = _globalNameEditVersion;
            int globalEmailEditVersion = _globalEmailEditVersion;
            _accountCancellation?.Cancel();
            CancellationTokenSource cancellation = new();
            _accountCancellation = cancellation;
            Task accountRefresh = null;
            IsBusy = true;
            try
            {
                GitSettingsSnapshot snapshot = await _settingsService.GetSnapshotAsync(repository);
                if (request != _requestVersion)
                {
                    return false;
                }

                if (IsCurrentRepository(repository) == false)
                {
                    return false;
                }
                if (savedCode == null)
                {
                    GitSettingsSnapshot loaded = null;
                    if (keepInput == true)
                    {
                        loaded = _loadedSettings;
                    }
                    if (localNameEditVersion == _localNameEditVersion)
                    {
                        LocalName = GetRefreshedInput(LocalName, loaded?.LocalName, snapshot.LocalName);
                    }
                    if (localEmailEditVersion == _localEmailEditVersion)
                    {
                        LocalEmail = GetRefreshedInput(LocalEmail, loaded?.LocalEmail, snapshot.LocalEmail);
                    }
                    if (globalNameEditVersion == _globalNameEditVersion)
                    {
                        GlobalName = GetRefreshedInput(GlobalName, loaded?.GlobalName, snapshot.GlobalName);
                    }
                    if (globalEmailEditVersion == _globalEmailEditVersion)
                    {
                        GlobalEmail = GetRefreshedInput(GlobalEmail, loaded?.GlobalEmail, snapshot.GlobalEmail);
                    }
                }
                _loadedSettings = snapshot;
                if (_readFailure != null)
                {
                    if (ReferenceEquals(_statusResult, _readFailure) == true)
                    {
                        DisplayResult = null;
                        StatusMessage = string.Empty;
                    }
                    _readFailure = null;
                }
                _remotes.Clear();
                foreach (GitRemote remote in snapshot.Remotes)
                {
                    _remotes[remote.Name] = remote;
                }
                if (reportSuccess)
                {
                    ShowDisplayResult(GitSettingsDisplayTarget.Status, "GitSettingsRefreshed");
                }
                IsBusy = false;
                accountRefresh = RefreshAccountsInBackgroundAsync(repository, request, cancellation, keepInput);
                return true;
            }
            catch (Exception exception)
            {
                if (request != _requestVersion)
                {
                    return false;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return false;
                }
                if (savedCode == null)
                {
                    ShowDisplayError(GitSettingsDisplayTarget.Status, exception);
                    _readFailure = DisplayResult;
                }
                else
                {
                    DisplayResult = new GitSettingsDisplayResult(GitSettingsDisplayTarget.Status, savedCode, Array.Empty<object>(), null, null, exception);
                }
                return false;
            }
            finally
            {
                if (accountRefresh == null)
                {
                    if (_accountCancellation == cancellation)
                    {
                        _accountCancellation = null;
                    }
                    cancellation.Dispose();
                }
                if (request == _requestVersion)
                {
                    IsBusy = false;
                }
            }
        }

        // Text that differs from the value read before was typed here and is not saved yet.
        private static string GetRefreshedInput(string input, string loaded, string saved)
        {
            if (loaded == null)
            {
                return saved;
            }
            if (input == loaded)
            {
                return saved;
            }
            return input;
        }

        private async Task RefreshAccountsInBackgroundAsync(GitRepository repository, int request,
            CancellationTokenSource cancellation, bool keepInput)
        {
            try
            {
                await RefreshAccountsAsync(repository, request, string.Empty, string.Empty, cancellation.Token, keepInput: keepInput);
            }
            catch (Exception exception)
            {
                if (request != _requestVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                ShowDisplayError(GitSettingsDisplayTarget.AccountSummary, exception);
            }
            finally
            {
                if (_accountCancellation == cancellation)
                {
                    _accountCancellation = null;
                }
                cancellation.Dispose();
            }
        }

        private async Task RefreshAccountsAsync(GitRepository repository, int request, string preserveRemote, string preserveCandidate, CancellationToken cancellationToken, bool propagateReadError = false, bool keepInput = false)
        {
            if (keepInput == false)
            {
                _gitHubRemotes.Clear();
                foreach (GitRemote remote in _remotes.Values)
                {
                    _gitHubRemotes.Add(new GitHubRemoteAccountItem(remote));
                }
                ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, "GitHubAccountsLoading");
            }
            try
            {
                GitHubAccountSnapshot snapshot = await _gitHubAccountService.GetSnapshotAsync(repository, cancellationToken);
                if (request != _requestVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }

                Dictionary<string, int> urlCounts = new(StringComparer.Ordinal);
                foreach (GitHubRemoteAccount remote in snapshot.Remotes)
                {
                    if (remote.CanSelect == false)
                    {
                        continue;
                    }
                    if (urlCounts.TryGetValue(remote.FetchUrl, out int count))
                    {
                        urlCounts[remote.FetchUrl] = count + 1;
                    }
                    else
                    {
                        urlCounts.Add(remote.FetchUrl, 1);
                    }
                }
                Dictionary<string, string> typedNames = new(StringComparer.Ordinal);
                if (keepInput == true)
                {
                    foreach (GitHubRemoteAccountItem item in _gitHubRemotes)
                    {
                        if (item.HasAccountData == false)
                        {
                            // The input is not shown until the account has been read.
                            continue;
                        }
                        if (item.RemoteName == preserveRemote && preserveCandidate.Length > 0)
                        {
                            continue;
                        }
                        string typedName = item.CandidateName ?? string.Empty;
                        if (typedName != item.SelectedUserName)
                        {
                            typedNames[item.RemoteName] = typedName;
                        }
                    }
                }
                _gitHubRemotes.Clear();
                HashSet<string> accountRemoteNames = new(StringComparer.Ordinal);
                foreach (GitHubRemoteAccount remote in snapshot.Remotes)
                {
                    bool sharedUrl = urlCounts.TryGetValue(remote.FetchUrl, out int count) && count > 1;
                    _remotes.TryGetValue(remote.RemoteName, out GitRemote fallbackRemote);
                    GitHubRemoteAccountItem item = new(remote, snapshot.KnownAccounts, sharedUrl, fallbackRemote?.Url);
                    if (remote.RemoteName == preserveRemote && preserveCandidate.Length > 0)
                    {
                        item.CandidateName = preserveCandidate;
                    }
                    if (typedNames.TryGetValue(remote.RemoteName, out string typedName) == true)
                    {
                        item.CandidateName = typedName;
                    }
                    _gitHubRemotes.Add(item);
                    accountRemoteNames.Add(remote.RemoteName);
                }
                foreach (GitRemote remote in _remotes.Values)
                {
                    if (accountRemoteNames.Contains(remote.Name) == false)
                    {
                        _gitHubRemotes.Add(new GitHubRemoteAccountItem(remote));
                    }
                }
                UpdateAccountAvailability();
                if (snapshot.IsGcmAvailable == false)
                {
                    ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, snapshot.AvailabilityMessageCode);
                }
                else if (snapshot.AccountListErrorCode.Length > 0)
                {
                    ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, snapshot.AccountListErrorCode);
                }
                else if (_gitHubRemotes.Count == 0)
                {
                    ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, "GitHubNoRemotes");
                }
                else
                {
                    GitSettingsDisplayResult accountResult = null;
                    if (keepInput == true)
                    {
                        accountResult = GetAccountResult();
                    }
                    ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, "GitHubAccountScopeHint");
                    if (accountResult != null)
                    {
                        DisplayResult = accountResult;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (request != _requestVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                if (propagateReadError == true)
                {
                    throw;
                }
                ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, "GitHubAccountLookupCanceled");
            }
            catch (Exception exception)
            {
                if (request != _requestVersion)
                {
                    return;
                }
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                if (propagateReadError == true)
                {
                    throw;
                }
                ShowDisplayError(GitSettingsDisplayTarget.AccountSummary, exception);
            }
        }

        // The result of the last account action moves to the item that was read again.
        private GitSettingsDisplayResult GetAccountResult()
        {
            if (_displayResult?.Target != GitSettingsDisplayTarget.Account)
            {
                return null;
            }
            GitHubRemoteAccountItem item = FindAccountRemote(_displayResult.Account.RemoteName);
            if (item == null)
            {
                return null;
            }
            return new GitSettingsDisplayResult(GitSettingsDisplayTarget.Account, _displayResult.Code, _displayResult.Arguments, _displayResult.Error, item, _displayResult.RefreshError);
        }

        private GitHubRemoteAccountItem FindAccountRemote(string remoteName)
        {
            foreach (GitHubRemoteAccountItem item in _gitHubRemotes)
            {
                if (item.HasAccountData == false)
                {
                    continue;
                }
                if (item.RemoteName == remoteName)
                {
                    return item;
                }
            }
            return null;
        }

        private void UpdateAccountAvailability()
        {
            foreach (GitHubRemoteAccountItem item in _gitHubRemotes)
            {
                item.CanChange = item.IsSupported && _accountLoginRunning == false;
                item.CanLogin = item.IsSupported && IsBusy == false && _remoteOperationBusy == false && _pendingAccountSelections == 0;
            }
        }

        private async Task TestGitAsync()
        {
            await _gitExecutablePresenter.TestAsync(this);
        }

        private async Task SaveGitPathAsync()
        {
            await _gitExecutablePresenter.SaveAsync(this);
        }

        internal void BeginGitPathAction()
        {
            IsBusy = true;
        }

        internal void ApplyGitPathAction(GitExecutableActionResult result)
        {
            if (result.Error != null)
            {
                if (result.Kind == GitExecutableActionKind.Verified)
                {
                    GitVersion = string.Empty;
                }

                GitPathResult = result;
                return;
            }

            if (result.Kind == GitExecutableActionKind.Saved)
            {
                GitPathInput = result.ConfiguredPath;
            }
            GitVersion = result.Version;
            GitPathResult = result;
        }

        internal void EndGitPathAction()
        {
            IsBusy = false;
        }

        private async Task SaveLocalAuthorAsync()
        {
            await SaveAuthorAsync(false, LocalName, LocalEmail);
        }

        private async Task SaveGlobalAuthorAsync()
        {
            await SaveAuthorAsync(true, GlobalName, GlobalEmail);
        }

        private async Task SaveAuthorAsync(bool global, string name, string email)
        {
            GitRepository repository = _repository;
            if (repository == null)
            {
                return;
            }
            string savedCode = "LocalAuthorSaved";
            if (global)
            {
                savedCode = "GlobalAuthorSaved";
            }
            string operationName = _stringHelper.GetString("GitAuthorSaving");
            string queueRoot = repository.RootPath;
            if (global)
            {
                queueRoot = _globalConfigQueueRoot;
            }
            _pendingSaves++;
            try
            {
                await _operationQueue.EnqueueAsync(queueRoot, operationName, async token =>
                {
                    if (IsCurrentRepository(repository))
                    {
                        IsBusy = true;
                    }
                    try
                    {
                        await _settingsService.SaveAuthorAsync(repository, global, name, email, token);
                        if (IsCurrentRepository(repository) == false)
                        {
                            return;
                        }
                        if (_accountLoginRunning == true)
                        {
                            await ReadSavedAuthorAsync(repository, savedCode);
                            return;
                        }
                        int refreshVersion = _requestVersion + 1;
                        bool refreshed = await RefreshCoreAsync(false, savedCode, true);
                        if (IsCurrentRepository(repository) == false)
                        {
                            return;
                        }
                        if (refreshVersion != _requestVersion)
                        {
                            return;
                        }
                        if (refreshed)
                        {
                            ShowDisplayResult(GitSettingsDisplayTarget.Status, savedCode);
                        }
                    }
                    finally
                    {
                        if (IsCurrentRepository(repository))
                        {
                            IsBusy = _accountLoginRunning;
                        }
                    }
                });
            }
            catch (Exception exception)
            {
                if (IsCurrentRepository(repository) == false)
                {
                    ReportEarlierFailure(repository, exception);
                    return;
                }
                if (exception is GitException gitException)
                {
                    if (gitException.ErrorCode == GitSettingsService.AuthorEmailFailedCode)
                    {
                        DisplayResult = new GitSettingsDisplayResult(GitSettingsDisplayTarget.Status, gitException.ErrorCode, Array.Empty<object>(), null, null, gitException.InnerException);
                        return;
                    }
                }
                ShowDisplayError(GitSettingsDisplayTarget.Status, exception);
            }
            finally
            {
                _pendingSaves--;
            }
        }

        // Reading the accounts as well would cancel the sign-in that waits for the browser, and it reads them itself when it ends.
        private async Task ReadSavedAuthorAsync(GitRepository repository, string savedCode)
        {
            Exception readError = null;
            try
            {
                GitSettingsSnapshot snapshot = await _settingsService.GetSnapshotAsync(repository);
                if (IsCurrentRepository(repository) == false)
                {
                    return;
                }
                _loadedSettings = snapshot;
            }
            catch (Exception exception)
            {
                readError = exception;
            }
            if (IsCurrentRepository(repository) == false)
            {
                return;
            }
            DisplayResult = new GitSettingsDisplayResult(GitSettingsDisplayTarget.Status, savedCode, Array.Empty<object>(), null, null, readError);
        }

        private void ClearRepositoryValues()
        {
            _loadedSettings = null;
            LocalName = string.Empty;
            LocalEmail = string.Empty;
            GlobalName = string.Empty;
            GlobalEmail = string.Empty;
            _remotes.Clear();
            _gitHubRemotes.Clear();
            ShowDisplayResult(GitSettingsDisplayTarget.AccountSummary, "SelectRepositoryPrompt");
        }

        private bool CanRun()
        {
            return IsBusy == false;
        }

        private bool CanUseRepository()
        {
            return _repository != null && IsBusy == false;
        }

        private bool CanQueueRepositoryMutation()
        {
            return _repository != null;
        }

        private bool IsCurrentRepository(GitRepository repository)
        {
            if (_repository == null)
            {
                return false;
            }
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(_repository.RootPath, repository.RootPath, comparison);
        }
    }

}
