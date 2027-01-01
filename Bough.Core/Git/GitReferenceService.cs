using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dignus.Collections;
using Bough.Core.Git.Models;

namespace Bough.Core.Git
{
    public class GitReferenceService
    {
        private static readonly GitTagNameComparer _tagNameComparer = new();
        private static readonly string[] _remoteArguments = new string[] { "remote" };
        private static readonly string[] _allReferencesArguments = new string[] { "for-each-ref", "--format=%(refname)%00%(objectname)%00%(HEAD)%00%(objecttype)%00%(*objectname)%00%(*objecttype)%00%(upstream)%00%(upstream:remotename)%00%(upstream:remoteref)%00%(symref)", "refs/heads", "refs/remotes", "refs/tags" };
        private static readonly string[] _currentBranchArguments = new string[] { "symbolic-ref", "--quiet", "--short", "HEAD" };
        private static readonly string[] _localReferencesArguments = new string[] { "for-each-ref", "--format=%(refname)%00%(objectname)%00%(HEAD)%00%(upstream)%00%(upstream:remotename)%00%(upstream:remoteref)", "refs/heads" };
        private static readonly string[] _tagPushCandidatesArguments = new string[] { "for-each-ref", "--format=%(refname)%00%(objectname)%00%(objecttype)%00%(*objectname)%00%(*objecttype)%00%(symref)", "refs/tags" };
        private static readonly string[] _submoduleConfigArguments = new string[] { "config", "--null", "--file", ".gitmodules", "--get-regexp", "^submodule\\..*\\.(path|url)$" };
        private static readonly string[] _submodulePathArguments = new string[] { "config", "--null", "--file", ".gitmodules", "--get-regexp", "^submodule\\..*\\.path$" };
        private static readonly string[] _submoduleTreeArguments = new string[] { "ls-tree", "-r", "-z", "HEAD" };
        private static readonly string[] _verifyHeadArguments = new string[] { "rev-parse", "--verify", "HEAD" };
        private static readonly string[] _renameTagTransactionArguments = new string[] { "update-ref", "--no-deref", "--stdin" };
        private readonly GitCommandRunner _runner;
        private readonly GitRepositoryService _repositoryService;
        private readonly GitOwnFileService _ownFileService;

        public GitReferenceService(GitCommandRunner runner, GitRepositoryService repositoryService, GitOwnFileService ownFileService)
        {
            _runner = runner;
            _repositoryService = repositoryService;
            _ownFileService = ownFileService;
        }

        public async Task<string> GetSubmoduleRepositoryPathAsync(GitRepository parentRepository, string submodulePath, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parentRepository);
            cancellationToken.ThrowIfCancellationRequested();
            string parentRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parentRepository.RootPath));
            string fullPath = GetSubmoduleFullPath(parentRoot, submodulePath);
            if (File.Exists(Path.Combine(parentRoot, ".gitmodules")) == false)
            {
                throw new GitException("SubmoduleOpenNotRegistered", null, submodulePath);
            }

            GitCommandResult configured = await _runner.RunAsync(parentRoot, _submodulePathArguments, true, cancellationToken);
            if (configured.ExitCode == 1)
            {
                throw new GitException("SubmoduleOpenNotRegistered", null, submodulePath);
            }
            if (configured.ExitCode != 0)
            {
                throw new GitException("SubmoduleOpenConfigUnavailable", null, Array.Empty<object>());
            }
            StringComparison comparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows() == true)
            {
                comparison = StringComparison.OrdinalIgnoreCase;
            }
            bool registered = false;
            foreach (string entry in configured.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = entry.IndexOf('\n');
                if (separator < 0)
                {
                    throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
                }
                string configuredPath = entry[(separator + 1)..];
                if (Path.IsPathRooted(configuredPath) == true)
                {
                    continue;
                }
                string registeredPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(parentRoot, configuredPath)));
                if (string.Equals(registeredPath, fullPath, comparison) == true)
                {
                    registered = true;
                    break;
                }
            }
            if (registered == false)
            {
                throw new GitException("SubmoduleOpenNotRegistered", null, submodulePath);
            }
            return await OpenSubmoduleFolderAsync(parentRoot, submodulePath, cancellationToken);
        }

        private static string GetSubmoduleFullPath(string parentRoot, string submodulePath)
        {
            if (string.IsNullOrWhiteSpace(submodulePath) == true)
            {
                throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
            }
            if (Path.IsPathRooted(submodulePath) == true)
            {
                throw new GitException("ReferenceSubmoduleOutsideRepository", null, submodulePath);
            }
            string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(parentRoot, submodulePath)));
            string relativePath = Path.GetRelativePath(parentRoot, fullPath);
            if (relativePath == ".")
            {
                throw new GitException("ReferenceSubmoduleOutsideRepository", null, submodulePath);
            }
            if (relativePath == "..")
            {
                throw new GitException("ReferenceSubmoduleOutsideRepository", null, submodulePath);
            }
            if (relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) == true)
            {
                throw new GitException("ReferenceSubmoduleOutsideRepository", null, submodulePath);
            }
            return fullPath;
        }

        // Does not ask .gitmodules, for callers that read the registration from a commit.
        internal async Task<string> OpenSubmoduleFolderAsync(string parentRoot, string submodulePath, CancellationToken cancellationToken)
        {
            StringComparison comparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows() == true)
            {
                comparison = StringComparison.OrdinalIgnoreCase;
            }
            string fullPath = GetSubmoduleFullPath(Path.TrimEndingDirectorySeparator(Path.GetFullPath(parentRoot)), submodulePath);
            if (Directory.Exists(fullPath) == false)
            {
                throw new GitException("SubmoduleOpenDirectoryUnavailable", null, submodulePath);
            }
            string gitMarker = Path.Combine(fullPath, ".git");
            if (Directory.Exists(gitMarker) == false)
            {
                if (File.Exists(gitMarker) == false)
                {
                    throw new GitException("SubmoduleOpenUninitialized", null, submodulePath);
                }
            }
            GitRepository opened;
            try
            {
                opened = await _repositoryService.OpenAsync(fullPath, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new GitException("SubmoduleOpenRepositoryUnavailable", exception, submodulePath);
            }
            cancellationToken.ThrowIfCancellationRequested();
            string actualRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(opened.RootPath));
            if (string.Equals(actualRoot, fullPath, comparison) == false)
            {
                throw new GitException("SubmoduleOpenRepositoryUnavailable", null, submodulePath);
            }
            return actualRoot;
        }

        public async Task<GitReferenceSnapshot> GetSnapshotAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            string currentBranch = "Detached HEAD";
            string headCommitHash = string.Empty;
            ArrayQueue<GitLocalBranch> branches = [];
            Task<GitCommandResult> remoteRead = _runner.RunAsync(repository.RootPath, _remoteArguments, false, cancellationToken);
            Task<GitCommandResult> referenceRead = _runner.RunAsync(repository.RootPath, _allReferencesArguments, false, cancellationToken);
            await Task.WhenAll(remoteRead, referenceRead);
            GitCommandResult remoteResult = await remoteRead;
            GitCommandResult referenceResult = await referenceRead;
            string[] remoteNames = SplitLines(remoteResult.Output);
            Dictionary<string, ArrayQueue<GitRemoteBranch>> remoteBranches = new(StringComparer.Ordinal);
            Dictionary<string, string> remoteDefaultBranches = new(StringComparer.Ordinal);
            foreach (string remoteName in remoteNames)
            {
                remoteBranches.Add(remoteName, []);
            }

            ArrayQueue<GitTag> tags = [];
            bool foundCurrentBranch = false;
            foreach (string[] fields in ParseRows(referenceResult.Output, 10))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (fields[0].StartsWith("refs/heads/", StringComparison.Ordinal))
                {
                    string name = fields[0]["refs/heads/".Length..];
                    bool isCurrent = fields[2] == "*";
                    branches.Add(new GitLocalBranch(name, fields[1], isCurrent, fields[6], fields[7], fields[8]));
                    if (isCurrent)
                    {
                        currentBranch = name;
                        headCommitHash = fields[1];
                        foundCurrentBranch = true;
                    }
                    continue;
                }

                if (fields[0].StartsWith("refs/tags/", StringComparison.Ordinal))
                {
                    string commitHash = string.Empty;
                    if (fields[3] == "commit")
                    {
                        commitHash = fields[1];
                    }
                    if (fields[3] == "tag" && fields[5] == "commit")
                    {
                        commitHash = fields[4];
                    }
                    tags.Add(new GitTag(fields[0]["refs/tags/".Length..], commitHash, fields[1]));
                    continue;
                }

                const string prefix = "refs/remotes/";
                if (fields[0].StartsWith(prefix, StringComparison.Ordinal) == false)
                {
                    continue;
                }

                string fullName = fields[0][prefix.Length..];
                int separator = fullName.IndexOf('/');
                if (separator < 1)
                {
                    continue;
                }

                string remoteName = fullName[..separator];
                if (fullName.EndsWith("/HEAD", StringComparison.Ordinal) == true)
                {
                    const string remotePrefix = "refs/remotes/";
                    string symbolicReference = fields[9];
                    string expectedPrefix = remotePrefix + remoteName + "/";
                    if (symbolicReference.StartsWith(expectedPrefix, StringComparison.Ordinal) == true)
                    {
                        remoteDefaultBranches[remoteName] = symbolicReference[expectedPrefix.Length..];
                    }
                    continue;
                }
                if (remoteBranches.TryGetValue(remoteName, out ArrayQueue<GitRemoteBranch> items) == true)
                {
                    items.Add(new GitRemoteBranch(remoteName, fullName[(separator + 1)..], fields[1]));
                }
            }

            if (foundCurrentBranch == false)
            {
                GitCommandResult headResult = await _runner.RunQueryAsync(repository.RootPath, _currentBranchArguments, cancellationToken);
                if (headResult.ExitCode == 0)
                {
                    currentBranch = headResult.Output.Trim();
                }
                else
                {
                    GitCommandResult detachedHead = await _runner.RunAsync(repository.RootPath, _verifyHeadArguments, false, cancellationToken);
                    headCommitHash = detachedHead.Output.Trim();
                }
            }

            ArrayQueue<GitRemote> remotes = [];
            foreach (string remoteName in remoteNames)
            {
                GitCommandResult urlResult = await _runner.RunAsync(repository.RootPath, new string[] { "remote", "get-url", remoteName }, true, cancellationToken);
                string url = string.Empty;
                if (urlResult.ExitCode == 0)
                {
                    url = SanitizeUrl(urlResult.Output.Trim());
                }
                else
                {
                    throw new GitException("ReferenceRemoteUrlUnreadable", null, remoteName, urlResult.Error.Trim());
                }
                remoteDefaultBranches.TryGetValue(remoteName, out string defaultBranch);
                remotes.Add(new GitRemote(remoteName, url, remoteBranches[remoteName].ToArray(), defaultBranch));
            }

            IReadOnlyList<GitSubmodule> submodules = await ReadSubmodulesAsync(repository, cancellationToken);
            GitTag[] newestTags = tags.OrderByDescending(tag => tag.Name, _tagNameComparer).ToArray();
            return new GitReferenceSnapshot(currentBranch, headCommitHash, branches.ToArray(), remotes.ToArray(), newestTags, submodules);
        }

        public async Task<GitRepository> SwitchBranchAsync(GitRepository repository, string branchName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentException.ThrowIfNullOrWhiteSpace(branchName);
            GitCommandResult current = await _runner.RunQueryAsync(repository.RootPath, _currentBranchArguments, cancellationToken);
            if (current.ExitCode == 0)
            {
                if (string.Equals(current.Output.Trim(), branchName, StringComparison.Ordinal))
                {
                    return await _repositoryService.OpenAsync(repository.RootPath, cancellationToken);
                }
            }
            try
            {
                await _ownFileService.SwitchAsync(repository, new string[] { "--no-guess", branchName }, $"refs/heads/{branchName}", cancellationToken);
            }
            catch (GitException exception)
            {
                string openFolder = await ReadBranchFolderAsync(repository, branchName, cancellationToken);
                if (openFolder.Length > 0)
                {
                    throw new GitException("ReferenceBranchOpenInOtherFolder", exception, openFolder);
                }
                throw;
            }
            GitRepository updated = await ReadCreatedBranchRepositoryAsync(repository.RootPath, cancellationToken);
            if (updated.CurrentBranch != branchName)
            {
                GitException branchMismatch = new("ReferenceBranchSwitchMismatch", null, branchName, updated.CurrentBranch);
                throw new GitException(GitCommitActionService.StateReadFailedCode, branchMismatch, Array.Empty<object>());
            }
            return updated;
        }

        // Git opens a branch in one folder only, so a branch that a linked worktree uses cannot be opened here.
        private async Task<string> ReadBranchFolderAsync(GitRepository repository, string branchName, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "for-each-ref", "--format=%(worktreepath)", $"refs/heads/{branchName}" }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                return string.Empty;
            }
            string folder = result.Output.TrimEnd('\r', '\n');
            if (folder.Length == 0)
            {
                return string.Empty;
            }
            return Path.GetFullPath(folder);
        }

        public async Task DeleteLocalBranchAsync(GitRepository repository, GitLocalBranch branch, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(branch);

            GitCommandResult current = await _runner.RunQueryAsync(repository.RootPath, _currentBranchArguments, cancellationToken);
            if (current.ExitCode == 0)
            {
                if (string.Equals(current.Output.Trim(), branch.Name, StringComparison.Ordinal))
                {
                    throw new GitException("ReferenceLocalBranchDeleteCurrent", null, branch.Name);
                }
            }

            string reference = $"refs/heads/{branch.Name}";
            GitCommandResult existing = await _runner.RunAsync(repository.RootPath,
                new string[] { "show-ref", "--verify", "--hash", reference }, true, cancellationToken);
            if (existing.ExitCode == 1)
            {
                throw new GitException("ReferenceLocalBranchDeleteMissing", null, branch.Name);
            }
            if (existing.ExitCode != 0)
            {
                string error = existing.Error.Trim();
                if (error.Length == 0)
                {
                    throw new GitException("ReferenceLocalBranchDeleteFailedWithoutOutput", null, branch.Name, existing.ExitCode);
                }
                throw new GitException("ReferenceLocalBranchDeleteFailed", null, branch.Name, error);
            }
            if (string.Equals(existing.Output.Trim(), branch.CommitHash, StringComparison.OrdinalIgnoreCase) == false)
            {
                throw new GitException("ReferenceLocalBranchDeleteChanged", null, branch.Name);
            }

            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "branch", "-d", "--", branch.Name }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                string error = result.Error.Trim();
                if (error.Length == 0)
                {
                    throw new GitException("ReferenceLocalBranchDeleteFailedWithoutOutput", null, branch.Name, result.ExitCode);
                }
                throw new GitException("ReferenceLocalBranchDeleteFailed", null, branch.Name, error);
            }
        }

        public async Task<GitRemoteBranchDeletionPreview> GetRemoteBranchDeletionPreviewAsync(GitRepository repository, GitRemoteBranch branch, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(branch);

            GitCommandResult fetchAddresses = await ReadRemoteAddressesAsync(repository, branch.RemoteName, false, cancellationToken);
            if (fetchAddresses.ExitCode != 0)
            {
                throw new GitException("ReferenceRemoteUrlUnreadable", null, branch.RemoteName, fetchAddresses.Error.Trim());
            }
            GitCommandResult pushAddresses = await ReadRemoteAddressesAsync(repository, branch.RemoteName, true, cancellationToken);
            if (pushAddresses.ExitCode != 0)
            {
                throw new GitException("ReferenceRemoteUrlUnreadable", null, branch.RemoteName, pushAddresses.Error.Trim());
            }
            return new GitRemoteBranchDeletionPreview(branch, fetchAddresses.Output, pushAddresses.Output);
        }

        // Returns why the entry in the local list was kept after the deletion, or null when it was removed.
        public async Task<GitException> DeleteRemoteBranchAsync(GitRepository repository, GitRemoteBranchDeletionPreview preview, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(preview);

            GitRemoteBranch branch = preview.Branch;
            string branchReference = $"refs/heads/{branch.Name}";
            // Other work can run between the confirmation and this command, and the remote can point at another server by now.
            GitRemoteBranchDeletionPreview current = await GetRemoteBranchDeletionPreviewAsync(repository, branch, cancellationToken);
            if (current.FetchAddresses != preview.FetchAddresses)
            {
                throw new GitException("ReferenceRemoteBranchDeleteAddressChanged", null, branch.RemoteName, branch.FullName);
            }
            if (current.PushAddresses != preview.PushAddresses)
            {
                throw new GitException("ReferenceRemoteBranchDeleteAddressChanged", null, branch.RemoteName, branch.FullName);
            }
            string[] pushUrls = SplitLines(preview.PushAddresses).Distinct().ToArray();
            if (pushUrls.Length == 0)
            {
                throw new GitException("ReferenceRemoteUrlUnreadable", null, branch.RemoteName, string.Empty);
            }

            // Git deletes the branch at every push address, which can differ from the address that it fetches from.
            // After a partial deletion the servers that no longer have the branch are skipped, so that the rest can be retried.
            List<string> targets = new();
            foreach (string pushUrl in pushUrls)
            {
                if (await HasDeletableBranchAsync(repository, branch, branchReference, pushUrl, cancellationToken) == true)
                {
                    targets.Add(pushUrl);
                }
            }
            if (targets.Count == 0)
            {
                throw new GitException("ReferenceRemoteBranchDeleteMissing", null, branch.FullName);
            }

            int failedExitCode = 0;
            List<string> deletedAddresses = new();
            List<string> failedAddresses = new();
            List<string> errors = new();
            foreach (string pushUrl in targets)
            {
                GitCommandResult result;
                try
                {
                    result = await PushToAddressAsync(repository, pushUrl,
                        new string[] { $"--force-with-lease={branchReference}:{branch.CommitHash}" }, $":{branchReference}", cancellationToken);
                }
                catch (Exception exception) when (deletedAddresses.Count > 0)
                {
                    // Another server has already deleted the branch, and the message has to say so.
                    failedAddresses.Add(SanitizeUrl(pushUrl));
                    errors.Add(exception.GetBaseException().Message);
                    continue;
                }
                if (result.ExitCode == 0)
                {
                    deletedAddresses.Add(SanitizeUrl(pushUrl));
                    continue;
                }
                failedExitCode = result.ExitCode;
                failedAddresses.Add(SanitizeUrl(pushUrl));
                string error = RedactRemoteOutput(result.Error.Trim(), pushUrl);
                if (error.Length > 0)
                {
                    errors.Add(error);
                }
            }
            if (failedAddresses.Count > 0)
            {
                if (deletedAddresses.Count > 0)
                {
                    throw new GitException("ReferenceRemoteBranchDeletePartlyFailed", null, branch.FullName,
                        string.Join(", ", deletedAddresses), string.Join(", ", failedAddresses), string.Join('\n', errors));
                }
                if (errors.Count == 0)
                {
                    throw new GitException("ReferenceRemoteBranchDeleteFailedWithoutOutput", null, branch.FullName, failedExitCode);
                }
                throw new GitException("ReferenceRemoteBranchDeleteFailed", null, branch.FullName, string.Join('\n', errors));
            }

            try
            {
                return await RemoveTrackingBranchAsync(repository, preview);
            }
            catch (Exception exception)
            {
                // The branch is already deleted on the server, so this must not look like a failed deletion.
                return new GitException("ReferenceTrackingBranchDeleteFailed", exception, branch.FullName, exception.GetBaseException().Message);
            }
        }

        private Task<GitCommandResult> ReadRemoteAddressesAsync(GitRepository repository, string remoteName, bool push, CancellationToken cancellationToken)
        {
            string[] arguments = new string[] { "remote", "get-url", "--all", "--", remoteName };
            if (push == true)
            {
                arguments = new string[] { "remote", "get-url", "--push", "--all", "--", remoteName };
            }
            return _runner.RunAsync(repository.RootPath, arguments, true, cancellationToken);
        }

        // The deletion is finished here, so nothing cancels this short local cleanup.
        private async Task<GitException> RemoveTrackingBranchAsync(GitRepository repository, GitRemoteBranchDeletionPreview preview)
        {
            GitRemoteBranch branch = preview.Branch;
            // The same remote name can point at another server by now. Its entry must not be removed for a branch that was deleted elsewhere.
            GitCommandResult currentFetchAddresses = await ReadRemoteAddressesAsync(repository, branch.RemoteName, false, CancellationToken.None);
            if (currentFetchAddresses.ExitCode != 0)
            {
                return new GitException("ReferenceTrackingBranchDeleteFailed", null, branch.FullName, currentFetchAddresses.Error.Trim());
            }
            GitCommandResult currentPushAddresses = await ReadRemoteAddressesAsync(repository, branch.RemoteName, true, CancellationToken.None);
            if (currentPushAddresses.ExitCode != 0)
            {
                return new GitException("ReferenceTrackingBranchDeleteFailed", null, branch.FullName, currentPushAddresses.Error.Trim());
            }
            if (currentFetchAddresses.Output != preview.FetchAddresses)
            {
                return new GitException("ReferenceTrackingBranchKeptRemoteChanged", null, branch.FullName);
            }
            if (currentPushAddresses.Output != preview.PushAddresses)
            {
                return new GitException("ReferenceTrackingBranchKeptRemoteChanged", null, branch.FullName);
            }

            string trackingReference = $"refs/remotes/{branch.FullName}";
            GitCommandResult removed = await _runner.RunAsync(repository.RootPath,
                new string[] { "update-ref", "-d", trackingReference, branch.CommitHash }, true);
            if (removed.ExitCode == 0)
            {
                return null;
            }
            GitCommandResult existing = await _runner.RunAsync(repository.RootPath,
                new string[] { "show-ref", "--verify", "--quiet", trackingReference }, true);
            if (existing.ExitCode == 1)
            {
                // A fetch removed it first.
                return null;
            }
            return new GitException("ReferenceTrackingBranchDeleteFailed", null, branch.FullName, removed.Error.Trim());
        }

        // Pushes to exactly this address, also when the Git settings change meanwhile. The remote and the alias of the address
        // exist for this command only. Their name is new each time, so no saved remote or address rule can match it,
        // and Git replaces the alias just once.
        private Task<GitCommandResult> PushToAddressAsync(GitRepository repository, string pushUrl, string[] options, string referenceMapping, CancellationToken cancellationToken)
        {
            string temporaryName = $"bough-{Guid.NewGuid():N}";
            // Git ends the name of a -c setting at the first equals sign, so the alias stands for the part before it only.
            string aliasedPart = pushUrl;
            string remainder = string.Empty;
            int separator = pushUrl.IndexOf('=');
            if (separator >= 0)
            {
                aliasedPart = pushUrl[..separator];
                remainder = pushUrl[separator..];
            }
            string alias = $"{temporaryName}:";
            List<string> arguments = new()
            {
                "-c", $"url.{aliasedPart}.insteadOf={alias}",
                "-c", $"remote.{temporaryName}.url={alias}{remainder}",
                "-c", $"remote.{temporaryName}.pushurl={alias}{remainder}",
                "push", "--porcelain", "--no-follow-tags", "--recurse-submodules=no"
            };
            arguments.AddRange(options);
            arguments.Add("--");
            arguments.Add(temporaryName);
            arguments.Add(referenceMapping);
            return _runner.RunAsync(repository.RootPath, arguments, true, cancellationToken);
        }

        // The address already has the insteadOf rules applied. Git applies them again to an address that it is given, and that could lead to another server.
        private async Task EnsureAddressIsFinalAsync(GitRepository repository, string remoteName, string pushUrl, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "ls-remote", "--get-url", "--", pushUrl }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("ReferenceRemoteUrlUnreadable", null, remoteName, RedactRemoteOutput(result.Error.Trim(), pushUrl));
            }
            if (result.Output.Trim() != pushUrl)
            {
                throw new GitException("RemoteAddressRewritten", null, remoteName);
            }
        }

        // False when this server does not have the branch.
        private async Task<bool> HasDeletableBranchAsync(GitRepository repository, GitRemoteBranch branch, string branchReference, string pushUrl, CancellationToken cancellationToken)
        {
            await EnsureAddressIsFinalAsync(repository, branch.RemoteName, pushUrl, cancellationToken);
            GitCommandResult remote = await _runner.RunAsync(repository.RootPath,
                new string[] { "ls-remote", "--symref", "--", pushUrl, "HEAD", branchReference }, true, cancellationToken);
            if (remote.ExitCode != 0)
            {
                string error = RedactRemoteOutput(remote.Error.Trim(), pushUrl);
                if (error.Length == 0)
                {
                    throw new GitException("ReferenceRemoteBranchDeleteFailedWithoutOutput", null, branch.FullName, remote.ExitCode);
                }
                throw new GitException("ReferenceRemoteBranchDeleteFailed", null, branch.FullName, error);
            }
            string currentHash = string.Empty;
            foreach (string line in remote.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (line == $"ref: {branchReference}\tHEAD")
                {
                    throw new GitException("ReferenceRemoteBranchDeleteDefault", null, branch.FullName);
                }
                string suffix = $"\t{branchReference}";
                if (line.EndsWith(suffix, StringComparison.Ordinal))
                {
                    currentHash = line[..^suffix.Length];
                }
            }
            if (currentHash.Length == 0)
            {
                return false;
            }
            if (string.Equals(currentHash, branch.CommitHash, StringComparison.OrdinalIgnoreCase) == false)
            {
                throw new GitException("ReferenceRemoteBranchDeleteChanged", null, branch.FullName);
            }
            return true;
        }

        public async Task CreateLightweightTagAsync(GitRepository repository, string tagName, string target, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentException.ThrowIfNullOrWhiteSpace(tagName);
            ArgumentException.ThrowIfNullOrWhiteSpace(target);
            string name = tagName.Trim();
            if (name.StartsWith("-", StringComparison.Ordinal))
            {
                throw new GitException("ReferenceTagNameInvalid", null, name);
            }

            GitCommandResult format = await _runner.RunAsync(repository.RootPath,
                new string[] { "check-ref-format", $"refs/tags/{name}" }, true, cancellationToken);
            if (format.ExitCode != 0)
            {
                throw new GitException("ReferenceTagNameRejected", null, name, format.Error.Trim());
            }

            string reference = $"refs/tags/{name}";
            GitCommandResult existing = await _runner.RunAsync(repository.RootPath,
                new string[] { "show-ref", "--verify", "--quiet", reference }, true, cancellationToken);
            if (existing.ExitCode == 0)
            {
                throw new GitException("ReferenceTagExists", null, name);
            }
            if (existing.ExitCode != 1)
            {
                throw new GitException("ReferenceTagLookupFailed", null, existing.Error.Trim());
            }

            string point = target.Trim();
            if (point != "HEAD")
            {
                if (point.Length != 40 && point.Length != 64)
                {
                    throw new GitException("ReferenceTagTargetHashInvalid", null, point);
                }
                foreach (char character in point)
                {
                    if (Uri.IsHexDigit(character) == false)
                    {
                        throw new GitException("ReferenceTagTargetHashInvalid", null, point);
                    }
                }
            }

            GitCommandResult commit = await _runner.RunQueryAsync(repository.RootPath, new string[] { "rev-parse", "--verify", "--quiet", $"{point}^{{commit}}" }, cancellationToken);
            if (commit.ExitCode != 0)
            {
                throw new GitException("ReferenceTagTargetNotFound", null, point);
            }

            await _runner.RunAsync(repository.RootPath,
                new string[] { "tag", "--", name, commit.Output.Trim() }, false, cancellationToken);
        }

        public async Task<IReadOnlyList<GitLocalBranch>> GetLocalBranchesAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                _localReferencesArguments, false, cancellationToken);
            ArrayQueue<GitLocalBranch> branches = new();
            foreach (string[] fields in ParseRows(result.Output, 6))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string name = fields[0]["refs/heads/".Length..];
                branches.Add(new GitLocalBranch(name, fields[1], fields[2] == "*", fields[3], fields[4], fields[5]));
            }
            return branches.ToArray();
        }

        public async Task<GitRepository> CreateBranchAsync(GitRepository repository, string branchName, string startPoint, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentException.ThrowIfNullOrWhiteSpace(branchName);
            GitCommandResult checkResult = await _runner.RunAsync(repository.RootPath, new string[] { "check-ref-format", "--branch", branchName }, true, cancellationToken);
            if (checkResult.ExitCode != 0)
            {
                throw new GitException("ReferenceBranchNameRejected", null, branchName, checkResult.Error.Trim());
            }

            string point = "HEAD";
            if (string.IsNullOrWhiteSpace(startPoint) == false)
            {
                point = startPoint.Trim();
            }
            if (point.StartsWith("-", StringComparison.Ordinal) == true)
            {
                throw new GitException("ReferenceStartPointInvalid", null, point);
            }

            GitCommandResult commitResult = await _runner.RunQueryAsync(repository.RootPath, new string[] { "rev-parse", "--verify", "--quiet", $"{point}^{{commit}}" }, cancellationToken);
            if (commitResult.ExitCode != 0)
            {
                throw new GitException("ReferenceStartCommitNotFound", null, point);
            }

            string startHash = commitResult.Output.Trim();
            await _ownFileService.SwitchAsync(repository, new string[] { "-c", branchName, startHash }, startHash, cancellationToken);
            GitRepository updated = await ReadCreatedBranchRepositoryAsync(repository.RootPath, cancellationToken);
            if (updated.CurrentBranch != branchName)
            {
                GitException branchMismatch = new("ReferenceSwitchUnexpectedCurrent", null, branchName, updated.CurrentBranch);
                throw new GitException(GitCommitActionService.StateReadFailedCode, branchMismatch, Array.Empty<object>());
            }
            return updated;
        }

        public async Task<GitRepository> TrackRemoteBranchAsync(GitRepository repository, GitRemoteBranch remoteBranch, string localName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(remoteBranch);
            ArgumentException.ThrowIfNullOrWhiteSpace(localName);
            GitCommandResult checkResult = await _runner.RunAsync(repository.RootPath, new string[] { "check-ref-format", "--branch", localName }, true, cancellationToken);
            if (checkResult.ExitCode != 0)
            {
                throw new GitException("ReferenceBranchNameRejected", null, localName, checkResult.Error.Trim());
            }

            await _ownFileService.SwitchAsync(repository, new string[] { "--track", "-c", localName, remoteBranch.FullName }, $"refs/remotes/{remoteBranch.FullName}", cancellationToken);
            return await ReadCreatedBranchRepositoryAsync(repository.RootPath, cancellationToken);
        }

        private async Task<GitRepository> ReadCreatedBranchRepositoryAsync(string repositoryRoot, CancellationToken cancellationToken)
        {
            try
            {
                return await _repositoryService.OpenAsync(repositoryRoot, cancellationToken);
            }
            catch (Exception exception)
            {
                throw new GitException(GitCommitActionService.StateReadFailedCode, exception, Array.Empty<object>());
            }
        }

        public async Task<GitReferenceRenameResult> RenameLocalBranchAsync(GitRepository repository,
            GitReferenceRenameRequest request, CancellationToken cancellationToken = default)
        {
            string oldName = await ValidateReferenceRenameAsync(repository, request, "refs/heads/", cancellationToken);
            if (oldName == request.NewName)
            {
                return await ReadReferenceRenameResultAsync(repository, false, cancellationToken);
            }
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "branch", "-m", "--", oldName, request.NewName }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("ReferenceRenameFailed", null, request.ReferenceName, "refs/heads/" + request.NewName, result.Error.Trim());
            }
            return await ReadReferenceRenameResultAsync(repository, true, cancellationToken);
        }

        public async Task<GitReferenceRenameResult> RenameLocalTagAsync(GitRepository repository,
            GitReferenceRenameRequest request, CancellationToken cancellationToken = default)
        {
            string oldName = await ValidateReferenceRenameAsync(repository, request, "refs/tags/", cancellationToken);
            if (oldName == request.NewName)
            {
                return await ReadReferenceRenameResultAsync(repository, false, cancellationToken);
            }
            string destination = "refs/tags/" + request.NewName;
            string transaction = $"start\ncreate {destination} {request.ObjectId}\ndelete {request.ReferenceName} {request.ObjectId}\nprepare\ncommit\n";
            try
            {
                await _runner.RunWithInputAsync(repository.RootPath, _renameTagTransactionArguments, transaction, cancellationToken);
            }
            catch (GitException exception)
            {
                if (exception.ErrorCode != null)
                {
                    throw;
                }
                throw new GitException("ReferenceRenameFailed", exception, request.ReferenceName, destination, exception.Message);
            }
            return await ReadReferenceRenameResultAsync(repository, true, cancellationToken);
        }

        private async Task<string> ValidateReferenceRenameAsync(GitRepository repository, GitReferenceRenameRequest request,
            string prefix, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(request);
            if (string.IsNullOrWhiteSpace(request.RepositoryRoot))
            {
                throw new GitException("ReferenceRenameRepositoryChanged", null, Array.Empty<object>());
            }
            StringComparison comparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows())
            {
                comparison = StringComparison.OrdinalIgnoreCase;
            }
            if (string.Equals(Path.GetFullPath(repository.RootPath), Path.GetFullPath(request.RepositoryRoot), comparison) == false)
            {
                throw new GitException("ReferenceRenameRepositoryChanged", null, Array.Empty<object>());
            }
            if (string.IsNullOrWhiteSpace(request.ReferenceName))
            {
                throw new GitException("ReferenceRenameSourceInvalid", null, request.ReferenceName ?? string.Empty);
            }
            if (request.ReferenceName.StartsWith(prefix, StringComparison.Ordinal) == false)
            {
                throw new GitException("ReferenceRenameSourceInvalid", null, request.ReferenceName);
            }
            GitCommandResult sourceFormat = await _runner.RunAsync(repository.RootPath,
                new string[] { "check-ref-format", request.ReferenceName }, true, cancellationToken);
            if (sourceFormat.ExitCode != 0)
            {
                throw new GitException("ReferenceRenameSourceInvalid", null, request.ReferenceName);
            }
            ValidateReferenceRenameObjectId(request);
            if (string.IsNullOrWhiteSpace(request.NewName))
            {
                throw new GitException("ReferenceRenameNameRequired", null, Array.Empty<object>());
            }
            if (request.NewName.StartsWith("-", StringComparison.Ordinal))
            {
                throw new GitException("ReferenceRenameNameInvalid", null, request.NewName);
            }
            string destination = prefix + request.NewName;
            GitCommandResult nameFormat = await _runner.RunAsync(repository.RootPath,
                new string[] { "check-ref-format", destination }, true, cancellationToken);
            if (nameFormat.ExitCode != 0)
            {
                throw new GitException("ReferenceRenameNameInvalid", null, request.NewName);
            }
            if (prefix == "refs/heads/")
            {
                GitCommandResult branchFormat = await _runner.RunAsync(repository.RootPath,
                    new string[] { "check-ref-format", "--branch", request.NewName }, true, cancellationToken);
                if (branchFormat.ExitCode != 0)
                {
                    throw new GitException("ReferenceRenameNameInvalid", null, request.NewName);
                }
                if (branchFormat.Output.Trim() != request.NewName)
                {
                    throw new GitException("ReferenceRenameNameInvalid", null, request.NewName);
                }
            }
            string oldName = request.ReferenceName[prefix.Length..];
            if (oldName != request.NewName)
            {
                string existing = await ReadRenameReferenceObjectIdAsync(repository, destination, false, cancellationToken);
                if (existing.Length > 0)
                {
                    throw new GitException("ReferenceRenameDestinationExists", null, destination);
                }
            }
            string current = await ReadRenameReferenceObjectIdAsync(repository, request.ReferenceName, true, cancellationToken);
            if (current.Length == 0)
            {
                throw new GitException("ReferenceRenameSourceMissing", null, request.ReferenceName);
            }
            if (current != request.ObjectId)
            {
                throw new GitException("ReferenceRenameSourceChanged", null, request.ReferenceName);
            }
            return oldName;
        }

        private static void ValidateReferenceRenameObjectId(GitReferenceRenameRequest request)
        {
            if (request.ObjectId == null)
            {
                throw new GitException("ReferenceRenameInvalidObjectId", null, request.ReferenceName);
            }
            if (request.ObjectId.Length != 40 && request.ObjectId.Length != 64)
            {
                throw new GitException("ReferenceRenameInvalidObjectId", null, request.ReferenceName);
            }
            if (request.ObjectId.All(Uri.IsHexDigit) == false)
            {
                throw new GitException("ReferenceRenameInvalidObjectId", null, request.ReferenceName);
            }
        }

        private async Task<string> ReadRenameReferenceObjectIdAsync(GitRepository repository, string reference,
            bool requireDirect, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "for-each-ref", "--format=%(refname)%00%(objectname)%00%(symref)", reference }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("ReferenceRenameLookupFailed", null, reference, result.Error.Trim());
            }
            foreach (string line in SplitLines(result.Output))
            {
                string[] fields = line.Split('\0');
                if (fields.Length != 3)
                {
                    continue;
                }
                if (fields[0] != reference)
                {
                    continue;
                }
                if (requireDirect)
                {
                    if (fields[2].Length > 0)
                    {
                        throw new GitException("ReferenceRenameSourceChanged", null, reference);
                    }
                }
                return fields[1];
            }
            return string.Empty;
        }

        private async Task<GitReferenceRenameResult> ReadReferenceRenameResultAsync(GitRepository repository, bool changed, CancellationToken cancellationToken)
        {
            try
            {
                GitRepository updated = await _repositoryService.OpenAsync(repository.RootPath, cancellationToken);
                return new GitReferenceRenameResult(updated, changed);
            }
            catch (Exception exception)
            {
                return new GitReferenceRenameResult(null, changed, exception);
            }
        }

        public async Task DeleteLocalTagAsync(GitRepository repository, GitTag tag, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(tag);
            await ValidateTagDeletionNameAsync(repository, tag.Name, cancellationToken);
            ValidateTagObjectId(tag.Name, tag.ObjectId);
            string current = await ReadLocalTagObjectIdAsync(repository, tag, cancellationToken);
            if (current.Length == 0)
            {
                throw new GitException("TagDeleteLocalMissing", null, tag.Name);
            }
            if (current != tag.ObjectId)
            {
                throw new GitException("TagDeleteLocalChanged", null, tag.Name);
            }
            GitCommandResult deleted = await _runner.RunAsync(repository.RootPath,
                new string[] { "update-ref", "--no-deref", "-d", tag.ReferenceName, tag.ObjectId }, true, cancellationToken);
            if (deleted.ExitCode == 0)
            {
                return;
            }
            current = await ReadLocalTagObjectIdAsync(repository, tag, cancellationToken);
            if (current != tag.ObjectId)
            {
                throw new GitException("TagDeleteLocalChanged", null, tag.Name);
            }
            throw new GitException("TagDeleteLocalFailed", null, tag.Name, deleted.Error.Trim());
        }

        public async Task<GitRemoteTagDeletionPreview> GetRemoteTagDeletionPreviewAsync(GitRepository repository, string tagName,
            string remoteName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            await ValidateTagDeletionNameAsync(repository, tagName, cancellationToken);
            string pushUrl = await ReadTagDeletionPushUrlAsync(repository, remoteName, cancellationToken);
            await EnsureAddressIsFinalAsync(repository, remoteName, pushUrl, cancellationToken);
            string objectId = await ReadRemoteTagObjectIdAsync(repository, remoteName, pushUrl, tagName, cancellationToken);
            return new GitRemoteTagDeletionPreview(repository.RootPath, remoteName, pushUrl, tagName, objectId);
        }

        private async Task<string> GetTagPushUrlAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(remoteName) == true)
            {
                throw new GitException("TagPushRemoteUnavailable", null, remoteName ?? string.Empty);
            }
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "remote", "get-url", "--push", "--all", "--", remoteName }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("TagPushRemoteUnavailable", null, remoteName);
            }
            string[] pushUrls = SplitLines(result.Output);
            if (pushUrls.Length == 0)
            {
                throw new GitException("TagPushRemoteUnavailable", null, remoteName);
            }
            if (pushUrls.Length > 1)
            {
                throw new GitException("TagPushMultiplePushUrls", null, remoteName);
            }
            return pushUrls[0];
        }

        public async Task<GitTagPushCandidates> GetTagPushCandidatesAsync(GitRepository repository, string remoteName, GitTag selectedTag = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            string pushUrl = await GetTagPushUrlAsync(repository, remoteName, cancellationToken);
            List<GitTag> candidates = [];
            if (selectedTag != null)
            {
                await ValidateTagDeletionNameAsync(repository, selectedTag.Name, cancellationToken);
                ValidateTagObjectId(selectedTag.Name, selectedTag.ObjectId);
                string objectId = await ReadLocalTagObjectIdAsync(repository, selectedTag, cancellationToken, "TagPushLocalReadFailed", "TagPushLocalChanged");
                if (objectId != selectedTag.ObjectId)
                {
                    throw new GitException("TagPushLocalChanged", null, selectedTag.Name);
                }
                candidates.Add(selectedTag);
            }
            else
            {
                GitCommandResult localReferences = await _runner.RunAsync(repository.RootPath, _tagPushCandidatesArguments, false, cancellationToken);
                foreach (string[] fields in ParseRows(localReferences.Output, 6))
                {
                    if (fields[0].StartsWith("refs/tags/", StringComparison.Ordinal) == false)
                    {
                        throw new GitException("ReferenceOutputInvalid", null, Array.Empty<object>());
                    }
                    string tagName = fields[0]["refs/tags/".Length..];
                    if (fields[5].Length > 0)
                    {
                        throw new GitException("TagPushLocalChanged", null, tagName);
                    }
                    ValidateTagObjectId(tagName, fields[1]);
                    string commitHash = string.Empty;
                    if (fields[2] == "commit")
                    {
                        commitHash = fields[1];
                    }
                    if (fields[4] == "commit")
                    {
                        commitHash = fields[3];
                    }
                    candidates.Add(new GitTag(tagName, commitHash, fields[1]));
                }
            }
            await EnsureAddressIsFinalAsync(repository, remoteName, pushUrl, cancellationToken);
            GitCommandResult remoteReferences = await _runner.RunAsync(repository.RootPath, new string[] { "ls-remote", "--refs", "--tags", "--", pushUrl }, true, cancellationToken);
            if (remoteReferences.ExitCode != 0)
            {
                throw new GitRemoteOperationException("TagPushCandidatesLookupFailed", RedactRemoteOutput(remoteReferences.Error.Trim(), pushUrl), remoteName);
            }
            string currentPushUrl = await GetTagPushUrlAsync(repository, remoteName, cancellationToken);
            if (currentPushUrl != pushUrl)
            {
                throw new GitException("TagPushUrlChanged", null, remoteName);
            }
            foreach (string line in SplitLines(remoteReferences.Output))
            {
                int separator = line.IndexOf('\t');
                if (separator < 0)
                {
                    throw new GitException("TagPushCandidatesLookupFailed", null, remoteName);
                }
                string referenceName = line[(separator + 1)..];
                string objectId = line[..separator];
                if (referenceName.StartsWith("refs/tags/", StringComparison.Ordinal) == false)
                {
                    throw new GitException("TagPushCandidatesLookupFailed", null, remoteName);
                }
                ValidateTagObjectId(referenceName["refs/tags/".Length..], objectId);
                if (selectedTag != null)
                {
                    if (referenceName == selectedTag.ReferenceName)
                    {
                        if (objectId == selectedTag.ObjectId)
                        {
                            throw new GitException("TagPushAlreadyPresent", null, selectedTag.Name, remoteName);
                        }
                        throw new GitException("TagPushRemoteConflict", null, selectedTag.Name, remoteName);
                    }
                }
                candidates.RemoveAll(tag => tag.ReferenceName == referenceName);
            }
            return new GitTagPushCandidates(pushUrl, candidates.OrderByDescending(tag => tag.Name, _tagNameComparer).ToArray());
        }

        public async Task<bool> PushTagAsync(GitRepository repository, GitTag tag, string remoteName, string expectedPushUrl, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(tag);
            await ValidateTagDeletionNameAsync(repository, tag.Name, cancellationToken);
            ValidateTagObjectId(tag.Name, tag.ObjectId);
            string localObjectId = await ReadLocalTagObjectIdAsync(repository, tag, cancellationToken, "TagPushLocalReadFailed", "TagPushLocalChanged");
            if (localObjectId != tag.ObjectId)
            {
                throw new GitException("TagPushLocalChanged", null, tag.Name);
            }
            string pushUrl = await GetTagPushUrlAsync(repository, remoteName, cancellationToken);
            if (pushUrl != expectedPushUrl)
            {
                throw new GitException("TagPushUrlChanged", null, remoteName);
            }
            await EnsureAddressIsFinalAsync(repository, remoteName, expectedPushUrl, cancellationToken);
            GitCommandResult lookup = await _runner.RunAsync(repository.RootPath, new string[] { "ls-remote", "--refs", "--exit-code", "--", expectedPushUrl, tag.ReferenceName }, true, cancellationToken);
            if (lookup.ExitCode != 0)
            {
                if (lookup.ExitCode != 2)
                {
                    throw new GitRemoteOperationException("TagPushLookupFailed", RedactRemoteOutput(lookup.Error.Trim(), expectedPushUrl), tag.Name, remoteName);
                }
            }
            if (lookup.ExitCode == 0)
            {
                string remoteObjectId = string.Empty;
                foreach (string line in SplitLines(lookup.Output))
                {
                    int separator = line.IndexOf('\t');
                    if (separator < 0)
                    {
                        continue;
                    }
                    if (line[(separator + 1)..] != tag.ReferenceName)
                    {
                        continue;
                    }
                    remoteObjectId = line[..separator];
                    break;
                }
                if (remoteObjectId == tag.ObjectId)
                {
                    return false;
                }
                if (remoteObjectId.Length == 0)
                {
                    throw new GitException("TagPushLookupFailed", null, tag.Name, remoteName);
                }
                throw new GitException("TagPushRemoteConflict", null, tag.Name, remoteName);
            }
            GitCommandResult pushed = await PushToAddressAsync(repository, expectedPushUrl,
                new string[] { "--no-force", "--no-mirror", "--no-tags", "--no-prune" }, tag.ObjectId + ":" + tag.ReferenceName, cancellationToken);
            if (pushed.ExitCode != 0)
            {
                throw new GitRemoteOperationException("TagPushFailed", RedactRemoteOutput(pushed.Error.Trim(), expectedPushUrl), tag.Name, remoteName);
            }
            return true;
        }

        public async Task DeleteRemoteTagAsync(GitRepository repository, GitRemoteTagDeletionPreview preview,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(preview);
            StringComparison comparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows())
            {
                comparison = StringComparison.OrdinalIgnoreCase;
            }
            if (string.Equals(Path.GetFullPath(repository.RootPath), Path.GetFullPath(preview.RepositoryRoot), comparison) == false)
            {
                throw new GitException("TagDeleteRepositoryChanged", null, Array.Empty<object>());
            }
            await ValidateTagDeletionNameAsync(repository, preview.TagName, cancellationToken);
            ValidateTagObjectId(preview.TagName, preview.ObjectId);
            string pushUrl = await ReadTagDeletionPushUrlAsync(repository, preview.RemoteName, cancellationToken);
            if (pushUrl != preview.PushUrl)
            {
                throw new GitException("TagDeleteRemoteUrlChanged", null, preview.RemoteName);
            }
            await EnsureAddressIsFinalAsync(repository, preview.RemoteName, preview.PushUrl, cancellationToken);
            string current = await ReadRemoteTagObjectIdAsync(repository, preview.RemoteName, preview.PushUrl, preview.TagName, cancellationToken);
            if (current != preview.ObjectId)
            {
                throw new GitException("TagDeleteRemoteChanged", null, preview.RemoteName, preview.TagName);
            }
            GitCommandResult deleted = await PushToAddressAsync(repository, preview.PushUrl,
                new string[] { $"--force-with-lease={preview.ReferenceName}:{preview.ObjectId}" }, $":{preview.ReferenceName}", cancellationToken);
            if (deleted.ExitCode != 0)
            {
                string error = RedactRemoteOutput(deleted.Error.Trim(), preview.PushUrl);
                throw new GitException("TagDeleteRemoteFailed", null, preview.RemoteName, preview.TagName, error);
            }
        }

        private async Task ValidateTagDeletionNameAsync(GitRepository repository, string name, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new GitException("TagDeleteInvalidName", null, name ?? string.Empty);
            }
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "check-ref-format", "refs/tags/" + name }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("TagDeleteInvalidName", null, name);
            }
        }

        private static void ValidateTagObjectId(string name, string objectId)
        {
            if (objectId == null)
            {
                throw new GitException("TagDeleteInvalidObjectId", null, name);
            }
            if (objectId.Length != 40 && objectId.Length != 64)
            {
                throw new GitException("TagDeleteInvalidObjectId", null, name);
            }
            if (objectId.All(Uri.IsHexDigit) == false)
            {
                throw new GitException("TagDeleteInvalidObjectId", null, name);
            }
        }

        private async Task<string> ReadLocalTagObjectIdAsync(GitRepository repository, GitTag tag, CancellationToken cancellationToken, string failureCode = "TagDeleteLocalFailed", string changedCode = "TagDeleteLocalChanged")
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "for-each-ref", "--format=%(refname)%00%(objectname)%00%(symref)", tag.ReferenceName }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException(failureCode, null, tag.Name, result.Error.Trim());
            }
            foreach (string line in SplitLines(result.Output))
            {
                string[] fields = line.Split('\0');
                if (fields.Length != 3)
                {
                    continue;
                }
                if (fields[0] != tag.ReferenceName)
                {
                    continue;
                }
                if (fields[2].Length > 0)
                {
                    throw new GitException(changedCode, null, tag.Name);
                }
                return fields[1];
            }
            return string.Empty;
        }

        private async Task<string> ReadTagDeletionPushUrlAsync(GitRepository repository, string remoteName, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(remoteName))
            {
                throw new GitException("TagDeleteRemoteUnavailable", null, remoteName ?? string.Empty);
            }
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "remote", "get-url", "--push", "--all", "--", remoteName }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("TagDeleteRemoteUnavailable", null, remoteName);
            }
            string[] urls = SplitLines(result.Output);
            if (urls.Length > 1)
            {
                throw new GitException("TagDeleteRemoteMultiplePushUrls", null, remoteName);
            }
            if (urls.Length == 0)
            {
                throw new GitException("TagDeleteRemoteUnavailable", null, remoteName);
            }
            return urls[0];
        }

        private async Task<string> ReadRemoteTagObjectIdAsync(GitRepository repository, string remoteName, string pushUrl,
            string tagName, CancellationToken cancellationToken)
        {
            string reference = "refs/tags/" + tagName;
            GitCommandResult result = await _runner.RunAsync(repository.RootPath,
                new string[] { "ls-remote", "--refs", "--exit-code", "--", pushUrl, reference }, true, cancellationToken);
            if (result.ExitCode == 2)
            {
                throw new GitException("TagDeleteRemoteTagMissing", null, remoteName, tagName);
            }
            if (result.ExitCode != 0)
            {
                throw new GitException("TagDeleteRemoteLookupFailed", null, remoteName, tagName, RedactRemoteOutput(result.Error.Trim(), pushUrl));
            }
            foreach (string line in SplitLines(result.Output))
            {
                int tab = line.IndexOf('\t');
                if (tab < 0)
                {
                    continue;
                }
                if (line[(tab + 1)..] != reference)
                {
                    continue;
                }
                string objectId = line[..tab];
                ValidateTagObjectId(tagName, objectId);
                return objectId;
            }
            throw new GitException("TagDeleteRemoteTagMissing", null, remoteName, tagName);
        }

        private static string RedactRemoteOutput(string output, string pushUrl)
        {
            string safe = output.Replace(pushUrl, SanitizeUrl(pushUrl), StringComparison.Ordinal);
            if (Uri.TryCreate(pushUrl, UriKind.Absolute, out Uri parsed))
            {
                if (parsed.UserInfo.Length > 0)
                {
                    safe = safe.Replace(parsed.UserInfo, "***", StringComparison.Ordinal);
                    safe = safe.Replace(Uri.UnescapeDataString(parsed.UserInfo), "***", StringComparison.Ordinal);
                }
            }
            safe = Regex.Replace(safe, @"(?i)(https?://)[^/@\s]+@", "$1***@");
            safe = Regex.Replace(safe, @"(?i)([?&](token|access_token|password|passwd|secret|key)=)[^&\s]+", "$1***");
            if (safe.Length > 1000)
            {
                safe = safe.Substring(0, 1000);
            }
            return safe;
        }

        private async Task<IReadOnlyList<GitSubmodule>> ReadSubmodulesAsync(GitRepository repository, CancellationToken cancellationToken)
        {
            string configPath = Path.Combine(repository.RootPath, ".gitmodules");
            if (File.Exists(configPath) == false)
            {
                return Array.Empty<GitSubmodule>();
            }

            GitCommandResult configResult = await _runner.RunAsync(repository.RootPath, _submoduleConfigArguments, true, cancellationToken);
            if (configResult.ExitCode == 1)
            {
                return Array.Empty<GitSubmodule>();
            }
            if (configResult.ExitCode != 0)
            {
                throw new GitException("ReferenceSubmoduleConfigUnreadable", null, configResult.Error.Trim());
            }

            Dictionary<string, string> paths = new(StringComparer.Ordinal);
            Dictionary<string, string> urls = new(StringComparer.Ordinal);
            foreach (string entry in configResult.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = entry.IndexOf('\n');
                if (separator < 0)
                {
                    throw new GitException("ReferenceSubmoduleConfigInvalid", null, Array.Empty<object>());
                }

                string key = entry[..separator];
                string value = entry[(separator + 1)..];
                const string prefix = "submodule.";
                if (key.StartsWith(prefix, StringComparison.Ordinal) == false)
                {
                    continue;
                }
                if (key.EndsWith(".path", StringComparison.Ordinal) == true)
                {
                    paths[key[prefix.Length..^5]] = value;
                }
                if (key.EndsWith(".url", StringComparison.Ordinal) == true)
                {
                    urls[key[prefix.Length..^4]] = SanitizeUrl(value);
                }
            }

            Dictionary<string, string> expected = new(StringComparer.Ordinal);
            GitCommandResult treeResult = await _runner.RunAsync(repository.RootPath, _submoduleTreeArguments, true, cancellationToken);
            if (treeResult.ExitCode == 0)
            {
                foreach (string entry in treeResult.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (entry.StartsWith("160000 commit ", StringComparison.Ordinal) == false)
                    {
                        continue;
                    }

                    int separator = entry.IndexOf('\t');
                    if (separator > 14)
                    {
                        expected[entry[(separator + 1)..]] = entry[14..separator];
                    }
                }
            }

            ArrayQueue<GitSubmodule> submodules = [];
            foreach (KeyValuePair<string, string> pair in paths.OrderBy(item => item.Value, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = pair.Value;
                string fullPath = Path.GetFullPath(Path.Combine(repository.RootPath, path));
                string relativePath = Path.GetRelativePath(repository.RootPath, fullPath);
                if (relativePath == ".." || relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    throw new GitException("ReferenceSubmoduleOutsideRepository", null, path);
                }

                string expectedCommit = string.Empty;
                if (expected.TryGetValue(path, out string commit) == true)
                {
                    expectedCommit = commit;
                }
                string currentCommit = string.Empty;
                string state = "ReferenceSubmoduleUninitialized";
                string gitMarker = Path.Combine(fullPath, ".git");
                if (File.Exists(gitMarker) == true || Directory.Exists(gitMarker) == true)
                {
                    GitCommandResult currentResult = await _runner.RunAsync(fullPath, _verifyHeadArguments, true, cancellationToken);
                    if (currentResult.ExitCode == 0)
                    {
                        currentCommit = currentResult.Output.Trim();
                        state = "ReferenceSubmoduleDifferentCommit";
                        if (expectedCommit == currentCommit)
                        {
                            state = "ReferenceSubmoduleMatchingCommit";
                        }
                    }
                    else
                    {
                        state = "ReferenceSubmoduleCheckoutUnavailable";
                    }
                }

                string url = string.Empty;
                if (urls.TryGetValue(pair.Key, out string configuredUrl) == true)
                {
                    url = configuredUrl;
                }
                submodules.Add(new GitSubmodule(path, url, expectedCommit, currentCommit, state));
            }

            return submodules.ToArray();
        }

        private static string[][] ParseRows(string output, int fieldCount)
        {
            ArrayQueue<string[]> rows = [];
            foreach (string line in SplitLines(output))
            {
                string[] fields = line.Split('\0');
                if (fields.Length != fieldCount)
                {
                    throw new GitException("ReferenceOutputInvalid", null, Array.Empty<object>());
                }

                rows.Add(fields);
            }

            return rows.ToArray();
        }

        private static string[] SplitLines(string output)
        {
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        public static string SanitizeUrl(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri parsed) == false)
            {
                return url;
            }

            if (parsed.UserInfo.Length == 0 && parsed.Query.Length == 0 && parsed.Fragment.Length == 0)
            {
                return url;
            }

            string userInfo = string.Empty;
            if (parsed.UserInfo.Length > 0)
            {
                userInfo = "***@";
            }

            return $"{parsed.Scheme}://{userInfo}{parsed.Authority}{parsed.AbsolutePath}";
        }
    }
}
