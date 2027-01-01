using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Bough.App.Localization;
using Bough.App.Presenters;
using Bough.App.ViewModels;
using Bough.Core.Git;
using Bough.App.ViewModels.Models;
using Bough.Core.Git.Models;
using Bough.Core.Internals;
using Bough.App.Internals;

namespace Bough.App.Views
{
    public partial class RemoteOperationsView : UserControl
    {
        private StringHelper _stringHelper;
        private GitSettingsService _settingsService;
        private readonly LanguageChangeBinding _languageBinding;
        private RemoteOperationsViewModel _boundIncomingModel;
        private bool _attached;
        private int _operationFeedbackVersion;
        public StringHelper StringHelper
        {
            get { return _stringHelper; }
            set
            {
                _stringHelper = value;
                RefreshLocalizedLabels();
                _languageBinding?.Rebind();
            }
        }
        public GitSettingsService SettingsService
        {
            get { return _settingsService; }
            set
            {
                if (ReferenceEquals(_settingsService, value))
                {
                    return;
                }
                if (_settingsService != null)
                {
                    _settingsService.DefaultPullStrategyChanged -= OnDefaultPullStrategyChanged;
                    _settingsService.DefaultPullIncludesSubmodulesChanged -= OnDefaultPullIncludesSubmodulesChanged;
                }
                _settingsService = value;
                if (_attached == true)
                {
                    if (_settingsService != null)
                    {
                        _settingsService.DefaultPullStrategyChanged += OnDefaultPullStrategyChanged;
                        _settingsService.DefaultPullIncludesSubmodulesChanged += OnDefaultPullIncludesSubmodulesChanged;
                    }
                }
                UpdatePullPresentation();
            }
        }
        public GitErrorLocalizer ErrorLocalizer { get; set; }
        public GitOperationQueue OperationQueue { get; set; }
        public Func<RemoteOperationsViewModel> CreateOperationSession { get; set; }
        public Func<int> GetRepositoryRequestVersion { get; set; }
        public Func<GitRepository, RemoteOperationStateSnapshot, bool, int, Task> OperationFinishedAsync { get; set; }
        public Func<GitRepository, int, Task> TagPushRequestedAsync { get; set; }
        // Carries the name key of an action whose target changed while the user was confirming it.
        public Action<string> OperationNotStarted { get; set; }

        public event Action InternalDialogOpening;
        public event Action InternalDialogClosed;

        public RemoteOperationsView()
        {
            InitializeComponent();
            _languageBinding = LanguageChangeBinding.Bind(this, () => _stringHelper, RefreshLocalizedLabels);
            DataContextChanged += OnIncomingDataContextChanged;
            AttachedToVisualTree += OnIncomingViewAttached;
            DetachedFromVisualTree += OnIncomingViewDetached;
        }

        private void OnIncomingViewAttached(object sender, VisualTreeAttachmentEventArgs eventArgs)
        {
            _attached = true;
            if (_settingsService != null)
            {
                _settingsService.DefaultPullStrategyChanged += OnDefaultPullStrategyChanged;
                _settingsService.DefaultPullIncludesSubmodulesChanged += OnDefaultPullIncludesSubmodulesChanged;
            }
            BindIncomingModel();
        }

        private void OnIncomingViewDetached(object sender, VisualTreeAttachmentEventArgs eventArgs)
        {
            _attached = false;
            _operationFeedbackVersion++;
            if (_settingsService != null)
            {
                _settingsService.DefaultPullStrategyChanged -= OnDefaultPullStrategyChanged;
                _settingsService.DefaultPullIncludesSubmodulesChanged -= OnDefaultPullIncludesSubmodulesChanged;
            }
            BindIncomingModel();
        }

        private void OnIncomingDataContextChanged(object sender, EventArgs eventArgs)
        {
            _operationFeedbackVersion++;
            BindIncomingModel();
        }

        private void BindIncomingModel()
        {
            if (_boundIncomingModel != null)
            {
                _boundIncomingModel.PropertyChanged -= OnIncomingStateChanged;
            }
            _boundIncomingModel = null;
            if (_attached == true)
            {
                _boundIncomingModel = DataContext as RemoteOperationsViewModel;
                if (_boundIncomingModel != null)
                {
                    _boundIncomingModel.PropertyChanged += OnIncomingStateChanged;
                }
            }
            UpdateIncomingPresentation();
        }

        private void OnIncomingStateChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            switch (eventArgs.PropertyName)
            {
                case nameof(RemoteOperationsViewModel.IncomingCommitCount):
                case nameof(RemoteOperationsViewModel.OutgoingCommitCount):
                case nameof(RemoteOperationsViewModel.HasUpstream):
                case nameof(RemoteOperationsViewModel.IsLoading):
                case nameof(RemoteOperationsViewModel.AutoFetchError):
                case null:
                case "":
                    UpdateIncomingPresentation();
                    break;
            }
        }

        private void UpdateIncomingPresentation()
        {
            if (_stringHelper == null)
            {
                return;
            }
            UpdatePullPresentation();
            RemoteCommitCountsPanel.IsVisible = false;
            OutgoingCommitsLabel.Text = string.Empty;
            IncomingCommitsLabel.Text = string.Empty;
            AutoFetchFailureLabel.Text = _stringHelper.GetString("RemoteAutoFetchFailed");
            RemoteOperationsViewModel model = DataContext as RemoteOperationsViewModel;
            UpdatePushCommitCountPresentation(model);
            if (model == null)
            {
                return;
            }
            if (model.HasUpstream == false)
            {
                return;
            }
            if (model.HasAutoFetchError)
            {
                return;
            }

            RemoteCommitCountsPanel.IsVisible = true;
            if (model.OutgoingCommitCount < 0)
            {
                OutgoingCommitsLabel.Text = _stringHelper.GetString("RemoteAheadBehindUnavailable");
                return;
            }
            if (model.IncomingCommitCount < 0)
            {
                OutgoingCommitsLabel.Text = _stringHelper.GetString("RemoteAheadBehindUnavailable");
                return;
            }
            OutgoingCommitsLabel.Text = _stringHelper.Format("RemoteOutgoingCommits", model.OutgoingCommitCount);
            IncomingCommitsLabel.Text = _stringHelper.Format("RemoteIncomingCommits", model.IncomingCommitCount);
        }
        private void UpdatePushCommitCountPresentation(RemoteOperationsViewModel model)
        {
            int outgoingCommitCount = 0;
            if (model is { IsLoading: false, HasUpstream: true, HasAutoFetchError: false })
            {
                outgoingCommitCount = model.OutgoingCommitCount;
            }

            string pushAction = _stringHelper.GetString("RemotePushAction");
            PushCommitCountBadge.IsVisible = outgoingCommitCount > 0;
            if (outgoingCommitCount <= 0)
            {
                PushCommitCountLabel.Text = string.Empty;
                AutomationProperties.SetName(PushButton, pushAction);
                return;
            }

            PushCommitCountLabel.Text = outgoingCommitCount.ToString(CultureInfo.CurrentCulture);
            string outgoingCommits = _stringHelper.Format("RemoteOutgoingCommits", outgoingCommitCount);
            AutomationProperties.SetName(PushButton, $"{pushAction}, {outgoingCommits}");
        }

        private void RefreshLocalizedLabels()
        {
            if (_stringHelper == null)
            {
                return;
            }
            UpstreamLabel.Text = _stringHelper.GetString("RemoteUpstreamLabel");
            FetchActionLabel.Text = _stringHelper.GetString("RemoteFetchAction");
            PullActionLabel.Text = _stringHelper.GetString("RemotePullAction");
            PushActionLabel.Text = _stringHelper.GetString("RemotePushAction");
            AutomationProperties.SetName(FetchButton, _stringHelper.GetString("RemoteFetchAction"));
            AutomationProperties.SetName(FetchMenuButton, _stringHelper.GetString("RemoteFetchMenuAutomation"));
            AutomationProperties.SetName(PushMenuButton, _stringHelper.GetString("RemotePushMenuAutomation"));
            UpdateIncomingPresentation();
        }

        private void OnDefaultPullStrategyChanged(GitPullStrategy strategy)
        {
            OnPullDefaultsChanged();
        }

        private void OnDefaultPullIncludesSubmodulesChanged(bool includeSubmodules)
        {
            OnPullDefaultsChanged();
        }

        private void OnPullDefaultsChanged()
        {
            if (Dispatcher.UIThread.CheckAccess() == false)
            {
                Dispatcher.UIThread.Post(OnPullDefaultsChanged);
                return;
            }
            if (_attached == false)
            {
                return;
            }
            UpdatePullPresentation();
        }

        private void UpdatePullPresentation()
        {
            if (StringHelper == null)
            {
                return;
            }

            string strategyName = GetPullStrategyName(GetDefaultPullStrategy());
            string scopeName = GetScopeName(GetDefaultPullIncludesSubmodules());
            string defaultAction = StringHelper.Format("RemotePullConfiguredDefaultAutomation", strategyName);
            string buttonName = StringHelper.Format("RemotePullScopedTitle", defaultAction, scopeName);
            string menuDefaults = StringHelper.Format("RemotePullScopedTitle", strategyName, scopeName);
            int incomingCommitCount = 0;
            if (_boundIncomingModel is { IsLoading: false, HasIncomingCommits: true } model)
            {
                incomingCommitCount = model.IncomingCommitCount;
            }

            bool showCommitCount = incomingCommitCount > 0;
            PullCommitCountBadge.IsVisible = showCommitCount;
            if (showCommitCount)
            {
                PullCommitCountLabel.Text = incomingCommitCount.ToString(CultureInfo.CurrentCulture);
                string incomingCommits = StringHelper.Format("RemoteIncomingCommits", incomingCommitCount);
                buttonName = $"{buttonName}, {incomingCommits}";
            }
            else
            {
                PullCommitCountLabel.Text = string.Empty;
            }

            AutomationProperties.SetName(PullButton, buttonName);
            AutomationProperties.SetName(PullMenuButton, StringHelper.Format("RemotePullStrategyMenuAutomation", menuDefaults));
        }

        private GitPullStrategy GetDefaultPullStrategy()
        {
            if (SettingsService == null)
            {
                return GitPullStrategy.FastForwardOnly;
            }
            return SettingsService.DefaultPullStrategy;
        }

        private bool GetDefaultPullIncludesSubmodules()
        {
            return _settingsService?.DefaultPullIncludesSubmodules ?? false;
        }

        private bool GetDefaultPushIncludesSubmodules()
        {
            return _settingsService?.DefaultPushIncludesSubmodules ?? false;
        }

        private string GetPullStrategyName(GitPullStrategy strategy)
        {
            if (strategy == GitPullStrategy.Merge)
            {
                return StringHelper.GetString("RemoteStrategyMerge");
            }
            if (strategy == GitPullStrategy.Rebase)
            {
                return StringHelper.GetString("RemoteStrategyRebase");
            }
            return StringHelper.GetString("RemoteStrategyFastForward");
        }

        private string GetPullStrategyMenuLabel(string key, string fallbackKey, GitPullStrategy strategy)
        {
            string label = StringHelper.GetString(key);
            if (string.IsNullOrWhiteSpace(label))
            {
                label = StringHelper.GetString(fallbackKey);
            }
            if (string.IsNullOrWhiteSpace(label))
            {
                label = GetPullStrategyName(strategy);
            }
            if (string.IsNullOrWhiteSpace(label))
            {
                label = strategy.ToString();
            }
            if (GetDefaultPullStrategy() == strategy)
            {
                string suffix = StringHelper.GetString("RemotePullDefaultSuffix");
                if (string.IsNullOrWhiteSpace(suffix))
                {
                    return label;
                }
                return label + suffix;
            }
            return label;
        }

        private void FetchMenuClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is not Button button)
            {
                return;
            }
            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return;
            }

            ContextMenu menu = new();
            MenuItem remoteGroup = new() { Header = StringHelper.GetString("RemoteSelectFetchRemote") };
            foreach (string remote in viewModel.Remotes)
            {
                MenuItem remoteItem = new() { Header = remote, ToggleType = MenuItemToggleType.Radio, IsChecked = remote == viewModel.SelectedRemote, MinWidth = 220 };
                remoteItem.Click += delegate
                {
                    viewModel.SelectedRemote = remote;
                };
                remoteGroup.Items.Add(remoteItem);
            }
            menu.Items.Add(remoteGroup);

            MenuItem prune = new() { Header = StringHelper.GetString("RemotePruneOption"), ToggleType = MenuItemToggleType.CheckBox, IsChecked = viewModel.Prune };
            prune.Click += delegate
            {
                bool enabled = viewModel.Prune == false;
                viewModel.Prune = enabled;
                prune.IsChecked = enabled;
            };
            menu.Items.Add(prune);
            menu.Items.Add(new Separator());

            MenuItem fetchAll = new() { Header = StringHelper.GetString("RemoteFetchAllAction"), IsEnabled = viewModel.CanFetchAll };
            fetchAll.Click += FetchAllClicked;
            menu.Items.Add(fetchAll);
            OpenMenu(button, menu);
        }

        private void PullMenuClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is not Button button)
            {
                return;
            }

            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return;
            }
            if (viewModel.CanPull == false)
            {
                return;
            }
            if (GetRepositoryRequestVersion == null)
            {
                return;
            }

            GitRepository repository = viewModel.CurrentRepository;
            int repositoryRequestVersion = GetRepositoryRequestVersion();
            string localBranch = viewModel.CurrentBranchText;
            bool defaultIncludesSubmodules = GetDefaultPullIncludesSubmodules();
            ContextMenu menu = new();
            menu.Items.Add(CreateScope(false));
            menu.Items.Add(CreateScope(true));
            OpenMenu(button, menu);

            MenuItem CreateScope(bool includeSubmodules)
            {
                string label = GetScopeName(includeSubmodules);
                if (includeSubmodules == defaultIncludesSubmodules)
                {
                    label += StringHelper.GetString("RemotePullDefaultSuffix");
                }
                MenuItem scope = new() { Header = label };
                AddAction(StringHelper.GetString("RemotePullChooseBranch"), GetDefaultPullStrategy(), true);
                scope.Items.Add(new Separator());
                AddAction(GetPullStrategyMenuLabel("RemotePullFastForwardAction", "RemotePullFastForwardAutomation", GitPullStrategy.FastForwardOnly), GitPullStrategy.FastForwardOnly, false);
                AddAction(GetPullStrategyMenuLabel("RemotePullMergeAction", "RemoteStrategyMerge", GitPullStrategy.Merge), GitPullStrategy.Merge, false);
                AddAction(GetPullStrategyMenuLabel("RemotePullRebaseAction", "RemoteStrategyRebase", GitPullStrategy.Rebase), GitPullStrategy.Rebase, false);
                return scope;

                void AddAction(string actionLabel, GitPullStrategy strategy, bool chooseTarget)
                {
                    MenuItem action = new() { Header = actionLabel };
                    AutomationProperties.SetName(action, StringHelper.Format("RemotePullScopedTitle", actionLabel, label));
                    action.Click += async delegate
                    {
                        if (CanStartPull(viewModel, repository, repositoryRequestVersion, localBranch) == false)
                        {
                            OperationNotStarted?.Invoke("RemotePullAction");
                            return;
                        }
                        await RunPullAsync(viewModel, strategy, chooseTarget, includeSubmodules);
                    };
                    scope.Items.Add(action);
                }
            }
        }

        private void PushMenuClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is not Button button)
            {
                return;
            }
            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return;
            }
            if (viewModel.CanPushTo == false)
            {
                return;
            }
            if (GetRepositoryRequestVersion == null)
            {
                return;
            }

            GitRepository repository = viewModel.CurrentRepository;
            int repositoryRequestVersion = GetRepositoryRequestVersion();
            string localBranch = viewModel.CurrentBranchText;
            string upstream = viewModel.UpstreamText;
            bool defaultIncludesSubmodules = GetDefaultPushIncludesSubmodules();
            ContextMenu menu = new();
            menu.Items.Add(CreateScope(false));
            menu.Items.Add(CreateScope(true));
            OpenMenu(button, menu);

            MenuItem CreateScope(bool includeSubmodules)
            {
                string label = GetScopeName(includeSubmodules);
                if (includeSubmodules == defaultIncludesSubmodules)
                {
                    label += StringHelper.GetString("RemotePullDefaultSuffix");
                }
                MenuItem scope = new() { Header = label };
                AddAction(StringHelper.GetString("RemotePushChooseTarget"), true, true);
                if (viewModel.HasUpstream == true)
                {
                    scope.Items.Add(new Separator());
                    AddAction(StringHelper.Format("RemotePushToUpstreamAction", upstream), false, viewModel.HasOutgoingCommits);
                }
                return scope;

                void AddAction(string actionLabel, bool chooseTarget, bool enabled)
                {
                    // A single underscore in the branch name would be read as an access key.
                    MenuItem action = new() { Header = actionLabel.Replace("_", "__"), IsEnabled = enabled };
                    AutomationProperties.SetName(action, StringHelper.Format("RemotePullScopedTitle", actionLabel, label));
                    action.Click += async delegate
                    {
                        if (CanStartPush(viewModel, repository, repositoryRequestVersion, localBranch, upstream) == false)
                        {
                            OperationNotStarted?.Invoke("RemotePushAction");
                            return;
                        }
                        await RunPushAsync(viewModel, chooseTarget, includeSubmodules);
                    };
                    scope.Items.Add(action);
                }
            }
        }

        private static void OpenMenu(Button button, ContextMenu menu)
        {
            menu.MinWidth = 240;
            menu.Placement = PlacementMode.BottomEdgeAlignedRight;
            menu.PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipX | PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.FlipY;
            button.ContextMenu = menu;
            menu.Open(button);
        }

        private async void FetchClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return;
            }
            if (viewModel.CanFetch == false)
            {
                return;
            }
            await ShowOperationAsync(viewModel, RemoteOperationKind.Fetch, false, StringHelper.GetString("RemoteFetchAction"), viewModel.SelectedRemote,
                (session, token) => session.FetchAsync(false), true, false);
        }

        private async void FetchAllClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return;
            }
            if (viewModel.CanFetchAll == false)
            {
                return;
            }
            await ShowOperationAsync(viewModel, RemoteOperationKind.Fetch, true, StringHelper.GetString("RemoteFetchAllAction"), StringHelper.GetString("RemoteAllRemotes"),
                (session, token) => session.FetchAsync(true), true, false);
        }

        private async void PullClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return;
            }
            if (viewModel.CanPull == false)
            {
                return;
            }
            await RunPullAsync(viewModel, GetDefaultPullStrategy(), chooseTarget: false, includeSubmodules: GetDefaultPullIncludesSubmodules());
        }


        private async void PushClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return;
            }
            if (viewModel.CanPush == false)
            {
                return;
            }
            await RunPushAsync(viewModel, chooseTarget: false, includeSubmodules: GetDefaultPushIncludesSubmodules());
        }

        private string GetScopeName(bool includeSubmodules)
        {
            return StringHelper.GetString(includeSubmodules ? "RemotePullScopeSubmodules" : "RemotePullScopeRepository");
        }

        private string GetPushOperationName(bool includeSubmodules)
        {
            return StringHelper.Format("RemotePullScopedTitle", StringHelper.GetString("RemotePushAction"), GetScopeName(includeSubmodules));
        }

        private bool CanStartPull(RemoteOperationsViewModel viewModel, GitRepository repository, int repositoryRequestVersion, string localBranch)
        {
            if (IsCurrentOperationRequest(viewModel, repository, repositoryRequestVersion) == false)
            {
                return false;
            }
            if (viewModel.CurrentBranchText != localBranch)
            {
                return false;
            }
            return viewModel.CanPull;
        }

        private bool CanStartPush(RemoteOperationsViewModel viewModel, GitRepository repository, int repositoryRequestVersion, string localBranch, string upstream)
        {
            if (IsCurrentOperationRequest(viewModel, repository, repositoryRequestVersion) == false)
            {
                return false;
            }
            if (viewModel.CurrentBranchText != localBranch)
            {
                return false;
            }
            if (viewModel.UpstreamText != upstream)
            {
                return false;
            }
            return viewModel.CanPushTo;
        }

        private async Task RunPullAsync(RemoteOperationsViewModel viewModel, GitPullStrategy strategy, bool chooseTarget, bool includeSubmodules)
        {
            GitRepository repository = viewModel.CurrentRepository;
            if (repository == null)
            {
                return;
            }
            if (GetRepositoryRequestVersion == null)
            {
                return;
            }
            int repositoryRequestVersion = GetRepositoryRequestVersion();
            string localBranch = viewModel.CurrentBranchText;
            string strategyName = GetPullStrategyName(strategy);
            string operationName = StringHelper.Format("RemotePullScopedTitle", StringHelper.Format("RemotePullOperationTitle", strategyName), GetScopeName(includeSubmodules));
            RemoteOperationTarget target;
            bool needsTarget = chooseTarget;
            if (viewModel.HasUpstream == false)
            {
                needsTarget = true;
            }
            if (needsTarget == true)
            {
                if (TopLevel.GetTopLevel(this) is not Window owner)
                {
                    return;
                }
                InternalDialogOpening?.Invoke();
                try
                {
                    target = await RemoteTargetDialogs.SelectPullAsync(owner, viewModel, operationName, StringHelper, ErrorLocalizer);
                }
                finally
                {
                    InternalDialogClosed?.Invoke();
                }
                if (target == null)
                {
                    return;
                }
            }
            else
            {
                target = new RemoteOperationTarget(viewModel.UpstreamRemote, viewModel.UpstreamBranch);
            }
            if (CanStartPull(viewModel, repository, repositoryRequestVersion, localBranch) == false)
            {
                OperationNotStarted?.Invoke("RemotePullAction");
                return;
            }
            RemoteOperationRequest request = RemoteOperationRequest.ForPull(repository, localBranch, target.Remote, target.Branch, strategy, includeSubmodules);
            await ShowOperationAsync(viewModel, request.Kind, false, operationName, $"{request.Remote}/{request.RemoteBranch} → {request.LocalBranch}", (session, token) => session.PullAsync(request.PullStrategy, request.Remote, request.RemoteBranch, request.IncludeSubmodules, token), request.IncludeSubmodules == false, true);
        }

        private async Task RunPushAsync(RemoteOperationsViewModel viewModel, bool chooseTarget, bool includeSubmodules)
        {
            GitRepository repository = viewModel.CurrentRepository;
            if (repository == null)
            {
                return;
            }
            if (GetRepositoryRequestVersion == null)
            {
                return;
            }
            int repositoryRequestVersion = GetRepositoryRequestVersion();
            bool useTagPushWhenNoCommits = false;
            if (chooseTarget == false)
            {
                if (viewModel.HasUpstream == true)
                {
                    useTagPushWhenNoCommits = true;
                }
            }
            RemoteOperationTarget target;
            bool confirmed = false;
            bool needsTarget = chooseTarget;
            if (viewModel.HasUpstream == false)
            {
                needsTarget = true;
            }
            if (needsTarget == true)
            {
                if (TopLevel.GetTopLevel(this) is not Window owner)
                {
                    return;
                }
                InternalDialogOpening?.Invoke();
                try
                {
                    target = await RemoteTargetDialogs.SelectPushAsync(owner, viewModel, GetScopeName(includeSubmodules), StringHelper, ErrorLocalizer);
                }
                finally
                {
                    InternalDialogClosed?.Invoke();
                }
                if (target == null)
                {
                    return;
                }
                confirmed = true;
            }
            else
            {
                target = new RemoteOperationTarget(viewModel.UpstreamRemote, viewModel.UpstreamBranch);
            }
            if (IsCurrentOperationRequest(viewModel, repository, repositoryRequestVersion) == false)
            {
                OperationNotStarted?.Invoke("RemotePushAction");
                return;
            }
            if (viewModel.CanPushTo == false)
            {
                OperationNotStarted?.Invoke("RemotePushAction");
                return;
            }
            if (OperationQueue == null)
            {
                return;
            }
            // Read now, because the push can wait for earlier work and the remote can point at another server by then.
            Task<GitPushTarget> pushTarget = viewModel.GetPushTargetAsync(repository, target.Remote, target.Branch, includeSubmodules);
            GitOperationQueueState queueState = OperationQueue.GetState(repository.RootPath);
            if (queueState.IsRunning == false)
            {
                if (queueState.PendingCount == 0)
                {
                    if (await viewModel.PrepareUpstreamPushAsync(target.Remote, target.Branch) == false)
                    {
                        if (IsCurrentOperationRequest(viewModel, repository, repositoryRequestVersion) == false)
                        {
                            OperationNotStarted?.Invoke("RemotePushAction");
                            return;
                        }
                        if (useTagPushWhenNoCommits == true)
                        {
                            if (viewModel.LastOperationOutcome == RemoteOperationOutcome.NoNewCommits)
                            {
                                if (TagPushRequestedAsync != null)
                                {
                                    await TagPushRequestedAsync(repository, repositoryRequestVersion);
                                }
                            }
                        }
                        return;
                    }
                }
            }
            if (IsCurrentOperationRequest(viewModel, repository, repositoryRequestVersion) == false)
            {
                OperationNotStarted?.Invoke("RemotePushAction");
                return;
            }
            RemoteOperationsViewModel completedSession = await ShowOperationAsync(viewModel, RemoteOperationKind.Push, false, GetPushOperationName(includeSubmodules), $"{viewModel.CurrentBranchText} → {target.Remote}/{target.Branch}", (session, token) => PrepareAndPushAsync(session, target, confirmed, pushTarget, null, token), false, false, closeOnNoNewCommits: useTagPushWhenNoCommits);
            if (useTagPushWhenNoCommits == false)
            {
                return;
            }
            if (completedSession == null)
            {
                return;
            }
            if (completedSession.LastOperationOutcome != RemoteOperationOutcome.NoNewCommits)
            {
                return;
            }
            GitRepository completedRepository = completedSession.CurrentRepository;
            if (IsCurrentOperationRequest(viewModel, completedRepository, repositoryRequestVersion) == false)
            {
                return;
            }
            if (TagPushRequestedAsync != null)
            {
                await TagPushRequestedAsync(completedRepository, repositoryRequestVersion);
            }
        }

        internal async Task<bool> PushAfterCommitAsync(GitRepository repository, int repositoryRequestVersion, string commitHash, GitPushTarget pushTarget)
        {
            if (DataContext is not RemoteOperationsViewModel viewModel)
            {
                return false;
            }
            if (IsCurrentOperationRequest(viewModel, repository, repositoryRequestVersion) == false)
            {
                return false;
            }
            if (viewModel.CanPushTo == false)
            {
                return false;
            }
            if (viewModel.HasUpstream == false)
            {
                return false;
            }

            RemoteOperationTarget target = new(pushTarget.RemoteName, pushTarget.BranchName);
            // The setting can change while the commit runs. What was read when the user asked for the commit counts.
            bool includeSubmodules = pushTarget.SubmoduleSettings != null;
            await ShowOperationAsync(viewModel, RemoteOperationKind.Push, false, GetPushOperationName(includeSubmodules), $"{viewModel.CurrentBranchText} → {target.Remote}/{target.Branch}",
                (session, token) => PrepareAndPushAsync(session, target, false, Task.FromResult(pushTarget), commitHash, token), true, false, closeOnNoNewCommits: true);
            return true;
        }

        private static async Task<bool> PrepareAndPushAsync(RemoteOperationsViewModel session, RemoteOperationTarget target, bool confirmed, Task<GitPushTarget> pushTarget, string expectedCommitHash, CancellationToken cancellationToken)
        {
            if (await session.PrepareUpstreamPushAsync(target.Remote, target.Branch, expectedCommitHash, cancellationToken) == false)
            {
                return false;
            }
            GitPushTarget expectedTarget = await pushTarget.WaitAsync(cancellationToken);
            return await session.PushAsync(expectedTarget, confirmed, expectedCommitHash, cancellationToken);
        }

        private bool IsCurrentOperationRequest(RemoteOperationsViewModel viewModel, GitRepository repository, int repositoryRequestVersion)
        {
            if (_attached == false)
            {
                return false;
            }
            if (ReferenceEquals(DataContext, viewModel) == false)
            {
                return false;
            }
            if (repository == null)
            {
                return false;
            }
            if (GetRepositoryRequestVersion == null)
            {
                return false;
            }
            if (repositoryRequestVersion != GetRepositoryRequestVersion())
            {
                return false;
            }
            if (ReferenceEquals(viewModel.CurrentRepository, repository) == false)
            {
                return false;
            }
            return true;
        }

        private async Task<RemoteOperationsViewModel> ShowOperationAsync(RemoteOperationsViewModel viewModel, RemoteOperationKind kind, bool fetchAll, string operationName, string target, Func<RemoteOperationsViewModel, CancellationToken, Task<bool>> operation, bool closeOnSuccess, bool worktreeMayChange, bool closeOnNoNewCommits = false)
        {
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return null;
            }
            if (OperationQueue == null)
            {
                return null;
            }
            if (CreateOperationSession == null)
            {
                return null;
            }
            if (GetRepositoryRequestVersion == null)
            {
                return null;
            }
            GitRepository requestedRepository = viewModel.CurrentRepository;
            if (requestedRepository == null)
            {
                return null;
            }
            int repositoryRequestVersion = GetRepositoryRequestVersion();
            string requestedBranch = viewModel.CurrentBranchText;
            string requestedRemote = viewModel.SelectedRemote;
            bool requestedPrune = viewModel.Prune;
            RemoteOperationsViewModel session = CreateOperationSession();
            if (session == null)
            {
                return null;
            }
            RemoteOperationPresenter presenter = new(OperationQueue, requestedRepository, session,
                repositoryRequestVersion, requestedBranch, requestedRemote, requestedPrune, OperationFinishedAsync);
            using CancellationTokenSource cancellation = new();
            int feedbackVersion = ++_operationFeedbackVersion;
            viewModel.BeginOperationFeedback(kind);
            Func<Task<bool>> observedOperation = async () =>
            {
                try
                {
                    return await presenter.ExecuteAsync(kind, fetchAll, operationName, target, activeSession => operation(activeSession, cancellation.Token), worktreeMayChange, cancellation.Token);
                }
                finally
                {
                    if (feedbackVersion == _operationFeedbackVersion)
                    {
                        GitRepository feedbackRepository = session.CurrentRepository;
                        if (ReferenceEquals(viewModel.CurrentRepository, requestedRepository) == true)
                        {
                            feedbackRepository = requestedRepository;
                        }
                        if (IsCurrentOperationRequest(viewModel, feedbackRepository, repositoryRequestVersion) == true)
                        {
                            viewModel.ApplyOperationFeedback(session, kind);
                        }
                    }
                }
            };
            RemoteOperationWindow dialog = new(session, operationName, target, observedOperation, closeOnSuccess, StringHelper, ErrorLocalizer, cancellation, OperationQueue, requestedRepository.RootPath);
            dialog.CloseOnNoNewCommits = closeOnNoNewCommits;
            InternalDialogOpening?.Invoke();
            try
            {
                await dialog.ShowDialog(owner);
            }
            finally
            {
                InternalDialogClosed?.Invoke();
            }
            if (cancellation.IsCancellationRequested == true)
            {
                return null;
            }
            return session;
        }
    }
}
