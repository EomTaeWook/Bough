using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bough.App.Internals;
using Bough.App.Localization;
using Bough.App.ViewModels;
using Bough.App.ViewModels.Models;
using Bough.Core.Git;
using Bough.Core.Git.Models;
using Bough.Core.Internals;

namespace Bough.App.Presenters
{
    public class RemoteOperationExecutionPresenter
    {
        private readonly RemoteOperationsViewModel _model;
        private readonly GitRemoteOperationService _service;
        private readonly GitRepositoryService _repositoryService;
        private readonly StringHelper _strings;
        private readonly GitErrorLocalizer _errors;
        private CancellationTokenSource _cancellation;
        private CancellationTokenSource _loadCancellation;
        private int _requestVersion;

        public RemoteOperationExecutionPresenter(RemoteOperationsViewModel model, GitRemoteOperationService service,
            GitRepositoryService repositoryService, StringHelper strings, GitErrorLocalizer errors)
        {
            _model = model;
            _service = service;
            _repositoryService = repositoryService;
            _strings = strings;
            _errors = errors;
        }

        public bool CanCancel
        {
            get { return _model.IsBusy && _cancellation != null && _cancellation.IsCancellationRequested == false; }
        }

        internal void BeginOperationFeedback()
        {
            if (_model.IsBusy == true)
            {
                return;
            }
            _requestVersion++;
            _loadCancellation?.Cancel();
            _model.IsLoading = false;
        }
        internal int ReadVersion { get { return _requestVersion; } }

        internal bool ApplyAutoFetchState(GitRepository repository, int readVersion, GitRemoteState state, bool confirmsUpstream)
        {
            if (readVersion != _requestVersion)
            {
                return false;
            }
            if (ReferenceEquals(_model.CurrentRepository, repository) == false)
            {
                return false;
            }
            if (_model.IsBusy == true || _model.IsLoading == true)
            {
                return false;
            }
            _model.ApplyState(state, confirmsUpstream);
            return true;
        }

        public async Task SetRepositoryAsync(GitRepository repository, CancellationToken cancellationToken = default, bool propagateReadError = false)
        {
            _model.BindRepository(repository);
            if (repository == null)
            {
                return;
            }
            await RefreshAsync(cancellationToken, propagateReadError);
        }

        public void InvalidatePendingRequests()
        {
            _requestVersion++;
            _loadCancellation?.Cancel();
            _cancellation?.Cancel();
            _model.LatestOperationStateSnapshot = null;
            _model.IsBusy = false;
            _model.IsLoading = false;
        }

        public bool ApplyOperationStateSnapshot(RemoteOperationStateSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return false;
            }
            if (_model.CurrentRepository == null)
            {
                return false;
            }
            if (_model.IsBusy)
            {
                return false;
            }
            StringComparison comparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows())
            {
                comparison = StringComparison.OrdinalIgnoreCase;
            }
            if (string.Equals(_model.CurrentRepository.RootPath, snapshot.Repository.RootPath, comparison) == false)
            {
                return false;
            }
            if (string.Equals(snapshot.Repository.RootPath, snapshot.State.RepositoryRoot, comparison) == false)
            {
                return false;
            }

            _requestVersion++;
            _loadCancellation?.Cancel();
            _model.IsLoading = false;
            _model.CurrentRepository = snapshot.Repository;
            _model.ApplyState(snapshot.State, snapshot.ConfirmsUpstream);
            _model.LatestOperationStateSnapshot = snapshot;
            if (_model.HasOperationFeedback == false)
            {
                _model.StatusText = string.Empty;
            }
            return true;
        }

        public async Task RefreshAsync(CancellationToken cancellationToken = default, bool propagateReadError = false)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GitRepository repository = _model.CurrentRepository;
            if (repository == null)
            {
                return;
            }
            if (_model.IsBusy == true)
            {
                return;
            }
            _loadCancellation?.Cancel();
            using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _loadCancellation = cancellation;
            int request = ++_requestVersion;
            _model.IsLoading = true;
            if (_model.HasOperationFeedback == false)
            {
                _model.SetLocalizedStatusText(new LocalizedText("RemoteLoadingState"));
            }
            try
            {
                GitRemoteState state = await _service.GetStateAsync(repository, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (request != _requestVersion)
                {
                    return;
                }
                if (_model.CurrentRepository != repository)
                {
                    return;
                }
                _model.ApplyState(state);
                if (_model.HasOperationFeedback == false)
                {
                    if (state.Remotes.Count == 0) { _model.SetLocalizedStatusText(new LocalizedText("RemoteNoRemotesConfigured")); }
                    else if (state.IsDetached == true) { _model.SetLocalizedStatusText(new LocalizedText("RemoteDetachedHint")); }
                    else if (state.HasUpstream == false) { _model.SetLocalizedStatusText(new LocalizedText("RemoteNoUpstreamHint")); }
                    else { _model.SetLocalizedStatusText(new LocalizedText("RemoteStateRefreshed")); }
                }
            }
            catch (OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception exception)
            {
                if (request != _requestVersion)
                {
                    return;
                }
                if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                {
                    return;
                }
                _model.SetReadFailureStatusText(new LocalizedText(exception));
                if (propagateReadError == true)
                {
                    throw;
                }
            }
            finally
            {
                if (_loadCancellation == cancellation)
                {
                    _loadCancellation = null;
                }
                if (request == _requestVersion)
                {
                    _model.IsLoading = false;
                }
            }
        }

        public async Task<bool> FetchAsync(bool fetchAll)
        {
            string remote = _model.SelectedRemote;
            bool prune = _model.Prune;
            string progress = _strings.Format("RemoteFetchingFrom", remote);
            if (fetchAll == true)
            {
                progress = _strings.GetString("RemoteFetchingAll");
            }
            return await RunAsync(progress, async (repository, state, token) =>
            {
                GitFetchResult result = await _service.FetchAsync(repository, state, remote, fetchAll, prune, token);
                bool fetchedUpstream = result.SucceededRemotes.Contains(state.UpstreamRemote, StringComparer.Ordinal);
                string succeeded = string.Join(", ", result.SucceededRemotes);
                List<string> changed = new(result.UpdatedReferences);
                foreach (string removed in result.RemovedReferences)
                {
                    changed.Add(_strings.Format("RemoteRemovedReference", removed));
                }
                string updated = _strings.GetString("RemoteNoReferenceChanges");
                if (changed.Count > 0)
                {
                    updated = string.Join(", ", changed);
                }
                if (result.ReferenceError != null)
                {
                    updated = _strings.GetString("RemoteReferenceChangesUnknown");
                }
                string message = _strings.Format("RemoteFetchResult", succeeded, updated);
                if (result.FailedRemotes.Count > 0)
                {
                    List<string> failures = [];
                    foreach (GitFetchFailure failure in result.FailedRemotes)
                    {
                        string reason = failure.Error;
                        if (reason.Length == 0)
                        {
                            reason = _strings.Format("RemoteGitExitWithoutOutput", failure.ExitCode);
                        }
                        failures.Add(_strings.Format("RemoteFetchFailureItem", failure.Remote, reason));
                    }
                    message += _strings.Format("RemoteFetchFailures", string.Join("; ", failures));
                    if (result.SucceededRemotes.Count > 0)
                    {
                        return new OperationExecutionResult(new LocalizedText("RemoteFetchFailedSummary", string.Join(", ", result.FailedRemotes.Select(failure => failure.Remote))), RemoteOperationOutcome.PartiallySucceeded, message, fetchedUpstream: fetchedUpstream);
                    }
                    return new OperationExecutionResult(new LocalizedText("RemoteFetchFailedSummary", string.Join(", ", result.FailedRemotes.Select(failure => failure.Remote))), RemoteOperationOutcome.Failed, message);
                }
                LocalizedText fetched = new("RemoteFetchResult", succeeded, updated);
                if (result.ReferenceError == null)
                {
                    return new OperationExecutionResult(fetched, RemoteOperationOutcome.Succeeded, fetchedUpstream: fetchedUpstream);
                }
                if (result.ReferenceError is OperationCanceledException)
                {
                    // The state check that follows is canceled too and says so.
                    return new OperationExecutionResult(new LocalizedText("RemoteFetchCompleted"), RemoteOperationOutcome.Succeeded, fetchedUpstream: fetchedUpstream);
                }
                return new OperationExecutionResult(new LocalizedText("RemoteStateRefreshFailed", fetched, new LocalizedText(result.ReferenceError)), RemoteOperationOutcome.RefreshFailed, fetchedUpstream: fetchedUpstream);
            });
        }

        public async Task<IReadOnlyList<string>> GetRemoteBranchesAsync(string remote)
        {
            GitRepository repository = _model.CurrentRepository;
            if (repository == null)
            {
                return Array.Empty<string>();
            }
            GitRemoteState state = _model.RemoteState;
            if (state == null)
            {
                return await _service.GetRemoteBranchesAsync(repository, remote);
            }
            return await _service.GetRemoteBranchesAsync(repository, state, remote);
        }

        public async Task ValidatePushTargetAsync(string remote, string branch)
        {
            GitRepository repository = _model.CurrentRepository;
            if (repository == null)
            {
                throw new GitException("RemoteSelectRepository", null, Array.Empty<object>());
            }
            GitRemoteState state = _model.RemoteState;
            if (state == null)
            {
                await _service.ValidatePushTargetAsync(repository, remote, branch);
                return;
            }
            await _service.ValidatePushTargetAsync(repository, state, remote, branch);
        }

        public async Task<bool> PullAsync(GitPullStrategy strategy, string remote, string branch, bool includeSubmodules = false, CancellationToken cancellationToken = default)
        {
            int request = _requestVersion + 1;
            IProgress<GitPullProgress> progress = new Progress<GitPullProgress>(update => ApplyPullProgress(request, update));
            return await RunAsync(_strings.Format("RemotePullingFrom", remote, branch), async (repository, state, token) =>
            {
                LocalizedText parentCompletion = new("RemotePullCompleted", FormatStrategy(strategy), remote, branch);
                bool fetchedUpstream = remote == state.UpstreamRemote;
                if (branch != state.UpstreamBranch)
                {
                    fetchedUpstream = false;
                }
                if (includeSubmodules == false)
                {
                    await _service.PullWithProgressAsync(repository, state, remote, branch, strategy, progress, token);
                    return new OperationExecutionResult(parentCompletion, RemoteOperationOutcome.Succeeded, fetchedUpstream: fetchedUpstream);
                }

                string operationName = _strings.GetString("RemotePullScopeSubmodules");
                GitPullResult result = await Task.Run(() => _service.PullWithProgressAsync(repository, state, remote, branch, strategy, progress, token, includeSubmodules: true, operationName: operationName), token);
                List<LocalizedText> lines = new();
                List<string> diagnostics = new();
                int updated = 0;
                int alreadyCurrent = 0;
                int skipped = 0;
                int failed = 0;
                foreach (GitPullSubmoduleResult submodule in result.Submodules)
                {
                    switch (submodule.Outcome)
                    {
                        case GitPullSubmoduleOutcome.Updated:
                            updated++;
                            lines.Add(new LocalizedText("RemotePullSubmoduleUpdated", submodule.Path));
                            break;
                        case GitPullSubmoduleOutcome.AlreadyCurrent:
                            alreadyCurrent++;
                            lines.Add(new LocalizedText("RemotePullSubmoduleCurrent", submodule.Path));
                            break;
                        case GitPullSubmoduleOutcome.Skipped:
                            skipped++;
                            lines.Add(new LocalizedText("RemotePullSubmoduleSkipped", submodule.Path, new LocalizedText(submodule.Error)));
                            break;
                        case GitPullSubmoduleOutcome.Failed:
                            failed++;
                            lines.Add(new LocalizedText("RemotePullSubmoduleFailed", submodule.Path, new LocalizedText(submodule.Error)));
                            break;
                        case GitPullSubmoduleOutcome.Canceled:
                            lines.Add(new LocalizedText("RemotePullSubmoduleCanceled", submodule.Path));
                            break;
                    }
                    if (submodule.Error is GitRemoteOperationException remoteError)
                    {
                        if (remoteError.Details.Length > 0)
                        {
                            diagnostics.Add(submodule.Path + Environment.NewLine + remoteError.Details);
                        }
                    }
                }
                LocalizedText summary = new("RemotePullSubmodulesSummary", parentCompletion, updated, alreadyCurrent, skipped, failed);
                RemoteOperationOutcome outcome = RemoteOperationOutcome.Succeeded;
                if (skipped + failed > 0)
                {
                    outcome = RemoteOperationOutcome.PartiallySucceeded;
                }
                if (result.SubmoduleError != null)
                {
                    summary = new LocalizedText("RemotePullSubmodulesFailed", summary, new LocalizedText(result.SubmoduleError));
                    outcome = RemoteOperationOutcome.PartiallySucceeded;
                    if (result.SubmoduleError is GitRemoteOperationException remoteError)
                    {
                        if (remoteError.Details.Length > 0)
                        {
                            diagnostics.Add(remoteError.Details);
                        }
                    }
                }
                if (result.SubmodulesCanceled)
                {
                    summary = new LocalizedText("RemotePullSubmodulesCanceled", summary);
                    outcome = RemoteOperationOutcome.PartiallySucceeded;
                    fetchedUpstream = false;
                }
                return new OperationExecutionResult(summary, outcome, string.Join(Environment.NewLine + Environment.NewLine, diagnostics), lines, result.SubmodulesCanceled, fetchedUpstream);
            }, cancellationToken);
        }

        public Task<GitPushTarget> GetPushTargetAsync(GitRepository repository, string remote, string branch, bool includeSubmodules)
        {
            return Task.Run(() => _service.GetPushTargetAsync(repository, remote, branch, includeSubmodules));
        }

        public Task<GitPushTarget> GetUpstreamPushTargetAsync(GitRepository repository, bool includeSubmodules)
        {
            GitRemoteState shownState = _model.RemoteState;
            return Task.Run(() => _service.GetUpstreamPushTargetAsync(repository, shownState, includeSubmodules));
        }

        public async Task<bool> PushAsync(GitPushTarget target, bool targetConfirmed, string expectedCommitHash = null, CancellationToken cancellationToken = default)
        {
            string remote = target.RemoteName;
            string branch = target.BranchName;
            int request = _requestVersion + 1;
            GitSubmodulePush submodulePush = null;
            if (target.SubmoduleSettings != null)
            {
                submodulePush = new GitSubmodulePush(_strings.GetString("RemotePushAction"), new Progress<string>(path => ShowSubmodulePush(request, path)));
            }
            bool needsAttention = false;
            bool succeeded = await RunAsync(_strings.Format("RemotePushingTo", remote, branch), async (repository, state, token) =>
            {
                IReadOnlyList<GitLargeFileCandidate> rejectedFiles = await Task.Run(() => _service.FindRejectedPushFilesAsync(repository, state, target, token), token);
                string rejectedPaths = string.Join(", ", rejectedFiles.Select(file => file.Path));
                if (rejectedFiles.Count > 0)
                {
                    bool accepted = false;
                    if (_model.LfsPushConfirmation != null)
                    {
                        accepted = await _model.LfsPushConfirmation(rejectedFiles, token);
                    }
                    token.ThrowIfCancellationRequested();
                    if (accepted == false)
                    {
                        return new OperationExecutionResult(new LocalizedText("RemotePushLargeFilesStopped", rejectedPaths), RemoteOperationOutcome.Canceled);
                    }

                    _model.SetLocalizedOperationStageText(new LocalizedText("RemotePushLfsConverting"));
                    _model.HasRewrittenCommits = true;
                    try
                    {
                        state = await Task.Run(() => _service.ConvertRejectedPushFilesAsync(repository, state, target, rejectedFiles, token), token);
                    }
                    finally
                    {
                        _model.OperationStageText = string.Empty;
                    }
                    if (expectedCommitHash != null)
                    {
                        expectedCommitHash = state.HeadHash;
                    }
                }

                GitPushResult result;
                try
                {
                    result = await Task.Run(() => _service.PushAsync(repository, state, target, targetConfirmed, submodulePush, expectedCommitHash, token), token);
                }
                catch (Exception exception) when (submodulePush?.SentPaths.Count > 0)
                {
                    return CreateStoppedPushResult(exception, submodulePush.SentPaths);
                }
                finally
                {
                    ShowSubmodulePush(request, string.Empty);
                }
                if (result.HasSent == false)
                {
                    return new OperationExecutionResult(new LocalizedText("RemotePushNoNewCommits"), RemoteOperationOutcome.NoNewCommits);
                }
                LocalizedText completion = new("RemotePushCompleted", remote, branch);
                if (submodulePush?.SentPaths.Count > 0)
                {
                    completion = new LocalizedText("RemotePushCompletedWithSubmodules", remote, branch, string.Join(", ", submodulePush.SentPaths));
                }
                if (rejectedFiles.Count > 0)
                {
                    completion = new LocalizedText("RemotePushCompletedWithLfs", completion, rejectedPaths);
                }
                IReadOnlyList<LocalizedText> detailLines = null;
                if (result.UpstreamError != null)
                {
                    completion = new LocalizedText("RemotePushCompletedWithoutUpstream", completion);
                    detailLines = [new LocalizedText(result.UpstreamError)];
                }
                if (result.UnsentParentLink != null)
                {
                    needsAttention = true;
                    completion = CreateUnsentParentText(completion, result.UnsentParentLink);
                }
                if (result.UnsentSubmodules.Count > 0)
                {
                    // Once the user knows, later commits that leave the submodule alone must not stop for it.
                    needsAttention = needsAttention || result.UnsentSubmodules.Any(submodule => submodule.IsNew);
                    completion = new LocalizedText("RemotePushCompletedWithUnsentSubmodules", completion, string.Join('\n', result.UnsentSubmodules.Select(DescribeUnsentSubmodule)));
                }
                return new OperationExecutionResult(completion, RemoteOperationOutcome.Succeeded, detailLines: detailLines);
            }, cancellationToken);
            if (needsAttention == true)
            {
                // The window of a push after a commit closes by itself on success, and the user has to read this.
                return false;
            }
            return succeeded;
        }

        private static LocalizedText CreateUnsentParentText(LocalizedText completion, GitUnsentParentLink link)
        {
            string parentName = Path.GetFileName(link.ParentRootPath);
            string commit = link.CommitHash.Substring(0, 8);
            if (link.MissingRemote != null)
            {
                return new LocalizedText("RemotePushCompletedToOtherRemote", completion, parentName, commit, link.MissingRemote);
            }
            return new LocalizedText("RemotePushCompletedWithUnsentParent", completion, parentName, commit);
        }

        private static string DescribeUnsentSubmodule(GitUnsentSubmodule submodule)
        {
            string description = $"{submodule.Path} ({submodule.CommitHash.Substring(0, 8)})";
            if (submodule.MissingRemote != null)
            {
                // The submodule can have nothing to push to the remote of its branch.
                description += " → " + submodule.MissingRemote;
            }
            return description;
        }

        // The submodules that were sent stay on their remotes, so the message has to name them.
        private static OperationExecutionResult CreateStoppedPushResult(Exception exception, IReadOnlyList<string> sentPaths)
        {
            LocalizedText reason = new(exception);
            bool canceled = exception is OperationCanceledException;
            if (canceled == true)
            {
                reason = new LocalizedText("RemoteOperationCanceled");
            }
            string details = string.Empty;
            if (exception is GitRemoteOperationException remoteException)
            {
                details = remoteException.Details;
            }
            return new OperationExecutionResult(new LocalizedText("RemotePushStoppedAfterSubmodules", reason, string.Join(", ", sentPaths)), RemoteOperationOutcome.PartiallySucceeded, details, submoduleWorkCanceled: canceled);
        }

        private void ShowSubmodulePush(int request, string path)
        {
            if (request != _requestVersion)
            {
                return;
            }
            if (_model.IsBusy == false)
            {
                return;
            }
            if (path.Length == 0)
            {
                _model.OperationStageText = string.Empty;
                return;
            }
            _model.SetLocalizedOperationStageText(new LocalizedText("RemotePushSubmoduleSending", path));
        }

        public async Task<bool> PrepareUpstreamPushAsync(string remote, string branch, string expectedCommitHash = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GitRepository repository = _model.CurrentRepository;
            GitRemoteState previous = _model.RemoteState;
            if (repository == null)
            {
                return false;
            }
            if (previous == null)
            {
                return false;
            }
            if (_model.IsBusy)
            {
                return false;
            }
            if (previous.HasUpstream == false)
            {
                return true;
            }
            if (remote != previous.UpstreamRemote)
            {
                return true;
            }
            if (branch != previous.UpstreamBranch)
            {
                return true;
            }

            _loadCancellation?.Cancel();
            using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _loadCancellation = cancellation;
            int request = ++_requestVersion;
            _model.IsLoading = true;
            _model.SetLocalizedStatusText(new LocalizedText("RemoteCheckingPushState"));
            _model.LastOperationOutcome = RemoteOperationOutcome.None;
            try
            {
                GitRemoteState latest = await _service.GetStateAsync(repository, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (request != _requestVersion)
                {
                    return false;
                }
                if (_model.CurrentRepository != repository)
                {
                    return false;
                }

                _model.ApplyState(latest);
                if (expectedCommitHash != null)
                {
                    // Check this before the outgoing count: a reset branch can have nothing left to send.
                    if (latest.HeadHash != expectedCommitHash)
                    {
                        _model.SetLocalizedStatusText(new LocalizedText("PushAfterCommitHeadChanged"));
                        _model.LastOperationOutcome = RemoteOperationOutcome.Failed;
                        return false;
                    }
                }
                if (latest.BranchName != previous.BranchName)
                {
                    _model.SetLocalizedStatusText(new LocalizedText("RemotePushBranchChanged"));
                    return false;
                }
                if (latest.UpstreamRemote != remote)
                {
                    _model.SetLocalizedStatusText(new LocalizedText("RemotePushUpstreamChanged"));
                    return false;
                }
                if (latest.UpstreamBranch != branch)
                {
                    _model.SetLocalizedStatusText(new LocalizedText("RemotePushUpstreamChanged"));
                    return false;
                }
                if (_model.HasNoOutgoingPushCommits)
                {
                    _model.SetLocalizedStatusText(_model.GetNoNewCommitsText());
                    _model.LastOperationOutcome = RemoteOperationOutcome.NoNewCommits;
                    return false;
                }
                _model.SetLocalizedStatusText(new LocalizedText("RemotePushCommitsConfirmed"));
                return true;
            }
            catch (OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }
            catch (Exception exception)
            {
                if (request == _requestVersion)
                {
                    _model.SetLocalizedStatusText(new LocalizedText(exception));
                }
                return false;
            }
            finally
            {
                if (_loadCancellation == cancellation)
                {
                    _loadCancellation = null;
                }
                if (request == _requestVersion)
                {
                    _model.IsLoading = false;
                }
            }
        }

        public void Cancel()
        {
            if (_loadCancellation != null)
            {
                if (_loadCancellation.IsCancellationRequested == false)
                {
                    _loadCancellation.Cancel();
                    _model.SetLocalizedStatusText(new LocalizedText("RemoteCancelRequested"));
                    _model.NotifyState();
                }
            }
            if (_model.IsBusy == false)
            {
                return;
            }
            if (_cancellation == null)
            {
                return;
            }
            if (_cancellation.IsCancellationRequested == true)
            {
                return;
            }
            _model.SetLocalizedStatusText(new LocalizedText("RemoteCancelRequested"));
            _cancellation.Cancel();
            _model.NotifyState();
        }

        internal void ReportCompletionFailure(Exception exception)
        {
            LocalizedText error = new(exception);
            object completedMessage = _model.StatusTextArgument;
            _model.SetLocalizedStatusText(new LocalizedText("RemoteStateRefreshFailed", completedMessage, error));
            if (_model.LastOperationOutcome == RemoteOperationOutcome.Succeeded)
            {
                _model.LastOperationOutcome = RemoteOperationOutcome.RefreshFailed;
            }
            if (_model.LastOperationOutcome == RemoteOperationOutcome.NoNewCommits)
            {
                _model.LastOperationOutcome = RemoteOperationOutcome.RefreshFailed;
            }
            _model.NotifyState();
        }

        private void ApplyPullProgress(int request, GitPullProgress progress)
        {
            if (request != _requestVersion)
            {
                return;
            }
            if (_model.IsBusy == false)
            {
                return;
            }
            if (progress.Stage == GitPullStage.Fetching)
            {
                _model.SetLocalizedOperationStageText(new LocalizedText("RemoteStageFetching"));
            }
            if (progress.Stage == GitPullStage.Inspecting)
            {
                _model.SetLocalizedOperationStageText(new LocalizedText("RemoteStageInspecting"));
            }
            if (progress.Stage == GitPullStage.Applying)
            {
                _model.SetLocalizedOperationStageText(new LocalizedText("RemoteStageApplying"));
            }
            if (progress.Stage == GitPullStage.UpdatingSubmodules)
            {
                _model.SetLocalizedOperationStageText(new LocalizedText("RemotePullSubmodulesUpdating"));
                _model.TransferStatusText = string.Empty;
            }
            if (progress.TransferStatus != null)
            {
                _model.SetLocalizedTransferStatusText(new LocalizedText(progress.TransferStatus.Key, progress.TransferStatus.Arguments.ToArray()));
            }
        }

        private async Task<bool> RunAsync(string progressText, Func<GitRepository, GitRemoteState, CancellationToken, Task<OperationExecutionResult>> operation, CancellationToken cancellationToken = default)
        {
            GitRepository repository = _model.CurrentRepository;
            GitRemoteState state = _model.RemoteState;
            if (repository == null)
            {
                return false;
            }
            if (state == null)
            {
                return false;
            }
            if (_model.IsBusy == true)
            {
                return false;
            }
            _loadCancellation?.Cancel();
            _model.IsLoading = false;
            int request = ++_requestVersion;
            _model.LatestOperationStateSnapshot = null;
            using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _cancellation = cancellation;
            _model.IsBusy = true;
            _model.StatusText = progressText;
            _model.LastOperationOutcome = RemoteOperationOutcome.Running;
            _model.OperationStageText = string.Empty;
            _model.TransferStatusText = string.Empty;
            _model.OperationDetailsText = string.Empty;
            OperationExecutionResult completedResult = null;
            try
            {
                completedResult = await operation(repository, state, cancellation.Token);
                if (request != _requestVersion)
                {
                    return false;
                }
                if (_model.CurrentRepository != repository)
                {
                    return false;
                }
                _model.SetOperationDetails(completedResult.Details, completedResult.DetailLines);
                if (_model.OperationStageText.Length > 0)
                {
                    _model.SetLocalizedOperationStageText(new LocalizedText("RemoteStageCheckingState"));
                }
                CancellationToken refreshToken = completedResult.SubmoduleWorkCanceled ? CancellationToken.None : cancellation.Token;
                GitRepository updated = await _repositoryService.OpenAsync(repository.RootPath, refreshToken);
                if (request != _requestVersion)
                {
                    return false;
                }
                if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                {
                    return false;
                }
                GitRemoteState updatedState = await _service.GetStateAsync(updated, refreshToken);
                if (request != _requestVersion)
                {
                    return false;
                }
                if (_model.CurrentRepository != repository)
                {
                    return false;
                }
                bool confirmsUpstream = false;
                if (completedResult.FetchedUpstream)
                {
                    if (cancellation.IsCancellationRequested == false)
                    {
                        confirmsUpstream = RemoteOperationsViewModel.ConfirmsUpstream(state, updatedState);
                    }
                }
                _model.CurrentRepository = updated;
                _model.ApplyState(updatedState, confirmsUpstream);
                _model.LatestOperationStateSnapshot = new RemoteOperationStateSnapshot(updated, updatedState, confirmsUpstream);
                _model.SetLocalizedStatusText(completedResult.Message);
                _model.LastOperationOutcome = completedResult.Outcome;
                if (completedResult.Outcome == RemoteOperationOutcome.NoNewCommits)
                {
                    _model.NotifyState();
                    return false;
                }
                if (_model.OperationStageText.Length > 0)
                {
                    _model.SetLocalizedOperationStageText(new LocalizedText("RemoteStageComplete"));
                }
                if (completedResult.Outcome == RemoteOperationOutcome.Succeeded || completedResult.Outcome == RemoteOperationOutcome.PartiallySucceeded || completedResult.Outcome == RemoteOperationOutcome.RefreshFailed)
                {
                    _model.NotifyOperationCompleted(updated);
                }
                if (completedResult.Outcome == RemoteOperationOutcome.Succeeded)
                {
                    _model.PullStrategiesRequested = false;
                }
                _model.NotifyState();
                return completedResult.Outcome == RemoteOperationOutcome.Succeeded;
            }
            catch (OperationCanceledException)
            {
                if (request == _requestVersion)
                {
                    if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                    {
                        return false;
                    }
                    LocalizedText refreshError = await RefreshAfterOutcomeAsync(repository, request);
                    if (request != _requestVersion)
                    {
                        return false;
                    }
                    if (_model.LatestOperationStateSnapshot == null)
                    {
                        if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                        {
                            return false;
                        }
                    }
                    else if (ReferenceEquals(_model.CurrentRepository, _model.LatestOperationStateSnapshot.Repository) == false)
                    {
                        return false;
                    }
                    if (completedResult == null)
                    {
                        _model.SetLocalizedStatusText(new LocalizedText("RemoteOperationCanceled"));
                        _model.LastOperationOutcome = RemoteOperationOutcome.Canceled;
                    }
                    else
                    {
                        _model.SetLocalizedStatusText(new LocalizedText("RemoteStateCheckCanceled", completedResult.Message));
                        _model.LastOperationOutcome = RemoteOperationOutcome.RefreshFailed;
                    }
                    if (refreshError != null)
                    {
                        _model.SetLocalizedStatusText(new LocalizedText("RemoteStateRefreshFailed", _model.StatusTextArgument, refreshError));
                    }
                }
                return false;
            }
            catch (Exception exception)
            {
                if (request == _requestVersion)
                {
                    if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                    {
                        return false;
                    }
                    LocalizedText refreshError = await RefreshAfterOutcomeAsync(repository, request);
                    if (request != _requestVersion)
                    {
                        return false;
                    }
                    if (_model.LatestOperationStateSnapshot == null)
                    {
                        if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                        {
                            return false;
                        }
                    }
                    else if (ReferenceEquals(_model.CurrentRepository, _model.LatestOperationStateSnapshot.Repository) == false)
                    {
                        return false;
                    }
                    _model.SetLocalizedStatusText(new LocalizedText(exception));
                    if (completedResult == null)
                    {
                        if (exception is GitRemoteOperationException remoteException)
                        {
                            _model.OperationDetailsText = remoteException.Details;
                        }
                        _model.LastOperationOutcome = RemoteOperationOutcome.Failed;
                    }
                    else
                    {
                        _model.SetLocalizedStatusText(new LocalizedText("RemoteStateRefreshFailed", completedResult.Message, new LocalizedText(exception)));
                        _model.LastOperationOutcome = RemoteOperationOutcome.RefreshFailed;
                    }
                    if (refreshError != null)
                    {
                        _model.SetLocalizedStatusText(new LocalizedText("RemoteStateRefreshFailed", _model.StatusTextArgument, refreshError));
                    }
                    if (IsPullDivergence(exception))
                    {
                        _model.PullStrategiesRequested = true;
                        _model.NotifyState();
                    }
                }
                return false;
            }
            finally
            {
                if (request == _requestVersion)
                {
                    _model.IsBusy = false;
                }
                if (_cancellation == cancellation)
                {
                    _cancellation = null;
                }
            }
        }

        private async Task<LocalizedText> RefreshAfterOutcomeAsync(GitRepository repository, int request)
        {
            try
            {
                GitRepository updated = await _repositoryService.OpenAsync(repository.RootPath);
                if (request != _requestVersion)
                {
                    return null;
                }
                if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                {
                    return null;
                }
                GitRemoteState state = await _service.GetStateAsync(updated);
                if (request != _requestVersion)
                {
                    return null;
                }
                if (_model.CurrentRepository != repository)
                {
                    return null;
                }
                _model.CurrentRepository = updated;
                _model.ApplyState(state);
                _model.LatestOperationStateSnapshot = new RemoteOperationStateSnapshot(updated, state);
                _model.NotifyOperationCompleted(updated);
                return null;
            }
            catch (Exception exception)
            {
                if (request != _requestVersion)
                {
                    return null;
                }
                if (ReferenceEquals(_model.CurrentRepository, repository) == false)
                {
                    return null;
                }
                return new LocalizedText(exception);
            }
        }

        private LocalizedText FormatStrategy(GitPullStrategy strategy)
        {
            if (strategy == GitPullStrategy.Merge)
            {
                return new LocalizedText("RemoteStrategyMerge");
            }
            if (strategy == GitPullStrategy.Rebase)
            {
                return new LocalizedText("RemoteStrategyRebase");
            }
            return new LocalizedText("RemoteStrategyFastForward");
        }

        private static bool IsPullDivergence(Exception exception)
        {
            if (exception is GitRemoteOperationException remoteException)
            {
                if (remoteException.ErrorCode == "RemotePullFastForwardUnavailable")
                {
                    return true;
                }
            }

            string diagnostic = exception.Message;
            if (exception is GitException gitException)
            {
                foreach (object argument in gitException.Arguments)
                {
                    if (argument is string value)
                    {
                        diagnostic += " " + value;
                    }
                }
            }
            return diagnostic.Contains("fast-forward", StringComparison.OrdinalIgnoreCase)
                || diagnostic.Contains("divergent", StringComparison.OrdinalIgnoreCase);
        }

        private class OperationExecutionResult
        {
            public OperationExecutionResult(LocalizedText message, RemoteOperationOutcome outcome, string details = "", IReadOnlyList<LocalizedText> detailLines = null, bool submoduleWorkCanceled = false, bool fetchedUpstream = false)
            {
                Message = message;
                Outcome = outcome;
                Details = details;
                DetailLines = detailLines;
                SubmoduleWorkCanceled = submoduleWorkCanceled;
                FetchedUpstream = fetchedUpstream;
            }

            public LocalizedText Message { get; }
            public RemoteOperationOutcome Outcome { get; }
            public string Details { get; }
            public IReadOnlyList<LocalizedText> DetailLines { get; }
            public bool SubmoduleWorkCanceled { get; }
            public bool FetchedUpstream { get; }
        }
    }
}
