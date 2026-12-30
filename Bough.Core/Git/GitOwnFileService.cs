using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bough.Core.Git.Models;
using Bough.Core.Internals;

namespace Bough.Core.Git
{
    // Git writes over ignored files without telling it, so these checks find the files that only the user has.
    public class GitOwnFileService
    {
        private const int _maximumNamedFiles = 20;
        private static readonly string[] _headArguments = new string[] { "rev-parse", "--verify", "--quiet", "HEAD^{commit}" };
        private readonly GitCommandRunner _runner;

        public GitOwnFileService(GitCommandRunner runner)
        {
            _runner = runner;
        }

        // The option keeps a file that appears after the check.
        public async Task SwitchAsync(GitRepository repository, IReadOnlyList<string> options, string targetRevision, CancellationToken cancellationToken)
        {
            GitCommandResult head = await _runner.RunQueryAsync(repository.RootPath, _headArguments, cancellationToken);
            string[] writtenFiles = await ReadCheckedOutFilesAsync(repository, head.Output.Trim(), targetRevision, cancellationToken);
            string[] ownPaths = await FindOverwrittenAsync(repository, writtenFiles, cancellationToken);
            if (ownPaths.Length > 0)
            {
                throw new GitException("ReferenceSwitchFileExists", null, FormatFiles(ownPaths));
            }

            string[] arguments = ["switch", "--no-overwrite-ignore", .. options];
            await _runner.RunAsync(repository.RootPath, arguments, false, cancellationToken);
        }

        public async Task<string[]> FindOverwrittenByPullAsync(GitRepository repository, string headHash, string incomingHash, GitPullStrategy strategy, CancellationToken cancellationToken)
        {
            string[] writtenFiles = await ReadPulledFilesAsync(repository, headHash, incomingHash, strategy, cancellationToken);
            return await FindOverwrittenAsync(repository, writtenFiles, cancellationToken);
        }

        public async Task<string[]> FindOverwrittenByRevertAsync(GitRepository repository, string headHash, string targetHash, string parentHash, CancellationToken cancellationToken)
        {
            string[] options = new string[] { $"--merge-base={targetHash}" };
            string[] writtenFiles = await ReadMergedFilesAsync(repository, headHash, targetHash, parentHash, options, cancellationToken);
            return await FindOverwrittenAsync(repository, writtenFiles, cancellationToken);
        }

        private async Task<string[]> ReadPulledFilesAsync(GitRepository repository, string headHash, string incomingHash, GitPullStrategy strategy, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(headHash) == true)
            {
                return await ReadCheckedOutFilesAsync(repository, headHash, incomingHash, cancellationToken);
            }

            // The code is 1 when there is no common commit. Any other failure leaves unknown what the pull would write.
            GitCommandResult baseResult = await _runner.RunAsync(repository.RootPath, new string[] { "merge-base", headHash, incomingHash }, true, cancellationToken);
            if (baseResult.ExitCode != 0 && baseResult.ExitCode != 1)
            {
                throw new GitException("CommitAncestryCheckFailed", null, baseResult.Error.Trim());
            }
            string mergeBase = baseResult.Output.Trim();
            if (mergeBase == headHash)
            {
                return await ReadCheckedOutFilesAsync(repository, headHash, incomingHash, cancellationToken);
            }
            if (strategy == GitPullStrategy.Rebase)
            {
                return await ReadRebasedFilesAsync(repository, headHash, mergeBase, incomingHash, cancellationToken);
            }

            // Git itself refuses to fast-forward here, and to merge without a common commit.
            if (strategy == GitPullStrategy.FastForwardOnly)
            {
                return Array.Empty<string>();
            }
            if (mergeBase.Length == 0)
            {
                return Array.Empty<string>();
            }
            if (mergeBase == incomingHash)
            {
                return Array.Empty<string>();
            }
            return await ReadMergedFilesAsync(repository, headHash, mergeBase, incomingHash, Array.Empty<string>(), cancellationToken);
        }

        // A rebase first checks out the incoming commit and then writes the files of each local commit again.
        // Each of these can also remove a file that a later local commit stopped tracking.
        private async Task<string[]> ReadRebasedFilesAsync(GitRepository repository, string headHash, string mergeBase, string incomingHash, CancellationToken cancellationToken)
        {
            string localCommits = $"{incomingHash}..{headHash}";
            if (mergeBase == incomingHash)
            {
                // Git leaves the branch as it is unless it has a merge to take apart.
                GitCommandResult merges = await _runner.RunAsync(repository.RootPath, new string[] { "rev-list", "--merges", "--max-count=1", localCommits }, false, cancellationToken);
                if (merges.Output.Trim().Length == 0)
                {
                    return Array.Empty<string>();
                }
            }

            string[] checkedOutFiles = await ReadChangedFilesAsync(repository, headHash, incomingHash, cancellationToken);
            string[] arguments = new string[] { "log", "--format=", "--no-show-signature", "--name-only", "--no-renames", "--diff-filter=d", "--ignore-submodules=all", "-z", localCommits, "--" };
            string[] reappliedFiles = await ReadNamesAsync(repository, arguments, cancellationToken);
            return checkedOutFiles.Union(reappliedFiles).ToArray();
        }

        // Reads the result of a merge in advance, so a file that only moved to another name on this branch does not count.
        private async Task<string[]> ReadMergedFilesAsync(GitRepository repository, string headHash, string mergeBase, string otherHash, IReadOnlyList<string> options, CancellationToken cancellationToken)
        {
            string[] arguments = ["merge-tree", "--write-tree", "--no-messages", "-z", .. options, headHash, otherHash];
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, arguments, true, cancellationToken);

            // The code is 1 for a merge with conflicts. An older Git does not know the command, so every file that the other side changed counts there.
            if (result.ExitCode != 0 && result.ExitCode != 1)
            {
                return await ReadChangedFilesAsync(repository, mergeBase, otherHash, cancellationToken);
            }
            string mergedTree = result.Output.Split('\0')[0];
            return await ReadChangedFilesAsync(repository, headHash, mergedTree, cancellationToken);
        }

        private Task<string[]> ReadCheckedOutFilesAsync(GitRepository repository, string headHash, string targetRevision, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(headHash) == false)
            {
                return ReadChangedFilesAsync(repository, headHash, targetRevision, cancellationToken);
            }

            // A new repository has no commit yet, so every file of the target that is not in the index is new.
            string[] arguments = new string[] { "diff", "--cached", "--name-only", "--no-renames", "--diff-filter=D", "--ignore-submodules=all", "-z", targetRevision, "--" };
            return ReadNamesAsync(repository, arguments, cancellationToken);
        }

        private Task<string[]> ReadChangedFilesAsync(GitRepository repository, string from, string to, CancellationToken cancellationToken)
        {
            string[] arguments = new string[] { "diff", "--name-only", "--no-renames", "--diff-filter=d", "--ignore-submodules=all", "-z", from, to, "--" };
            return ReadNamesAsync(repository, arguments, cancellationToken);
        }

        private async Task<string[]> ReadNamesAsync(GitRepository repository, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, arguments, false, cancellationToken);
            return result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }

        private async Task<string[]> FindOverwrittenAsync(GitRepository repository, IReadOnlyList<string> writtenFiles, CancellationToken cancellationToken)
        {
            if (writtenFiles.Count == 0)
            {
                return Array.Empty<string>();
            }

            Task<string[]> trackedFilesRead = ReadNamesAsync(repository, new string[] { "ls-files", "-z" }, cancellationToken);
            Task<StringComparer> pathComparerRead = ReadPathComparerAsync(repository, cancellationToken);
            await Task.WhenAll(trackedFilesRead, pathComparerRead);
            string[] trackedFiles = await trackedFilesRead;
            StringComparer pathComparer = await pathComparerRead;

            // The search goes through the files on the disk, so it does not run on the calling thread.
            return await Task.Run(() => new OccupiedPathFinder(repository.RootPath, new HashSet<string>(trackedFiles, pathComparer)).FindOwnPaths(writtenFiles), cancellationToken);
        }

        // Git keeps in this setting whether the file system of the repository tells upper and lower case apart.
        public async Task<StringComparer> ReadPathComparerAsync(GitRepository repository, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "config", "--type=bool", "--default=false", "--get", "core.ignorecase" }, false, cancellationToken);
            if (result.Output.Trim() == "true")
            {
                return StringComparer.OrdinalIgnoreCase;
            }

            return StringComparer.Ordinal;
        }

        public static string FormatFiles(IReadOnlyList<string> files)
        {
            string names = string.Join(", ", files.Take(_maximumNamedFiles));
            if (files.Count > _maximumNamedFiles)
            {
                return $"{names}, … +{files.Count - _maximumNamedFiles}";
            }

            return names;
        }
    }
}
