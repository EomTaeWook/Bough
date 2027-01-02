using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dignus.Collections;
using Bough.Core.Git.Models;
using Bough.Core.Internals;

namespace Bough.Core.Git
{
    public class GitRemoteOperationService
    {
        private readonly GitCommandRunner _runner;
        private readonly GitReferenceService _referenceService;
        private readonly GitOwnFileService _ownFileService;
        private readonly GitOperationQueue _operationQueue;
        private readonly GitLfsService _lfsService;
        private static readonly string[] _operationMarkers = ["MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "rebase-merge", "rebase-apply", "sequencer", "BISECT_START", "index.lock", "HEAD.lock"];
        private const int _submoduleReaderCount = 4;
        private const string _submodulePathPattern = "^submodule\\..*\\.path$";
        private static readonly string[] _submoduleUpstreamArguments = new string[] { "for-each-ref", "--format=%(refname)%00%(HEAD)%00%(upstream:remotename)%00%(upstream:remoteref)", "refs/heads" };
        private static readonly string[] _branchHistoryArguments = new string[] { "rev-list", "-g", "--branches" };
        private static readonly string[] _remoteAddressArguments = new string[] { "remote", "-v" };
        private static readonly string[] _remoteArguments = new string[] { "remote" };
        private static readonly string[] _currentBranchArguments = new string[] { "symbolic-ref", "--quiet", "--short", "HEAD" };
        private static readonly string[] _verifyHeadArguments = new string[] { "rev-parse", "--verify", "HEAD" };
        private static readonly string[] _findHeadArguments = new string[] { "rev-parse", "--verify", "--quiet", "HEAD" };
        private static readonly string[] _mergeHeadPathArguments = new string[] { "rev-parse", "--git-path", "MERGE_HEAD" };
        private static readonly string[] _fetchHeadArguments = new string[] { "rev-parse", "--verify", "FETCH_HEAD^{commit}" };
        private static readonly string[] _remoteReferencesArguments = new string[] { "for-each-ref", "--format=%(refname:short)%00%(objectname)", "refs/remotes", "refs/tags" };

        public GitRemoteOperationService(GitCommandRunner runner, GitReferenceService referenceService, GitOwnFileService ownFileService, GitOperationQueue operationQueue, GitLfsService lfsService)
        {
            _runner = runner;
            _referenceService = referenceService;
            _ownFileService = ownFileService;
            _operationQueue = operationQueue;
            _lfsService = lfsService;
        }

        public async Task<GitRemoteState> GetStateAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            Task<GitCommandResult> remoteRead = _runner.RunAsync(repository.RootPath, _remoteArguments, false, cancellationToken);
            Task<GitCommandResult> branchRead = _runner.RunQueryAsync(repository.RootPath, _currentBranchArguments, cancellationToken);
            await Task.WhenAll(remoteRead, branchRead);
            GitCommandResult remoteResult = await remoteRead;
            GitCommandResult branchResult = await branchRead;
            string[] remotes = remoteResult.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            string branch = string.Empty;
            if (branchResult.ExitCode == 0)
            {
                branch = branchResult.Output.Trim();
            }

            string head = string.Empty;
            string upstreamName = string.Empty;
            string upstreamRemote = string.Empty;
            string upstreamBranch = string.Empty;
            int ahead = 0;
            int behind = 0;
            if (branch.Length > 0)
            {
                GitCommandResult trackingResult = await _runner.RunAsync(repository.RootPath,
                    new string[] { "for-each-ref", "--format=%(refname)%00%(objectname)%00%(upstream:short)%00%(upstream:remotename)%00%(upstream:remoteref)%00%(upstream:track,nobracket)", $"refs/heads/{branch}" }, false, cancellationToken);
                foreach (string row in trackingResult.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] fields = row.TrimEnd('\r').Split('\0');
                    if (fields.Length != 6)
                    {
                        throw new GitException("RemoteStateOutputInvalid", null, Array.Empty<object>());
                    }
                    if (fields[0] != $"refs/heads/{branch}")
                    {
                        continue;
                    }

                    head = fields[1];
                    if (fields[5].Trim('[', ']') == "gone")
                    {
                        break;
                    }

                    upstreamName = fields[2];
                    string remote = fields[3];
                    string remoteRef = fields[4];
                    if (remotes.Contains(remote, StringComparer.Ordinal))
                    {
                        if (remoteRef.StartsWith("refs/heads/", StringComparison.Ordinal))
                        {
                            upstreamRemote = remote;
                            upstreamBranch = remoteRef["refs/heads/".Length..];
                        }
                    }

                    bool trackingKnown = fields[5].Length == 0;
                    foreach (string count in fields[5].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (count.StartsWith("ahead ", StringComparison.Ordinal))
                        {
                            trackingKnown = int.TryParse(count["ahead ".Length..], out ahead);
                            if (trackingKnown == false)
                            {
                                break;
                            }
                            continue;
                        }
                        if (count.StartsWith("behind ", StringComparison.Ordinal))
                        {
                            trackingKnown = int.TryParse(count["behind ".Length..], out behind);
                            if (trackingKnown == false)
                            {
                                break;
                            }
                            continue;
                        }
                        trackingKnown = false;
                        break;
                    }
                    if (trackingKnown == false)
                    {
                        ahead = -1;
                        behind = -1;
                    }
                    break;
                }
            }
            else
            {
                GitCommandResult headResult = await _runner.RunQueryAsync(repository.RootPath, _findHeadArguments, cancellationToken);
                if (headResult.ExitCode == 0)
                {
                    head = headResult.Output.Trim();
                }
            }

            return new GitRemoteState(repository.RootPath, branch, head, upstreamName, upstreamRemote, upstreamBranch, ahead, behind, Array.AsReadOnly(remotes));
        }

        public async Task<IReadOnlyList<string>> GetRemoteBranchesAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            GitRemoteState state = await GetStateAsync(repository, cancellationToken);
            return await GetRemoteBranchesAsync(repository, state, remoteName, cancellationToken);
        }

        public async Task<IReadOnlyList<string>> GetRemoteBranchesAsync(GitRepository repository, GitRemoteState state, string remoteName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(state);
            if (state.RepositoryRoot != repository.RootPath)
            {
                throw new GitException("RemoteRepositoryChanged", null, Array.Empty<object>());
            }
            string remote = ResolveRemote(state, remoteName);
            string prefix = $"refs/remotes/{remote}/";
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "for-each-ref", "--format=%(refname)%00%(symref)", prefix }, false, cancellationToken);
            List<string> branches = [];
            foreach (string line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] fields = line.TrimEnd('\r').Split('\0');
                if (fields.Length != 2)
                {
                    continue;
                }
                if (fields[1].Length > 0)
                {
                    continue;
                }
                if (fields[0].StartsWith(prefix, StringComparison.Ordinal) == false)
                {
                    continue;
                }
                branches.Add(fields[0].Substring(prefix.Length));
            }
            branches.Sort(StringComparer.Ordinal);
            return branches.AsReadOnly();
        }

        public async Task ValidatePushTargetAsync(GitRepository repository, string remoteName, string branchName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            GitRemoteState state = await GetStateAsync(repository, cancellationToken);
            await ValidatePushTargetAsync(repository, state, remoteName, branchName, cancellationToken);
        }

        public async Task ValidatePushTargetAsync(GitRepository repository, GitRemoteState state, string remoteName, string branchName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(state);
            if (state.RepositoryRoot != repository.RootPath)
            {
                throw new GitException("RemoteRepositoryChanged", null, Array.Empty<object>());
            }
            ResolveRemote(state, remoteName);
            if (string.IsNullOrWhiteSpace(branchName) == true)
            {
                throw new GitException("RemoteTargetBranchRequired", null, Array.Empty<object>());
            }
            await VerifyBranchNameAsync(repository, branchName.Trim(), cancellationToken);
        }

        public Task<GitFetchResult> FetchAsync(GitRepository repository, GitRemoteState expected, string remoteName, bool fetchAll, bool prune, CancellationToken cancellationToken = default)
        {
            return FetchCoreAsync(repository, expected, remoteName, fetchAll, prune, false, cancellationToken);
        }

        public Task<GitFetchResult> FetchAutomaticallyAsync(GitRepository repository, GitRemoteState expected, CancellationToken cancellationToken)
        {
            return FetchCoreAsync(repository, expected, expected.UpstreamRemote, false, false, true, cancellationToken);
        }

        private async Task<GitFetchResult> FetchCoreAsync(GitRepository repository, GitRemoteState expected, string remoteName, bool fetchAll, bool prune, bool nonInteractive, CancellationToken cancellationToken)
        {
            GitRemoteState current = await VerifyStateAsync(repository, expected, cancellationToken);
            bool useDefaultSshBatchMode = false;
            if (nonInteractive == true)
            {
                if (current.HasUpstream == false)
                {
                    throw new GitException("RemoteNoUpstreamHint", null, Array.Empty<object>());
                }
                if (current.UpstreamRemote != expected.UpstreamRemote)
                {
                    throw new GitException("RemoteRepositoryChanged", null, Array.Empty<object>());
                }
                if (current.UpstreamBranch != expected.UpstreamBranch)
                {
                    throw new GitException("RemoteRepositoryChanged", null, Array.Empty<object>());
                }
                if (current.UpstreamName != remoteName + "/" + current.UpstreamBranch)
                {
                    throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                }
                useDefaultSshBatchMode = await EnsureAutomaticFetchTransportAsync(repository, remoteName, cancellationToken);
            }
            ArrayQueue<string> targets = [];
            if (fetchAll == true)
            {
                foreach (string remote in current.Remotes) { targets.Add(remote); }
            }
            else
            {
                string target = ResolveRemote(current, remoteName);
                targets.Add(target);
            }
            if (targets.Count == 0)
            {
                throw new GitException("RemoteNoRemotesConfigured", null, Array.Empty<object>());
            }

            Dictionary<string, string> before = await ReadReferencesAsync(repository, cancellationToken);
            ArrayQueue<string> succeeded = [];
            ArrayQueue<GitFetchFailure> failed = [];
            foreach (string target in targets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string[] arguments = new string[] { "fetch", target };
                if (prune == true)
                {
                    arguments = new string[] { "fetch", "--prune", target };
                }
                GitCommandResult result;
                if (nonInteractive == true)
                {
                    arguments = new string[] { "fetch", "--no-prune", "--no-prune-tags", "--no-tags", "--recurse-submodules=no", "--refmap=", target,
                        $"+refs/heads/{current.UpstreamBranch}:refs/remotes/{target}/{current.UpstreamBranch}" };
                    result = await _runner.RunNonInteractiveAsync(repository.RootPath, arguments, cancellationToken, useDefaultSshBatchMode);
                }
                else
                {
                    result = await _runner.RunAsync(repository.RootPath, arguments, true, cancellationToken);
                }
                if (result.ExitCode == 0)
                {
                    succeeded.Add(target);
                }
                else
                {
                    string error = await SanitizeErrorAsync(repository, target, result, cancellationToken);
                    failed.Add(new GitFetchFailure(target, error, result.ExitCode));
                }
            }

            Dictionary<string, string> after;
            try
            {
                after = await ReadReferencesAsync(repository, cancellationToken);
            }
            catch (Exception exception)
            {
                return new GitFetchResult(Array.Empty<string>(), Array.Empty<string>(), succeeded.ToArray(), failed.ToArray()) { ReferenceError = exception };
            }
            ArrayQueue<string> updated = [];
            ArrayQueue<string> removed = [];
            foreach (KeyValuePair<string, string> reference in after)
            {
                if (before.TryGetValue(reference.Key, out string oldHash) == false || oldHash != reference.Value)
                {
                    updated.Add(reference.Key);
                }
            }
            foreach (string name in before.Keys)
            {
                if (after.ContainsKey(name) == false)
                {
                    removed.Add(name);
                }
            }
            return new GitFetchResult(updated.ToArray(), removed.ToArray(), succeeded.ToArray(), failed.ToArray());
        }

        private async Task<bool> EnsureAutomaticFetchTransportAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken)
        {
            GitCommandResult remote = await _runner.RunAsync(repository.RootPath, new string[] { "remote", "get-url", remoteName }, false, cancellationToken);
            string address = remote.Output.Trim();
            bool ssh = false;
            if (Uri.TryCreate(address, UriKind.Absolute, out Uri uri) == true)
            {
                if (uri.Scheme == "http" || uri.Scheme == "https" || uri.IsFile == true)
                {
                    return false;
                }
                ssh = uri.Scheme == "ssh";
            }
            if (address.Contains("::", StringComparison.Ordinal) == true)
            {
                throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
            }
            if (address.Contains("://", StringComparison.Ordinal) == false)
            {
                if (Path.IsPathFullyQualified(address) == true)
                {
                    if (Directory.Exists(address) == true)
                    {
                        return false;
                    }
                }
                int separator = address.IndexOf(':');
                if (separator > 1)
                {
                    if (address[..separator].Contains('/') == false)
                    {
                        if (address[..separator].Contains('\\') == false)
                        {
                            ssh = true;
                        }
                    }
                }
            }
            if (ssh == false)
            {
                if (address.Contains(':') == false)
                {
                    if (Directory.Exists(Path.GetFullPath(address, repository.RootPath)) == true)
                    {
                        return false;
                    }
                }
                throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
            }
            // Do not replace a user's SSH executable/command or host-key policy for automatic checking.
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GIT_SSH")) == false)
            {
                throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
            }
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GIT_SSH_COMMAND")) == false)
            {
                throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
            }
            string variant = Environment.GetEnvironmentVariable("GIT_SSH_VARIANT");
            if (string.IsNullOrWhiteSpace(variant) == false)
            {
                if (variant != "ssh")
                {
                    throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                }
            }
            GitCommandResult command = await _runner.RunAsync(repository.RootPath, new string[] { "config", "--get", "core.sshCommand" }, true, cancellationToken);
            if (command.ExitCode != 0)
            {
                if (command.ExitCode != 1)
                {
                    throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                }
            }
            if (string.IsNullOrWhiteSpace(command.Output) == false)
            {
                throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
            }
            GitCommandResult configuredVariant = await _runner.RunAsync(repository.RootPath, new string[] { "config", "--get", "ssh.variant" }, true, cancellationToken);
            if (configuredVariant.ExitCode != 0)
            {
                if (configuredVariant.ExitCode != 1)
                {
                    throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                }
            }
            if (string.IsNullOrWhiteSpace(configuredVariant.Output) == false)
            {
                if (configuredVariant.Output.Trim() != "ssh")
                {
                    throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                }
            }
            return true;
        }
        public async Task PullAsync(GitRepository repository, GitRemoteState expected, string remoteName, string branchName, GitPullStrategy strategy, CancellationToken cancellationToken = default)
        {
            await PullWithProgressAsync(repository, expected, remoteName, branchName, strategy, null, cancellationToken);
        }

        public async Task<GitPullResult> PullWithProgressAsync(GitRepository repository, GitRemoteState expected, string remoteName, string branchName, GitPullStrategy strategy, IProgress<GitPullProgress> progress, CancellationToken cancellationToken = default, bool includeSubmodules = false, string operationName = null)
        {
            GitRemoteState current = await VerifyStateAsync(repository, expected, cancellationToken);
            if (current.IsDetached == true)
            {
                throw new GitException("RemotePullDetachedHead", null, Array.Empty<object>());
            }
            if (Enum.IsDefined(strategy) == false)
            {
                throw new ArgumentOutOfRangeException(nameof(strategy));
            }
            // Git refuses to merge now, but a rebase with no changed file starts and drops the unfinished merge.
            if (await IsMergingAsync(repository, cancellationToken) == true)
            {
                throw new GitException("RemotePullMergeUnfinished", null, Array.Empty<object>());
            }

            string remote = ResolveRemote(current, remoteName);
            string branch = ResolveBranch(current, remote, branchName);
            await VerifyBranchNameAsync(repository, branch, cancellationToken);
            Dictionary<string, string> previousLinks = null;
            Exception submodulePreparationError = null;
            if (includeSubmodules)
            {
                try
                {
                    previousLinks = await ReadPullGitlinksAsync(repository.RootPath, current.HeadHash, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    submodulePreparationError = GetSafePullSubmoduleError(exception);
                }
            }
            progress?.Report(new GitPullProgress(GitPullStage.Fetching, null));
            IProgress<string> transferProgress = new Progress<string>(line =>
            {
                GitRemoteMessage transferStatus = ParseTransferProgress(line);
                if (transferStatus != null)
                {
                    progress?.Report(new GitPullProgress(GitPullStage.Fetching, transferStatus));
                }
            });
            GitCommandResult fetch = await _runner.RunWithProgressAsync(repository.RootPath, new string[] { "fetch", "--progress", "--no-recurse-submodules", remote, branch }, transferProgress, true, cancellationToken);
            if (fetch.ExitCode != 0)
            {
                throw await CreateCommandFailureAsync("RemotePullFetchFailed", repository, remote, branch, fetch, cancellationToken);
            }

            progress?.Report(new GitPullProgress(GitPullStage.Inspecting, null));
            GitCommandResult incoming = await _runner.RunAsync(repository.RootPath, _fetchHeadArguments, false, cancellationToken);
            string incomingHash = incoming.Output.Trim();
            string[] ownFiles = await _ownFileService.FindOverwrittenByPullAsync(repository, current.HeadHash, incomingHash, strategy, cancellationToken);
            if (ownFiles.Length > 0)
            {
                throw new GitException("RemotePullFileExists", null, GitOwnFileService.FormatFiles(ownFiles));
            }
            await VerifyStateAsync(repository, current, cancellationToken);
            // Another program can start a merge while the fetch runs.
            if (await IsMergingAsync(repository, cancellationToken) == true)
            {
                throw new GitException("RemotePullMergeUnfinished", null, Array.Empty<object>());
            }

            string[] arguments = new string[] { "-c", "submodule.recurse=false", "merge", "--ff-only", incomingHash };
            if (strategy == GitPullStrategy.Merge)
            {
                arguments = new string[] { "-c", "submodule.recurse=false", "merge", "--no-edit", incomingHash };
            }
            if (strategy == GitPullStrategy.Rebase)
            {
                arguments = new string[] { "-c", "submodule.recurse=false", "rebase", incomingHash };
            }
            progress?.Report(new GitPullProgress(GitPullStage.Applying, null));
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, arguments, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                if (IsTrackedLocalChangesOverwrite(result.Error))
                {
                    string details = await SanitizeErrorAsync(repository, remote, result, cancellationToken);
                    throw new GitRemoteOperationException("RemotePullLocalChangesWouldBeOverwritten", details, Array.Empty<object>());
                }
                if (strategy == GitPullStrategy.FastForwardOnly)
                {
                    if (result.Error.Contains("Not possible to fast-forward", StringComparison.OrdinalIgnoreCase))
                    {
                        string details = await SanitizeErrorAsync(repository, remote, result, cancellationToken);
                        throw new GitRemoteOperationException("RemotePullFastForwardUnavailable", details);
                    }
                }

                throw await CreateCommandFailureAsync("RemotePullApplyFailed", repository, remote, branch, result, cancellationToken);
            }

            if (includeSubmodules == false)
            {
                return new GitPullResult(Array.Empty<GitPullSubmoduleResult>());
            }
            if (submodulePreparationError != null)
            {
                return new GitPullResult(Array.Empty<GitPullSubmoduleResult>(), submoduleError: submodulePreparationError);
            }
            progress?.Report(new GitPullProgress(GitPullStage.UpdatingSubmodules, null));
            return await UpdatePullSubmodulesAsync(repository, current, previousLinks, operationName, cancellationToken);
        }

        private async Task<bool> IsMergingAsync(GitRepository repository, CancellationToken cancellationToken)
        {
            GitCommandResult path = await _runner.RunAsync(repository.RootPath, _mergeHeadPathArguments, false, cancellationToken);
            return File.Exists(Path.GetFullPath(path.Output.TrimEnd('\r', '\n'), repository.RootPath));
        }

        private async Task<GitPullResult> UpdatePullSubmodulesAsync(GitRepository repository, GitRemoteState beforePull, Dictionary<string, string> previousLinks, string operationName, CancellationToken cancellationToken)
        {
            List<GitPullSubmoduleResult> results = new();
            try
            {
                string parentHead = (await ReadPullSubmoduleCommandAsync(repository.RootPath, _verifyHeadArguments, cancellationToken)).Trim();
                await VerifyPullParentAsync(repository.RootPath, beforePull.BranchName, parentHead, cancellationToken);
                string modules = await ReadPullSubmoduleCommandAsync(repository.RootPath, ["ls-tree", "-z", parentHead, "--", ".gitmodules"], cancellationToken);
                if (modules.Length == 0)
                {
                    return new GitPullResult(results);
                }

                Dictionary<string, string> gitlinks = await ReadPullGitlinksAsync(repository.RootPath, parentHead, cancellationToken);
                GitCommandResult registered = await _runner.RunWithoutRemoteAccessAsync(repository.RootPath, ["config", "--no-includes", "--null", "--blob", parentHead + ":.gitmodules", "--get-regexp", "^submodule\\..*\\.path$"], cancellationToken);
                if (registered.ExitCode == 1)
                {
                    return new GitPullResult(results);
                }
                if (registered.ExitCode != 0)
                {
                    throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", registered);
                }

                HashSet<string> registeredPaths = new(StringComparer.Ordinal);
                foreach (string entry in registered.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                {
                    int separator = entry.IndexOf('\n');
                    if (separator < 0)
                    {
                        throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
                    }
                    if (registeredPaths.Add(entry[(separator + 1)..]) == false)
                    {
                        throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
                    }
                }

                string index = await ReadPullSubmoduleCommandAsync(repository.RootPath, ["ls-files", "--stage", "-z"], cancellationToken);
                HashSet<string> indexEntries = new(index.Split('\0', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
                foreach (string path in registeredPaths.Order(StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        if (gitlinks.TryGetValue(path, out string target) == false)
                        {
                            results.Add(SkipPullSubmodule(path, "RemotePullSubmoduleUncertain"));
                            continue;
                        }
                        if (indexEntries.Contains(GetStageZeroGitlinkEntry(path, target)) == false)
                        {
                            results.Add(SkipPullSubmodule(path, "RemotePullSubmoduleParentChanged"));
                            continue;
                        }
                        string childRoot = GetSafePullSubmodulePath(repository.RootPath, path);
                        GitOperationQueueState queueState = _operationQueue.GetState(childRoot);
                        if (queueState.IsRunning)
                        {
                            results.Add(SkipPullSubmodule(path, "RemotePullSubmoduleBusy"));
                            continue;
                        }
                        if (queueState.PendingCount > 0)
                        {
                            results.Add(SkipPullSubmodule(path, "RemotePullSubmoduleBusy"));
                            continue;
                        }
                        previousLinks.TryGetValue(path, out string previousTarget);
                        string childOperation = string.IsNullOrWhiteSpace(operationName) ? path : operationName + " · " + path;
                        GitPullSubmoduleResult result = await _operationQueue.EnqueueAsync(childRoot, childOperation, token => CheckoutPullSubmoduleAsync(repository, beforePull, parentHead, path, childRoot, previousTarget, target, token), cancellationToken);
                        results.Add(result);
                    }
                    catch (OperationCanceledException)
                    {
                        results.Add(new GitPullSubmoduleResult(path, GitPullSubmoduleOutcome.Canceled));
                        return new GitPullResult(results, submodulesCanceled: true);
                    }
                    catch (GitException exception) when (exception.ErrorCode == "RemotePullSubmoduleParentChanged")
                    {
                        return new GitPullResult(results, submoduleError: exception);
                    }
                    catch (GitException exception) when (exception.ErrorCode is "SubmoduleOpenUninitialized" or "SubmoduleOpenDirectoryUnavailable" or "SubmoduleOpenNotRegistered" or "RemotePullSubmoduleUncertain")
                    {
                        results.Add(new GitPullSubmoduleResult(path, GitPullSubmoduleOutcome.Skipped, exception));
                    }
                    catch (Exception exception)
                    {
                        results.Add(new GitPullSubmoduleResult(path, GitPullSubmoduleOutcome.Failed, GetSafePullSubmoduleError(exception)));
                    }
                }
                return new GitPullResult(results);
            }
            catch (OperationCanceledException)
            {
                return new GitPullResult(results, submodulesCanceled: true);
            }
            catch (Exception exception)
            {
                return new GitPullResult(results, submoduleError: GetSafePullSubmoduleError(exception));
            }
        }

        private async Task<GitPullSubmoduleResult> CheckoutPullSubmoduleAsync(GitRepository repository, GitRemoteState beforePull, string parentHead, string path, string childRoot, string previousTarget, string target, CancellationToken cancellationToken)
        {
            await VerifyPullParentAsync(repository.RootPath, beforePull.BranchName, parentHead, cancellationToken);
            await VerifyPullGitlinkAsync(repository.RootPath, path, target, cancellationToken);
            string gitDirectory = await VerifyPullSubmoduleRootAsync(repository, path, childRoot, cancellationToken);
            string childHead = (await ReadPullSubmoduleCommandAsync(childRoot, _verifyHeadArguments, cancellationToken)).Trim();
            string childBranch = await ReadPullSubmoduleBranchAsync(childRoot, cancellationToken);
            if (await IsPullSubmoduleCleanAsync(childRoot, gitDirectory, cancellationToken) == false)
            {
                return SkipPullSubmodule(path, "RemotePullSubmoduleDirty");
            }
            if (childHead == target)
            {
                return new GitPullSubmoduleResult(path, GitPullSubmoduleOutcome.AlreadyCurrent);
            }

            GitCommandResult localTarget = await _runner.RunWithoutRemoteAccessAsync(childRoot, ["--no-replace-objects", "cat-file", "-t", target], cancellationToken);
            if (localTarget.ExitCode != 0)
            {
                GitCommandResult remotes = await _runner.RunAsync(childRoot, _remoteArguments, true, cancellationToken);
                if (remotes.ExitCode != 0)
                {
                    throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", remotes);
                }
                string[] remoteNames = remotes.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                string remote = remoteNames.Contains("origin", StringComparer.Ordinal) ? "origin" : remoteNames.Length == 1 ? remoteNames[0] : null;
                if (remote == null)
                {
                    return SkipPullSubmodule(path, "RemotePullSubmoduleCommitUnavailable");
                }
                await VerifyPullParentAsync(repository.RootPath, beforePull.BranchName, parentHead, cancellationToken);
                await VerifyPullGitlinkAsync(repository.RootPath, path, target, cancellationToken);
                if (await VerifyPullSubmoduleRootAsync(repository, path, childRoot, cancellationToken) != gitDirectory)
                {
                    return SkipPullSubmodule(path, "RemotePullSubmoduleUncertain");
                }

                // Fetch just this object. Do not advance remote refs or FETCH_HEAD, fetch tags, initialize or recurse.
                GitCommandResult fetch = await _runner.RunAsync(childRoot, ["fetch", "--no-recurse-submodules", "--no-tags", "--no-prune", "--no-prune-tags", "--no-write-fetch-head", "--no-auto-maintenance", "--refmap=", "--", remote, target], true, cancellationToken);
                if (fetch.ExitCode != 0)
                {
                    string details = await SanitizeErrorAsync(new GitRepository(childRoot, string.Empty, string.Empty), remote, fetch, cancellationToken);
                    // The server does not have this commit. It was not pushed, or this remote is not the one that it was pushed to.
                    if (fetch.Error.Contains("not our ref " + target, StringComparison.Ordinal))
                    {
                        throw new GitRemoteOperationException("RemotePullSubmoduleNotOnRemote", details, target.Substring(0, 8), remote);
                    }
                    throw new GitRemoteOperationException("RemotePullSubmoduleFetchFailed", details, fetch.ExitCode);
                }
                localTarget = await _runner.RunWithoutRemoteAccessAsync(childRoot, ["--no-replace-objects", "cat-file", "-t", target], cancellationToken);
            }
            if (localTarget.ExitCode != 0)
            {
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", localTarget);
            }
            if (localTarget.Output.Trim() != "commit")
            {
                return SkipPullSubmodule(path, "RemotePullSubmoduleCommitUnavailable");
            }
            // The user may have chosen another commit than the parent recorded. Move away from it only if the target contains it.
            if (childHead != previousTarget)
            {
                GitCommandResult ancestor = await _runner.RunWithoutRemoteAccessAsync(childRoot, ["--no-replace-objects", "merge-base", "--is-ancestor", childHead, target], cancellationToken);
                if (ancestor.ExitCode == 1)
                {
                    return SkipPullSubmodule(path, "RemotePullSubmoduleNotContained", childHead.Substring(0, 8), target.Substring(0, 8));
                }
                if (ancestor.ExitCode != 0)
                {
                    throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", ancestor);
                }
            }

            await VerifyPullParentAsync(repository.RootPath, beforePull.BranchName, parentHead, cancellationToken);
            await VerifyPullGitlinkAsync(repository.RootPath, path, target, cancellationToken);
            if (await VerifyPullSubmoduleRootAsync(repository, path, childRoot, cancellationToken) != gitDirectory)
            {
                return SkipPullSubmodule(path, "RemotePullSubmoduleUncertain");
            }
            if (await IsPullSubmoduleCleanAsync(childRoot, gitDirectory, cancellationToken) == false)
            {
                return SkipPullSubmodule(path, "RemotePullSubmoduleDirty");
            }
            if (await ReadPullSubmoduleBranchAsync(childRoot, cancellationToken) != childBranch)
            {
                return SkipPullSubmodule(path, "RemotePullSubmoduleUncertain");
            }
            string latestChildHead = (await ReadPullSubmoduleCommandAsync(childRoot, _verifyHeadArguments, cancellationToken)).Trim();
            if (latestChildHead != childHead)
            {
                return SkipPullSubmodule(path, "RemotePullSubmoduleUncertain");
            }
            await VerifyPullParentAsync(repository.RootPath, beforePull.BranchName, parentHead, cancellationToken);
            await VerifyPullGitlinkAsync(repository.RootPath, path, target, cancellationToken);
            if (HasPullOperationMarker(gitDirectory))
            {
                return SkipPullSubmodule(path, "RemotePullSubmoduleDirty");
            }
            cancellationToken.ThrowIfCancellationRequested();

            GitCommandResult checkout = await _runner.RunWithoutRemoteAccessAsync(childRoot, ["--no-replace-objects", "checkout", "--detach", "--no-recurse-submodules", "--no-overwrite-ignore", target, "--"], cancellationToken);
            if (checkout.ExitCode != 0)
            {
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleCheckoutFailed", checkout);
            }
            return new GitPullSubmoduleResult(path, GitPullSubmoduleOutcome.Updated);
        }

        private async Task VerifyPullParentAsync(string parentRoot, string branch, string head, CancellationToken cancellationToken)
        {
            string parentDirectory = await ReadPullGitDirectoryAsync(parentRoot, cancellationToken);
            string conflicts = await ReadPullSubmoduleCommandAsync(parentRoot, ["ls-files", "--unmerged", "-z"], cancellationToken);
            if (conflicts.Length > 0)
            {
                throw new GitException("RemotePullSubmoduleParentChanged", null, Array.Empty<object>());
            }
            if (HasPullOperationMarker(parentDirectory))
            {
                throw new GitException("RemotePullSubmoduleParentChanged", null, Array.Empty<object>());
            }
            string latestBranch = (await ReadPullSubmoduleCommandAsync(parentRoot, _currentBranchArguments, cancellationToken)).Trim();
            if (latestBranch != branch)
            {
                throw new GitException("RemotePullSubmoduleParentChanged", null, Array.Empty<object>());
            }
            string latestHead = (await ReadPullSubmoduleCommandAsync(parentRoot, _verifyHeadArguments, cancellationToken)).Trim();
            if (latestHead != head)
            {
                throw new GitException("RemotePullSubmoduleParentChanged", null, Array.Empty<object>());
            }
        }

        private async Task VerifyPullGitlinkAsync(string parentRoot, string path, string target, CancellationToken cancellationToken)
        {
            string link = await ReadPullSubmoduleCommandAsync(parentRoot, ["ls-files", "--stage", "-z", "--", ":(literal)" + path], cancellationToken);
            if (link != GetStageZeroGitlinkEntry(path, target) + "\0")
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
        }

        private static string GetStageZeroGitlinkEntry(string path, string target)
        {
            return "160000 " + target + " 0\t" + path;
        }

        private async Task<Dictionary<string, string>> ReadPullGitlinksAsync(string root, string commit, CancellationToken cancellationToken)
        {
            string entries = await ReadPullSubmoduleCommandAsync(root, ["ls-tree", "-r", "-z", commit], cancellationToken);
            Dictionary<string, string> links = new(StringComparer.Ordinal);
            foreach (string entry in entries.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                const string prefix = "160000 commit ";
                if (entry.StartsWith(prefix, StringComparison.Ordinal) == false)
                {
                    continue;
                }
                int separator = entry.IndexOf('\t');
                if (separator <= prefix.Length)
                {
                    throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
                }
                string relativePath = entry[(separator + 1)..];

                string objectId = entry[prefix.Length..separator];
                if (Regex.IsMatch(objectId, @"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z") == false)
                {
                    throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
                }
                links.Add(relativePath, objectId);
            }
            return links;
        }

        private static string GetSafePullSubmodulePath(string parentRoot, string path)
        {
            if (Path.IsPathRooted(path))
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            if (path.IndexOfAny(['\\', '\r', '\n', '\uFFFD']) >= 0)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            string childRoot = parentRoot;
            foreach (string part in path.Split('/'))
            {
                if (part is "" or "." or "..")
                {
                    throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                }
                if (string.Equals(part, ".git", StringComparison.OrdinalIgnoreCase))
                {
                    throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                }
                if (OperatingSystem.IsWindows())
                {
                    if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    {
                        throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                    }
                    if (part.TrimEnd(' ', '.') != part)
                    {
                        throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                    }
                    if (part.Contains('~'))
                    {
                        throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                    }
                }
                childRoot = Path.GetFullPath(Path.Combine(childRoot, part));
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(childRoot);
                }
                catch (FileNotFoundException)
                {
                    throw new GitException("SubmoduleOpenDirectoryUnavailable", null, path);
                }
                catch (DirectoryNotFoundException)
                {
                    throw new GitException("SubmoduleOpenDirectoryUnavailable", null, path);
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                }
                if ((attributes & FileAttributes.Directory) == 0)
                {
                    throw new GitException("SubmoduleOpenDirectoryUnavailable", null, path);
                }
            }
            string canonical = Path.GetRelativePath(parentRoot, childRoot);
            if (OperatingSystem.IsWindows())
            {
                canonical = canonical.Replace('\\', '/');
            }
            if (canonical != path)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            return childRoot;
        }

        private async Task<string> VerifyPullSubmoduleRootAsync(GitRepository repository, string path, string childRoot, CancellationToken cancellationToken)
        {
            if (GetSafePullSubmodulePath(repository.RootPath, path) != childRoot)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            string opened = await _referenceService.GetSubmoduleRepositoryPathAsync(repository, path, cancellationToken);
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(childRoot, opened, comparison) == false)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            string superproject = (await ReadPullSubmoduleCommandAsync(childRoot, ["rev-parse", "--show-superproject-working-tree"], cancellationToken)).TrimEnd('\r', '\n');
            if (string.IsNullOrWhiteSpace(superproject))
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            if (Path.IsPathFullyQualified(superproject) == false)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            string expectedSuperprojectRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repository.RootPath));
            string actualSuperprojectRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(superproject));
            if (string.Equals(expectedSuperprojectRoot, actualSuperprojectRoot, comparison) == false)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            string marker = Path.Combine(childRoot, ".git");
            if ((File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            string gitDirectory = await ReadPullGitDirectoryAsync(childRoot, cancellationToken);
            string commonDirectory = (await ReadPullSubmoduleCommandAsync(childRoot, ["rev-parse", "--path-format=absolute", "--git-common-dir"], cancellationToken)).TrimEnd('\r', '\n');
            if (Path.IsPathFullyQualified(commonDirectory) == false)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            if (string.Equals(gitDirectory, Path.TrimEndingDirectorySeparator(Path.GetFullPath(commonDirectory)), comparison) == false)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }

            // A normal submodule has its own .git directory or a gitfile into the parent's modules directory.
            if (string.Equals(gitDirectory, marker, comparison) == false)
            {
                string parentModules = (await ReadPullSubmoduleCommandAsync(repository.RootPath, ["rev-parse", "--path-format=absolute", "--git-path", "modules"], cancellationToken)).TrimEnd('\r', '\n');
                if (Path.IsPathFullyQualified(parentModules) == false)
                {
                    throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                }
                string modulesPrefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parentModules)) + Path.DirectorySeparatorChar;
                if (gitDirectory.StartsWith(modulesPrefix, comparison) == false)
                {
                    throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
                }
            }
            GitCommandResult promisorSettings = await _runner.RunWithoutRemoteAccessAsync(childRoot, ["config", "--includes", "--name-only", "--get-regexp", @"^(extensions\.partialclone|remote\..*\.(promisor|partialclonefilter))$"], cancellationToken);
            if (promisorSettings.ExitCode == 0)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            if (promisorSettings.ExitCode != 1)
            {
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", promisorSettings);
            }
            if (string.IsNullOrWhiteSpace(promisorSettings.Error) == false)
            {
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", promisorSettings);
            }
            return gitDirectory;
        }

        private async Task<string> ReadPullGitDirectoryAsync(string root, CancellationToken cancellationToken)
        {
            string directory = (await ReadPullSubmoduleCommandAsync(root, ["rev-parse", "--absolute-git-dir"], cancellationToken)).TrimEnd('\r', '\n');
            if (Path.IsPathFullyQualified(directory) == false)
            {
                throw new GitException("RemotePullSubmoduleUncertain", null, Array.Empty<object>());
            }
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        }

        private static bool HasPullOperationMarker(string gitDirectory)
        {
            foreach (string marker in _operationMarkers)
            {
                try
                {
                    File.GetAttributes(Path.Combine(gitDirectory, marker));
                    return true;
                }
                catch (FileNotFoundException)
                {
                }
            }
            return false;
        }

        private async Task<bool> IsPullSubmoduleCleanAsync(string root, string gitDirectory, CancellationToken cancellationToken)
        {
            if (HasPullOperationMarker(gitDirectory))
            {
                return false;
            }
            string indexFlags = await ReadPullSubmoduleCommandAsync(root, ["ls-files", "-v", "-z"], cancellationToken);
            if (indexFlags.Split('\0', StringSplitOptions.RemoveEmptyEntries).Any(entry => entry.StartsWith("H ", StringComparison.Ordinal) == false))
            {
                return false;
            }
            string status = await ReadPullSubmoduleCommandAsync(root, ["--no-optional-locks", "-c", "core.fsmonitor=false", "status", "--porcelain=v1", "-z", "--untracked-files=all", "--ignore-submodules=none"], cancellationToken);
            return status.Length == 0;
        }

        private async Task<string> ReadPullSubmoduleBranchAsync(string root, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(root, ["symbolic-ref", "--quiet", "HEAD"], true, cancellationToken);
            if (result.ExitCode == 1)
            {
                return string.Empty;
            }
            if (result.ExitCode != 0)
            {
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", result);
            }
            return result.Output.Trim();
        }

        private async Task<string> ReadPullSubmoduleCommandAsync(string root, IEnumerable<string> arguments, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunWithoutRemoteAccessAsync(root, arguments, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", result);
            }
            return result.Output;
        }

        private static GitRemoteOperationException CreatePullSubmoduleCommandError(string key, GitCommandResult result)
        {
            return new GitRemoteOperationException(key, RedactRemoteDiagnostic(result.Error.Trim()), result.ExitCode);
        }

        private static Exception GetSafePullSubmoduleError(Exception exception)
        {
            if (exception is GitException gitException)
            {
                if (string.IsNullOrEmpty(gitException.ErrorCode) == false)
                {
                    if (gitException.ErrorCode != GitException.ProcessStartFailedCode)
                    {
                        return gitException;
                    }
                }
            }
            return new GitException("RemotePullSubmoduleUnexpected", exception, Array.Empty<object>());
        }

        private static GitPullSubmoduleResult SkipPullSubmodule(string path, string reason, params object[] arguments)
        {
            return new GitPullSubmoduleResult(path, GitPullSubmoduleOutcome.Skipped, new GitException(reason, null, arguments));
        }

        private static bool IsTrackedLocalChangesOverwrite(string diagnostic)
        {
            if (string.IsNullOrWhiteSpace(diagnostic))
            {
                return false;
            }
            if (diagnostic.Contains("Your local changes to the following files would be overwritten by merge", StringComparison.OrdinalIgnoreCase) == false)
            {
                return false;
            }
            return diagnostic.Contains("Please commit your changes or stash them before you merge.", StringComparison.OrdinalIgnoreCase);
        }

        private static GitRemoteMessage ParseTransferProgress(string line)
        {
            string value = line.Trim();
            if (value.StartsWith("remote: ", StringComparison.Ordinal) == true)
            {
                value = value.Substring(8);
            }
            Match match = Regex.Match(value, @"^(?<kind>Enumerating objects|Counting objects|Compressing objects|Receiving objects|Resolving deltas|Writing objects):\s*(?<value>\d{1,3}%\s*\(\d+/\d+\)|\d+)", RegexOptions.CultureInvariant);
            if (match.Success == false)
            {
                return null;
            }
            string kind = match.Groups["kind"].Value;
            string key = kind switch
            {
                "Enumerating objects" => "RemoteTransferEnumerating",
                "Counting objects" => "RemoteTransferCounting",
                "Compressing objects" => "RemoteTransferCompressing",
                "Receiving objects" => "RemoteTransferReceiving",
                "Resolving deltas" => "RemoteTransferResolving",
                "Writing objects" => "RemoteTransferWriting",
                _ => string.Empty
            };
            if (key.Length == 0)
            {
                return null;
            }
            return new GitRemoteMessage(key, match.Groups["value"].Value);
        }

        // Read this when the user asks for the push. The push stops when it would go to another place later.
        public async Task<GitPushTarget> GetPushTargetAsync(GitRepository repository, string remoteName, string branchName, bool includeSubmodules, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            if (includeSubmodules == false)
            {
                return new GitPushTarget(remoteName, branchName, await GetPushAddressesAsync(repository, remoteName, cancellationToken), null);
            }
            Task<string> addressRead = GetPushAddressesAsync(repository, remoteName, cancellationToken);
            Task<IReadOnlyDictionary<string, GitSubmodulePushSettings>> submoduleRead = ReadAllSubmodulePushSettingsAsync(repository.RootPath, cancellationToken);
            await Task.WhenAll(addressRead, submoduleRead);
            return new GitPushTarget(remoteName, branchName, await addressRead, await submoduleRead);
        }

        // The addresses that a push to this remote uses, one on each line, after the address rules of the Git settings.
        private async Task<string> GetPushAddressesAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "remote", "get-url", "--push", "--all", "--", remoteName }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("ReferenceRemoteUrlUnreadable", null, remoteName, result.Error.Trim());
            }
            return result.Output;
        }

        // shownState is the state on the screen, or null. Returns null when the current branch has no upstream.
        public async Task<GitPushTarget> GetUpstreamPushTargetAsync(GitRepository repository, GitRemoteState shownState, bool includeSubmodules, CancellationToken cancellationToken = default)
        {
            // Earlier work that still runs, such as a rebase, can detach the branch, but the shown state is from before it.
            GitRemoteState state = shownState;
            if (state == null || state.HasUpstream == false)
            {
                state = await GetStateAsync(repository, cancellationToken);
            }
            if (state.HasUpstream == false)
            {
                return null;
            }
            return await GetPushTargetAsync(repository, state.UpstreamRemote, state.UpstreamBranch, includeSubmodules, cancellationToken);
        }

        // Lists the unsent files because of which the server would stop this push.
        public async Task<IReadOnlyList<GitLargeFileCandidate>> FindRejectedPushFilesAsync(GitRepository repository, GitRemoteState state, GitPushTarget target, CancellationToken cancellationToken = default)
        {
            // The push itself stops in these two states and tells why.
            if (state.IsDetached == true)
            {
                return [];
            }
            if (state.HeadHash.Length == 0)
            {
                return [];
            }
            return await _lfsService.FindRejectedFilesAsync(repository.RootPath, state.HeadHash, ResolveRemote(state, target.RemoteName), target.PushAddresses, cancellationToken);
        }

        // Puts these files into Git LFS and returns the state with the new commits.
        public async Task<GitRemoteState> ConvertRejectedPushFilesAsync(GitRepository repository, GitRemoteState expected, GitPushTarget target, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken = default)
        {
            // The question about the files can stay open for a long time.
            GitRemoteState current = await VerifyStateAsync(repository, expected, cancellationToken);
            string remote = ResolveRemote(current, target.RemoteName);
            await VerifyPushAddressesAsync(repository, remote, target, cancellationToken);
            string convertedHash = await _lfsService.ConvertUnsentFilesAsync(repository.RootPath, current.BranchName, current.HeadHash, remote, files, cancellationToken);

            // Another program can commit or switch the branch in the meantime. Nobody confirmed those commits for this push.
            GitRemoteState converted = await GetStateAsync(repository, cancellationToken);
            bool isSameBranch = converted.BranchName == current.BranchName && converted.UpstreamName == current.UpstreamName;
            if (isSameBranch == false)
            {
                throw new GitException("LfsConvertBranchChanged", null, Array.Empty<object>());
            }
            if (converted.HeadHash != convertedHash)
            {
                throw new GitException("LfsConvertBranchChanged", null, Array.Empty<object>());
            }
            return converted;
        }

        // submodulePush is needed when the target was read with the submodules.
        public async Task<GitPushResult> PushAsync(GitRepository repository, GitRemoteState expected, GitPushTarget target, bool firstPushConfirmed, GitSubmodulePush submodulePush = null, string expectedCommitHash = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(target);
            GitRemoteState current = await VerifyStateAsync(repository, expected, cancellationToken);
            if (current.IsDetached == true)
            {
                throw new GitException("RemotePushDetachedHead", null, Array.Empty<object>());
            }
            if (current.HeadHash.Length == 0)
            {
                throw new GitException("RemotePushNoCommit", null, Array.Empty<object>());
            }
            if (expectedCommitHash != null)
            {
                if (current.HeadHash != expectedCommitHash)
                {
                    throw new GitException("PushAfterCommitHeadChanged", null, Array.Empty<object>());
                }
            }

            bool firstPush = current.HasUpstream == false;
            string remote = ResolveRemote(current, target.RemoteName);
            string branch = ResolveBranch(current, remote, target.BranchName);
            bool destinationChanged = firstPush == true || remote != current.UpstreamRemote || branch != current.UpstreamBranch;
            if (destinationChanged == false && current.Ahead == 0)
            {
                return new GitPushResult();
            }

            await VerifyBranchNameAsync(repository, branch, cancellationToken);
            if (destinationChanged == true && firstPushConfirmed == false)
            {
                throw new GitException("RemotePushTargetConfirmationRequired", null, remote, branch);
            }

            IReadOnlyList<GitUnsentSubmodule> unsentSubmodules = [];
            if (target.SubmoduleSettings == null)
            {
                // After the push, Git no longer tells which commits were new for the remote.
                unsentSubmodules = await FindUnsentSubmodulesAsync(repository.RootPath, remote, current.HeadHash, cancellationToken);
            }
            else
            {
                IReadOnlyList<GitSubmoduleCommit> submodules = await ReadSubmoduleCommitsAsync(repository.RootPath, current.HeadHash, cancellationToken);
                if (submodules.Count > 0)
                {
                    await PushSubmodulesAsync(repository, remote, current.HeadHash, target, submodules, submodulePush, cancellationToken);
                    // Checking and sending take time. A commit added meanwhile can use submodule commits that were not checked.
                    await VerifyStateAsync(repository, expected, cancellationToken);
                }
            }

            // Name the checked commit so a branch that moves before git reads it cannot send anything newer.
            string refspec = $"{current.HeadHash}:refs/heads/{branch}";
            // Tags have their own push, and the user chose whether submodules are sent. Git settings must not add either of them.
            string[] arguments = ["push", "--no-follow-tags", "--recurse-submodules=no", remote, refspec];
            // Earlier work can run before this push. This is the last step before it, so that the commits do not go to another server.
            await VerifyPushAddressesAsync(repository, remote, target, cancellationToken);
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, arguments, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw await CreateCommandFailureAsync("RemotePushFailed", repository, remote, branch, result, cancellationToken);
            }
            GitUnsentParentLink unsentParentLink = await FindUnsentParentLinkAsync(repository.RootPath, remote, current.HeadHash);
            Exception upstreamError = null;
            if (firstPush == true)
            {
                try
                {
                    await SetUpstreamAsync(repository.RootPath, current.BranchName, remote, branch);
                }
                catch (Exception exception)
                {
                    // The commits have arrived, so this is not a failed push. Without an upstream, the next push asks for the target again.
                    upstreamError = exception;
                }
            }
            return new GitPushResult(upstreamError, unsentParentLink, unsentSubmodules);
        }

        // Lists the submodule commits that others would miss after a push of their parent alone. The push does not wait for them or depend on them.
        private async Task<IReadOnlyList<GitUnsentSubmodule>> FindUnsentSubmodulesAsync(string root, string remote, string commit, CancellationToken cancellationToken)
        {
            ConcurrentBag<GitUnsentSubmodule> unsent = [];
            try
            {
                IReadOnlyList<GitSubmoduleCommit> submodules = await ReadSubmoduleCommitsAsync(root, commit, cancellationToken);
                ParallelOptions options = new() { MaxDegreeOfParallelism = _submoduleReaderCount, CancellationToken = cancellationToken };
                await Parallel.ForEachAsync(submodules, options, async (submodule, token) =>
                {
                    string[] sharedRemotes = await FindSharedRemotesAsync(root, commit, submodule, token);
                    if (await IsUnsentAsync(submodule, sharedRemotes, null, token) == false)
                    {
                        return;
                    }
                    string changed = await ReadPullSubmoduleCommandAsync(root, ["--literal-pathspecs", "rev-list", "--max-count=1", commit, "--not", "--remotes=" + remote, "--", submodule.Path], token);
                    bool isNew = changed.Length > 0;
                    if (isNew == false && await WasOnBranchAsync(submodule, token) == false)
                    {
                        return;
                    }
                    unsent.Add(new GitUnsentSubmodule(submodule.Path, submodule.CommitHash, sharedRemotes.FirstOrDefault(), isNew));
                });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A submodule that cannot be read must not stop a push that leaves it out.
            }
            return unsent.OrderBy(submodule => submodule.Path, StringComparer.Ordinal).ToArray();
        }

        // Tells whether the commit of the submodule is on none of these remotes. Without names, all remotes count.
        private async Task<bool> IsUnsentAsync(GitSubmoduleCommit submodule, string[] remotes, string sentCommit, CancellationToken cancellationToken)
        {
            List<string> arguments = ["rev-list", "--max-count=1", submodule.CommitHash, "--not"];
            if (remotes.Length == 0)
            {
                arguments.Add("--remotes");
            }
            arguments.AddRange(remotes.Select(remote => "--remotes=" + remote));
            if (sentCommit != null)
            {
                // A clone of one branch does not follow the other branches of the remote.
                arguments.Add(sentCommit);
            }
            GitCommandResult missing = await _runner.RunWithoutRemoteAccessAsync(submodule.RootPath, arguments, cancellationToken);
            if (missing.ExitCode != 0)
            {
                // The commit was never here, so the person who recorded it is the one who can send it.
                return false;
            }
            if (missing.Output.Length == 0)
            {
                return false;
            }

            IReadOnlyList<string> branches = await ReadBranchesWithCommitAsync(submodule, cancellationToken);
            if (branches.Count > 0)
            {
                return true;
            }
            // A release can be a tag on a commit that no branch has.
            return await IsMissingFromAsync(submodule, "--tags", cancellationToken);
        }

        // Tells whether a local branch has or had the commit. A pull of the parent brings a commit that somebody else sent, and the
        // submodule does not learn which remote branch it is on. So a commit that was never on a branch here does not count as unsent.
        private async Task<bool> WasOnBranchAsync(GitSubmoduleCommit submodule, CancellationToken cancellationToken)
        {
            string earlierCommits = await ReadPullSubmoduleCommandAsync(submodule.RootPath, _branchHistoryArguments, cancellationToken);
            string excluded = string.Concat(earlierCommits.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(hash => "^" + hash + "\n"));
            GitCommandResult others = await _runner.RunWithInputAsync(submodule.RootPath, ["rev-list", "--stdin", "--max-count=1", submodule.CommitHash, "--not", "--branches"], excluded, cancellationToken);
            return others.Output.Length == 0;
        }

        // Returns the remotes of the submodule with the address in the .gitmodules file of its parent, because others get the submodule from there.
        // Empty when there is no choice between remotes or none of them has that address.
        private async Task<string[]> FindSharedRemotesAsync(string parentRoot, string parentCommit, GitSubmoduleCommit submodule, CancellationToken cancellationToken)
        {
            Dictionary<string, string> addresses = new(StringComparer.Ordinal);
            string remotes = await ReadPullSubmoduleCommandAsync(submodule.RootPath, _remoteAddressArguments, cancellationToken);
            foreach (string row in remotes.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                int nameEnd = row.IndexOf('\t');
                int addressEnd = row.LastIndexOf(" (fetch)", StringComparison.Ordinal);
                if (addressEnd > nameEnd)
                {
                    addresses[row[..nameEnd]] = SimplifyAddress(row[(nameEnd + 1)..addressEnd]);
                }
            }
            if (addresses.Count < 2)
            {
                return [];
            }

            Dictionary<string, string> recorded = await ReadRecordedSubmodulePathsAsync(parentRoot, parentCommit, cancellationToken);
            string name = recorded.FirstOrDefault(entry => entry.Value == submodule.Path).Key;
            GitCommandResult url = await _runner.RunWithoutRemoteAccessAsync(parentRoot, ["config", "--blob", parentCommit + ":.gitmodules", "--get", $"submodule.{name}.url"], cancellationToken);
            if (url.ExitCode != 0)
            {
                return [];
            }
            string recordedAddress = url.Output.Trim();
            bool isRelative = recordedAddress.StartsWith("./", StringComparison.Ordinal) == true || recordedAddress.StartsWith("../", StringComparison.Ordinal) == true;
            List<string> arguments = ["ls-remote", "--get-url"];
            if (isRelative == false)
            {
                arguments.AddRange(["--", recordedAddress]);
            }
            // Git settings can replace a part of an address. This gives the one that is used, and without an address the one of the parent.
            GitCommandResult used = await _runner.RunWithoutRemoteAccessAsync(parentRoot, arguments, cancellationToken);
            if (used.ExitCode != 0)
            {
                return [];
            }

            string sharedAddress = SimplifyAddress(used.Output);
            if (isRelative == true)
            {
                foreach (string part in recordedAddress.Split('/'))
                {
                    if (part == "..")
                    {
                        sharedAddress = sharedAddress[..Math.Max(0, sharedAddress.LastIndexOf('/'))];
                    }
                    else if (part != ".")
                    {
                        sharedAddress += "/" + part;
                    }
                }
                sharedAddress = SimplifyAddress(sharedAddress);
            }
            return addresses.Keys.Where(remote => addresses[remote] == sharedAddress).ToArray();
        }

        // Leaves the host and the path, so that the HTTPS and SSH addresses of one repository are equal.
        private static string SimplifyAddress(string address)
        {
            string simplified = Regex.Replace(address.Trim().Replace('\\', '/'), "^(?:[a-z][a-z0-9+.-]*://)?/*(?:[^@/]*@)?", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            simplified = Regex.Replace(simplified, @"^([^/:]+)(?::\d+)?[:/]+", "$1/").TrimEnd('/');
            if (simplified.EndsWith(".git", StringComparison.OrdinalIgnoreCase) == true)
            {
                simplified = simplified[..^".git".Length].TrimEnd('/');
            }
            return simplified.ToLowerInvariant();
        }

        // A server can refuse a submodule commit after its parent was sent. When Git LFS then replaces that commit, the parent still names the old one.
        // Returns null when this is not a submodule or others can get the commit that its parent uses.
        private async Task<GitUnsentParentLink> FindUnsentParentLinkAsync(string root, string remote, string sentCommit)
        {
            try
            {
                string parentRoot = (await ReadPullSubmoduleCommandAsync(root, ["rev-parse", "--show-superproject-working-tree"], CancellationToken.None)).TrimEnd('\r', '\n');
                if (parentRoot.Length == 0)
                {
                    return null;
                }
                string path = Path.GetRelativePath(parentRoot, root).Replace(Path.DirectorySeparatorChar, '/');
                string recordedCommit = (await ReadPullSubmoduleCommandAsync(parentRoot, ["rev-parse", "--verify", "HEAD:" + path], CancellationToken.None)).Trim();
                GitSubmoduleCommit submodule = new(path, recordedCommit, root);
                string[] sharedRemotes = await FindSharedRemotesAsync(parentRoot, "HEAD", submodule, CancellationToken.None);
                string missingRemote = null;
                if (sharedRemotes.Length > 0 && sharedRemotes.Contains(remote) == false)
                {
                    missingRemote = sharedRemotes[0];
                    sentCommit = null;
                }
                if (await IsUnsentAsync(submodule, sharedRemotes, sentCommit, CancellationToken.None) == false)
                {
                    return null;
                }
                if (await WasOnBranchAsync(submodule, CancellationToken.None) == false)
                {
                    return null;
                }
                return new GitUnsentParentLink(parentRoot, recordedCommit, missingRemote);
            }
            catch (Exception)
            {
                // The commits have arrived. A parent that cannot be read, or that has no commit with this submodule yet, does not change that.
                return null;
            }
        }

        // Git links the upstream with a push only when the push names the branch and not a commit.
        private async Task SetUpstreamAsync(string root, string localBranch, string remote, string branch)
        {
            GitCommandResult result = await _runner.RunAsync(root, ["branch", "--quiet", $"--set-upstream-to=refs/remotes/{remote}/{branch}", localBranch], true, CancellationToken.None);
            if (result.ExitCode == 0)
            {
                return;
            }
            // A clone of one branch does not follow the other branches of the remote, so there is nothing to name above.
            await _runner.RunAsync(root, ["config", $"branch.{localBranch}.remote", remote], false, CancellationToken.None);
            await _runner.RunAsync(root, ["config", $"branch.{localBranch}.merge", $"refs/heads/{branch}"], false, CancellationToken.None);
        }

        private async Task VerifyPushAddressesAsync(GitRepository repository, string remote, GitPushTarget target, CancellationToken cancellationToken)
        {
            string pushAddresses = await GetPushAddressesAsync(repository, remote, cancellationToken);
            if (pushAddresses != target.PushAddresses)
            {
                throw new GitException("TagPushUrlChanged", null, remote);
            }
        }

        // Sends the submodule commits that this commit uses and that are not on their remote yet, so that others can open the commit.
        private async Task PushSubmodulesAsync(GitRepository repository, string remote, string commit, GitPushTarget target, IReadOnlyList<GitSubmoduleCommit> submodules, GitSubmodulePush submodulePush, CancellationToken cancellationToken)
        {
            List<GitSubmoduleCommit> unsent = [];
            await AddUnsentSubmodulesAsync(repository.RootPath, remote, commit, submodules, string.Empty, target.SubmoduleSettings, unsent, cancellationToken);
            if (unsent.Count == 0)
            {
                return;
            }

            // A submodule that was sent cannot be taken back, so everything that can stop this push is checked before the first one.
            await VerifyPushAddressesAsync(repository, remote, target, cancellationToken);
            foreach (GitSubmoduleCommit submodule in unsent)
            {
                submodulePush.ReportSending(submodule.Path);
                await _operationQueue.EnqueueAsync(submodule.RootPath, submodulePush.OperationName + " · " + submodule.Path, token => PushSubmoduleAsync(submodule, target.SubmoduleSettings, token), cancellationToken);
                submodulePush.AddSent(submodule.Path);
            }
            submodulePush.ReportAllSent();
        }

        // Adds the submodules of a submodule before it. The added paths start at the repository that is pushed.
        private async Task AddUnsentSubmodulesAsync(string root, string remote, string commit, IReadOnlyList<GitSubmoduleCommit> submodules, string parentPath, IReadOnlyDictionary<string, GitSubmodulePushSettings> requestedSettings, List<GitSubmoduleCommit> unsent, CancellationToken cancellationToken)
        {
            foreach (GitSubmoduleCommit submodule in submodules)
            {
                GitSubmodulePushSettings requested = requestedSettings.GetValueOrDefault(submodule.RootPath);
                if (await NeedsSubmodulePushAsync(root, remote, commit, submodule, requested, cancellationToken) == false)
                {
                    continue;
                }

                GitSubmoduleCommit found = new(parentPath + submodule.Path, submodule.CommitHash, submodule.RootPath);
                string[] destination = await GetSubmoduleDestinationAsync(found, requested, cancellationToken);
                IReadOnlyList<GitSubmoduleCommit> children = await ReadSubmoduleCommitsAsync(found.RootPath, found.CommitHash, cancellationToken);
                await AddUnsentSubmodulesAsync(found.RootPath, destination[0], found.CommitHash, children, found.Path + "/", requestedSettings, unsent, cancellationToken);
                IReadOnlyList<GitLargeFileCandidate> rejectedFiles = await _lfsService.FindRejectedFilesAsync(found.RootPath, found.CommitHash, destination[0], requested.PushAddresses.GetValueOrDefault(destination[0], string.Empty), cancellationToken);
                if (rejectedFiles.Count > 0)
                {
                    // Other commits for these files would also need another commit of the parent, so the user does it in the submodule.
                    throw new GitException("RemotePushSubmoduleLargeFiles", null, found.Path, string.Join(", ", rejectedFiles.Select(file => file.Path)));
                }
                unsent.Add(found);
            }
        }

        // Tells whether others would miss the commit of the submodule when only its parent is sent.
        private async Task<bool> NeedsSubmodulePushAsync(string parentRoot, string parentRemote, string parentCommit, GitSubmoduleCommit submodule, GitSubmodulePushSettings requested, CancellationToken cancellationToken)
        {
            GitCommandResult anywhere = await _runner.RunWithoutRemoteAccessAsync(submodule.RootPath, ["rev-list", "--max-count=1", submodule.CommitHash, "--not", "--remotes"], cancellationToken);
            if (anywhere.ExitCode != 0)
            {
                GitCommandResult found = await _runner.RunWithoutRemoteAccessAsync(submodule.RootPath, ["cat-file", "-e", submodule.CommitHash + "^{commit}"], cancellationToken);
                if (found.ExitCode != 0)
                {
                    // The commit was never here, so the person who recorded it is the one who can send it.
                    return false;
                }
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", anywhere);
            }

            bool onSomeRemote = anywhere.Output.Length == 0;
            if (onSomeRemote == true && requested != null && requested.PushAddresses.Count < 2)
            {
                return false;
            }

            IReadOnlyList<string> branches = await ReadBranchesWithCommitAsync(submodule, cancellationToken);
            HashSet<string> destinations = FindSubmoduleDestinations(branches, await ReadSubmodulePushSettingsAsync(submodule.RootPath, cancellationToken));
            if (destinations.Count == 0)
            {
                if (onSomeRemote == true)
                {
                    return false;
                }
                // A release can be a tag on a commit that no branch has.
                if (await IsMissingFromAsync(submodule, "--tags", cancellationToken) == false)
                {
                    return false;
                }
            }
            if (onSomeRemote == true || destinations.Count != 1)
            {
                // When an earlier push already published this state, it must not stop a push that does not touch the submodule.
                string publishedReferences = "--remotes";
                if (destinations.Count == 1)
                {
                    // The parent can be on a personal copy already and go to the shared remote now.
                    publishedReferences = "--remotes=" + parentRemote;
                }
                string changed = await ReadPullSubmoduleCommandAsync(parentRoot, ["--literal-pathspecs", "rev-list", "--max-count=1", parentCommit, "--not", publishedReferences, "--", submodule.Path], cancellationToken);
                if (changed.Length == 0)
                {
                    return false;
                }
            }
            if (onSomeRemote == false)
            {
                return true;
            }

            // Another remote, such as a personal copy, does not help the people who use the remote of the branch.
            foreach (string destination in destinations)
            {
                if (await IsMissingFromAsync(submodule, "--remotes=" + destination.Split('\0')[0], cancellationToken) == true)
                {
                    return true;
                }
            }
            return false;
        }

        private async Task<bool> IsMissingFromAsync(GitSubmoduleCommit submodule, string references, CancellationToken cancellationToken)
        {
            string missing = await ReadPullSubmoduleCommandAsync(submodule.RootPath, ["rev-list", "--max-count=1", submodule.CommitHash, "--not", references], cancellationToken);
            return missing.Length > 0;
        }

        private async Task PushSubmoduleAsync(GitSubmoduleCommit submodule, IReadOnlyDictionary<string, GitSubmodulePushSettings> requestedSettings, CancellationToken cancellationToken)
        {
            string[] destination = await GetSubmoduleDestinationAsync(submodule, requestedSettings.GetValueOrDefault(submodule.RootPath), cancellationToken);
            // Send only the recorded commit. Newer commits of that branch are not part of this push.
            GitCommandResult result = await _runner.RunAsync(submodule.RootPath, ["push", "--no-follow-tags", "--recurse-submodules=no", "--", destination[0], submodule.CommitHash + ":" + destination[1]], true, cancellationToken);
            if (result.ExitCode != 0)
            {
                string details = await SanitizeErrorAsync(new GitRepository(submodule.RootPath, string.Empty, string.Empty), destination[0], result, cancellationToken);
                throw new GitRemoteOperationException("RemotePushSubmoduleFailed", details, submodule.Path, result.ExitCode);
            }
        }

        // Returns the remote and the branch on it. Stops when they are not the ones from when the user asked for the push.
        private async Task<string[]> GetSubmoduleDestinationAsync(GitSubmoduleCommit submodule, GitSubmodulePushSettings requested, CancellationToken cancellationToken)
        {
            IReadOnlyList<string> branches = await ReadBranchesWithCommitAsync(submodule, cancellationToken);
            GitSubmodulePushSettings current = await ReadSubmodulePushSettingsAsync(submodule.RootPath, cancellationToken);
            HashSet<string> destinations = FindSubmoduleDestinations(branches, current);
            if (destinations.Count != 1)
            {
                // Do not guess where the commit belongs when no branch or more than one branch could take it.
                throw new GitException("RemotePushSubmoduleBranchUnknown", null, submodule.Path);
            }

            string[] destination = destinations.Single().Split('\0');
            if (requested == null)
            {
                throw new GitException("RemotePushSubmoduleDestinationChanged", null, submodule.Path);
            }
            if (destinations.SetEquals(FindSubmoduleDestinations(branches, requested)) == false)
            {
                throw new GitException("RemotePushSubmoduleDestinationChanged", null, submodule.Path);
            }
            if (current.PushAddresses.GetValueOrDefault(destination[0]) != requested.PushAddresses.GetValueOrDefault(destination[0]))
            {
                throw new GitException("RemotePushSubmoduleDestinationChanged", null, submodule.Path);
            }
            return destination;
        }

        // The branch that is checked out decides. Without it, every branch with an upstream is a possible place.
        private static HashSet<string> FindSubmoduleDestinations(IReadOnlyList<string> branches, GitSubmodulePushSettings settings)
        {
            HashSet<string> destinations = new(StringComparer.Ordinal);
            foreach (string branch in branches)
            {
                if (settings.Upstreams.TryGetValue(branch, out string upstream) == false)
                {
                    continue;
                }
                if (branch == settings.CurrentBranch)
                {
                    return new HashSet<string>(StringComparer.Ordinal) { upstream };
                }
                destinations.Add(upstream);
            }
            return destinations;
        }

        private async Task<IReadOnlyList<string>> ReadBranchesWithCommitAsync(GitSubmoduleCommit submodule, CancellationToken cancellationToken)
        {
            string branches = await ReadPullSubmoduleCommandAsync(submodule.RootPath, ["for-each-ref", "--contains=" + submodule.CommitHash, "--format=%(refname)", "refs/heads"], cancellationToken);
            return branches.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        private async Task<GitSubmodulePushSettings> ReadSubmodulePushSettingsAsync(string root, CancellationToken cancellationToken)
        {
            Task<string> branchRead = ReadPullSubmoduleCommandAsync(root, _submoduleUpstreamArguments, cancellationToken);
            Task<string> remoteRead = ReadPullSubmoduleCommandAsync(root, _remoteAddressArguments, cancellationToken);
            await Task.WhenAll(branchRead, remoteRead);

            string currentBranch = string.Empty;
            Dictionary<string, string> upstreams = new(StringComparer.Ordinal);
            foreach (string row in (await branchRead).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] fields = row.TrimEnd('\r').Split('\0');
                if (fields.Length != 4)
                {
                    throw new GitException("RemoteStateOutputInvalid", null, Array.Empty<object>());
                }
                if (fields[1] == "*")
                {
                    currentBranch = fields[0];
                }
                // A dot means that the branch follows another local branch.
                if (fields[2] is "" or ".")
                {
                    continue;
                }
                if (fields[3].Length == 0)
                {
                    continue;
                }
                upstreams[fields[0]] = fields[2] + "\0" + fields[3];
            }

            Dictionary<string, string> pushAddresses = new(StringComparer.Ordinal);
            foreach (string row in (await remoteRead).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                const string suffix = " (push)";
                string line = row.TrimEnd('\r');
                int separator = line.IndexOf('\t');
                if (separator <= 0)
                {
                    continue;
                }
                if (line.EndsWith(suffix, StringComparison.Ordinal) == false)
                {
                    continue;
                }
                string remote = line[..separator];
                pushAddresses[remote] = pushAddresses.GetValueOrDefault(remote, string.Empty) + line[(separator + 1)..^suffix.Length] + "\n";
            }
            return new GitSubmodulePushSettings(currentBranch, upstreams, pushAddresses);
        }

        // Reads every submodule that is checked out here, also inside other submodules, because the commit to send is not known yet.
        private async Task<IReadOnlyDictionary<string, GitSubmodulePushSettings>> ReadAllSubmodulePushSettingsAsync(string root, CancellationToken cancellationToken)
        {
            ConcurrentDictionary<string, GitSubmodulePushSettings> settings = new(StringComparer.Ordinal);
            ParallelOptions options = new() { MaxDegreeOfParallelism = _submoduleReaderCount, CancellationToken = cancellationToken };
            List<(string ParentRoot, string Path)> level = await ReadSubmoduleFoldersAsync(root, cancellationToken);
            while (level.Count > 0)
            {
                ConcurrentQueue<(string ParentRoot, string Path)> nextLevel = new();
                await Parallel.ForEachAsync(level, options, async (folder, token) =>
                {
                    try
                    {
                        string childRoot = await _referenceService.OpenSubmoduleFolderAsync(folder.ParentRoot, folder.Path, token);
                        settings[childRoot] = await ReadSubmodulePushSettingsAsync(childRoot, token);
                        foreach ((string ParentRoot, string Path) child in await ReadSubmoduleFoldersAsync(childRoot, token))
                        {
                            nextLevel.Enqueue(child);
                        }
                    }
                    catch (GitException)
                    {
                        // The push reads the submodule again and reports the problem when it needs this submodule.
                    }
                });
                level = nextLevel.ToList();
            }
            return settings;
        }

        private async Task<List<(string ParentRoot, string Path)>> ReadSubmoduleFoldersAsync(string root, CancellationToken cancellationToken)
        {
            Dictionary<string, string> current = await ReadWorkingSubmodulePathsAsync(root, cancellationToken);
            Dictionary<string, string> recorded = await ReadRecordedSubmodulePathsAsync(root, "HEAD", cancellationToken);
            return current.Values.Union(recorded.Values, StringComparer.Ordinal).Select(path => (root, path)).ToList();
        }

        // Lists the submodules that the commit registers and that have a repository here.
        private async Task<IReadOnlyList<GitSubmoduleCommit>> ReadSubmoduleCommitsAsync(string root, string commit, CancellationToken cancellationToken)
        {
            Dictionary<string, string> recorded = await ReadRecordedSubmodulePathsAsync(root, commit, cancellationToken);
            if (recorded.Count == 0)
            {
                return [];
            }

            Dictionary<string, string> gitlinks = await ReadPullGitlinksAsync(root, commit, cancellationToken);
            Dictionary<string, string> current = await ReadWorkingSubmodulePathsAsync(root, cancellationToken);
            string[] names = recorded.Keys.Where(name => gitlinks.ContainsKey(recorded[name])).OrderBy(name => recorded[name], StringComparer.Ordinal).ToArray();
            string[] folders = new string[names.Length];
            ParallelOptions options = new() { MaxDegreeOfParallelism = _submoduleReaderCount, CancellationToken = cancellationToken };
            await Parallel.ForEachAsync(Enumerable.Range(0, names.Length), options, async (index, token) =>
            {
                string recordedPath = recorded[names[index]];
                // The folder can have another path now than in the commit. Its name stays the same.
                string currentPath = current.GetValueOrDefault(names[index], recordedPath);
                folders[index] = await FindSubmoduleFolderAsync(root, currentPath, token);
                if (folders[index] == null && currentPath != recordedPath)
                {
                    // An edited .gitmodules can name a folder that does not exist yet.
                    folders[index] = await FindSubmoduleFolderAsync(root, recordedPath, token);
                }
            });

            List<GitSubmoduleCommit> submodules = [];
            for (int index = 0; index < names.Length; index++)
            {
                if (folders[index] == null)
                {
                    continue;
                }
                string path = recorded[names[index]];
                submodules.Add(new GitSubmoduleCommit(path, gitlinks[path], folders[index]));
            }
            return submodules;
        }

        // Returns null when there is no repository that could hold an unsent commit.
        private async Task<string> FindSubmoduleFolderAsync(string root, string path, CancellationToken cancellationToken)
        {
            try
            {
                return await _referenceService.OpenSubmoduleFolderAsync(root, path, cancellationToken);
            }
            catch (GitException exception) when (exception.ErrorCode is "SubmoduleOpenUninitialized" or "SubmoduleOpenDirectoryUnavailable")
            {
                return null;
            }
        }

        // The paths by name, from the .gitmodules file of the commit.
        private async Task<Dictionary<string, string>> ReadRecordedSubmodulePathsAsync(string root, string commit, CancellationToken cancellationToken)
        {
            GitCommandResult file = await _runner.RunWithoutRemoteAccessAsync(root, ["rev-parse", "--verify", "--quiet", commit + ":.gitmodules"], cancellationToken);
            if (file.ExitCode == 1)
            {
                return new Dictionary<string, string>();
            }
            if (file.ExitCode != 0)
            {
                throw CreatePullSubmoduleCommandError("RemotePullSubmoduleReadFailed", file);
            }
            GitCommandResult paths = await _runner.RunWithoutRemoteAccessAsync(root, ["config", "--null", "--blob", file.Output.Trim(), "--get-regexp", _submodulePathPattern], cancellationToken);
            if (paths.ExitCode is not (0 or 1))
            {
                throw new GitException("SubmoduleOpenConfigUnavailable", null, Array.Empty<object>());
            }
            return ParseSubmodulePaths(paths.Output);
        }

        // The paths by name, from the .gitmodules file in the working folder. It can be missing or half edited.
        private async Task<Dictionary<string, string>> ReadWorkingSubmodulePathsAsync(string root, CancellationToken cancellationToken)
        {
            if (File.Exists(Path.Combine(root, ".gitmodules")) == false)
            {
                return new Dictionary<string, string>();
            }
            GitCommandResult paths = await _runner.RunWithoutRemoteAccessAsync(root, ["config", "--null", "--file", ".gitmodules", "--get-regexp", _submodulePathPattern], cancellationToken);
            if (paths.ExitCode != 0)
            {
                return new Dictionary<string, string>();
            }
            return ParseSubmodulePaths(paths.Output);
        }

        private static Dictionary<string, string> ParseSubmodulePaths(string output)
        {
            Dictionary<string, string> paths = new(StringComparer.Ordinal);
            foreach (string entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = entry.IndexOf('\n');
                if (separator < 0)
                {
                    throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
                }
                // The key is submodule.<name>.path, and the name can have dots in it.
                string name = entry["submodule.".Length..(separator - ".path".Length)];
                paths[name] = entry[(separator + 1)..];
            }
            return paths;
        }

        private async Task<GitRemoteState> VerifyStateAsync(GitRepository repository, GitRemoteState expected, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(expected);
            if (repository.RootPath != expected.RepositoryRoot)
            {
                throw new GitException("RemoteRepositoryChanged", null, Array.Empty<object>());
            }
            GitRemoteState current = await GetStateAsync(repository, cancellationToken);
            if (current.BranchName != expected.BranchName)
            {
                throw new GitException("RemoteBranchChanged", null, expected.BranchName, current.BranchName);
            }
            if (current.HeadHash != expected.HeadHash)
            {
                throw new GitException("RemoteHeadChanged", null, Array.Empty<object>());
            }
            if (current.UpstreamName != expected.UpstreamName)
            {
                throw new GitException("RemoteUpstreamChanged", null, expected.UpstreamName, current.UpstreamName);
            }
            return current;
        }

        private static string ResolveRemote(GitRemoteState state, string selected)
        {
            string remote = selected;
            if (state.HasUpstream == true && string.IsNullOrWhiteSpace(remote) == true)
            {
                remote = state.UpstreamRemote;
            }
            if (string.IsNullOrWhiteSpace(remote) == true)
            {
                throw new GitException("RemoteSelectionRequired", null, Array.Empty<object>());
            }
            if (state.Remotes.Contains(remote, StringComparer.Ordinal) == false)
            {
                throw new GitException("RemoteSelectionNotFound", null, remote);
            }
            return remote;
        }

        private static string ResolveBranch(GitRemoteState state, string remote, string selected)
        {
            if (string.IsNullOrWhiteSpace(selected) == false)
            {
                return selected.Trim();
            }
            if (state.HasUpstream == true && state.UpstreamRemote == remote)
            {
                return state.UpstreamBranch;
            }
            throw new GitException("RemoteTargetBranchSelectionRequired", null, Array.Empty<object>());
        }

        private async Task VerifyBranchNameAsync(GitRepository repository, string name, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "check-ref-format", "--branch", name }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("RemoteBranchNameInvalid", null, name);
            }
        }

        private async Task<Dictionary<string, string>> ReadReferencesAsync(GitRepository repository, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, _remoteReferencesArguments, false, cancellationToken);
            Dictionary<string, string> references = new(StringComparer.Ordinal);
            foreach (string line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] fields = line.TrimEnd('\r').Split('\0');
                if (fields.Length == 2)
                {
                    references[fields[0]] = fields[1];
                }
            }
            return references;
        }

        private async Task<string> SanitizeErrorAsync(GitRepository repository, string remote, GitCommandResult result, CancellationToken cancellationToken)
        {
            string message = result.Error.Trim();
            GitCommandResult urlResult = await _runner.RunAsync(repository.RootPath, new string[] { "remote", "get-url", remote }, true, cancellationToken);
            if (urlResult.ExitCode == 0)
            {
                string url = urlResult.Output.Trim();
                if (url.Length > 0)
                {
                    message = message.Replace(url, GitReferenceService.SanitizeUrl(url), StringComparison.Ordinal);
                }
            }
            return RedactRemoteDiagnostic(message);
        }

        private static string RedactRemoteDiagnostic(string message)
        {
            message = Regex.Replace(message, @"(?i)(https?://)[^/@\s]+@", "$1***@");
            message = Regex.Replace(message, @"(?i)([?&](token|access_token|password|passwd|secret|key)=)[^&\s]+", "$1***");
            if (message.Length > 1000)
            {
                message = message.Substring(0, 1000);
            }
            return message;
        }

        private async Task<GitException> CreateCommandFailureAsync(string code, GitRepository repository, string remote, string branch, GitCommandResult result, CancellationToken cancellationToken)
        {
            string error = await SanitizeErrorAsync(repository, remote, result, cancellationToken);
            if (error.Length == 0)
            {
                return new GitException($"{code}WithoutOutput", null, remote, branch, result.ExitCode);
            }
            return new GitRemoteOperationException(code + "Summary", error, remote, branch);
        }
    }
}
