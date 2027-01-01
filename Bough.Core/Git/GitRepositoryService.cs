using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dignus.DependencyInjection.Attributes;
using Bough.Core.Conflicts;
using Bough.Core.Conflicts.Exceptions;
using Bough.Core.Conflicts.Models;
using Bough.Core.Git.Models;

namespace Bough.Core.Git
{
    [Injectable(Dignus.DependencyInjection.LifeScope.Singleton)]
    public class GitRepositoryService
    {
        private static readonly string[] _repositoryRootArguments = new string[] { "rev-parse", "--show-toplevel" };
        private static readonly string[] _stagedChangesArguments = ["--no-optional-locks", "-c", "core.fsmonitor=false", "diff", "--cached", "--quiet", "--no-ext-diff", "--no-textconv", "--no-renames", "--ita-invisible-in-index", "--diff-filter=ADMT", "--ignore-submodules=dirty", "--"];
        private static readonly string[] _currentBranchArguments = new string[] { "branch", "--show-current" };
        private static readonly string[] _conflictPathsArguments = new string[] { "diff", "--name-only", "--diff-filter=U", "-z" };
        private static readonly string[] _rebaseMergePathArguments = new string[] { "rev-parse", "--git-path", "rebase-merge" };
        private static readonly string[] _rebaseApplyPathArguments = new string[] { "rev-parse", "--git-path", "rebase-apply" };
        private static readonly string[] _continueRebaseArguments = new string[] { "-c", "core.editor=true", "rebase", "--continue" };
        private static readonly string[] _incomingRevisions = new string[] { "MERGE_HEAD", "REBASE_HEAD", "CHERRY_PICK_HEAD" };
        private readonly GitCommandRunner _runner;
        private readonly ConflictParser _parser;

        public GitRepositoryService(GitCommandRunner runner, ConflictParser parser)
        {
            _runner = runner;
            _parser = parser;
        }

        public async Task<bool> HasStagedChangesAsync(string rootPath, CancellationToken cancellationToken)
        {
            string root = Path.TrimEndingDirectorySeparator(rootPath);
            string ceilingDirectory = Path.GetDirectoryName(root) ?? root;
            // Git treats this value as a list and cannot escape a separator inside a directory name.
            if (ceilingDirectory.Contains(Path.PathSeparator) == true)
            {
                return false;
            }

            if (Path.Exists(Path.Combine(rootPath, ".git")) == false)
            {
                return false;
            }

            // Let Git use the empty tree before the first commit. Without rename detection a rename is a delete and an add.
            // Only staged additions, deletions, modifications and type changes count, never unmerged entries.
            cancellationToken.ThrowIfCancellationRequested();
            GitCommandResult result = await _runner.RunWithoutRemoteAccessAsync(rootPath, _stagedChangesArguments, cancellationToken, ceilingDirectory);
            return result.ExitCode == 1;
        }

        public async Task<GitRepository> OpenAsync(string path, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            string candidate;
            if (File.Exists(path) == true)
            {
                string parentPath = Path.GetDirectoryName(Path.GetFullPath(path));
                if (parentPath == null)
                {
                    throw new GitException("RepositorySelectedFileNoParent", null, path);
                }

                candidate = parentPath;
            }
            else
            {
                candidate = Path.GetFullPath(path);
            }

            GitCommandResult rootResult = await _runner.RunAsync(candidate, _repositoryRootArguments, false, cancellationToken);
            string root = Path.GetFullPath(rootResult.Output.Trim());
            GitCommandResult branchResult = await _runner.RunAsync(root, _currentBranchArguments, false, cancellationToken);
            string branch = branchResult.Output.Trim();

            if (branch.Length == 0)
            {
                branch = "Detached HEAD";
            }

            return new GitRepository(root, Path.GetFileName(root), branch);
        }

        public async Task<IReadOnlyList<string>> GetConflictPathsAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, _conflictPathsArguments, false, cancellationToken);

            List<string> paths = result.Output
                .Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return paths;
        }

        public async Task<GitConflictFile> LoadConflictAsync(GitRepository repository, string relativePath,
            CancellationToken cancellationToken = default)
        {
            string fullPath = ResolvePath(repository.RootPath, relativePath);
            byte[] originalBytes = await ReadConflictBytesAsync(fullPath, cancellationToken);
            bool workingFileExists = originalBytes != null;
            originalBytes ??= Array.Empty<byte>();
            bool hasUtf8Bom = originalBytes.Length >= 3 &&
                originalBytes[0] == 0xEF &&
                originalBytes[1] == 0xBB &&
                originalBytes[2] == 0xBF;
            int textOffset = 0;
            if (hasUtf8Bom == true)
            {
                textOffset = 3;
            }

            string workingText;
            try
            {
                UTF8Encoding strictEncoding = new(false, true);
                workingText = strictEncoding.GetString(originalBytes, textOffset, originalBytes.Length - textOffset);
            }
            catch (DecoderFallbackException exception)
            {
                throw new GitException("RepositoryConflictInvalidUtf8", exception, relativePath);
            }
            string gitPath = GetConflictGitPath(relativePath);
            string[] stages = await ReadConflictStagesAsync(repository, gitPath, cancellationToken);
            if (stages.Length == 0)
            {
                throw new GitException("ConflictStageNoLongerConflicted", null, relativePath);
            }
            string baseText = await ReadStageAsync(repository, stages, 1, cancellationToken);
            string oursText = await ReadStageAsync(repository, stages, 2, cancellationToken);
            string theirsText = await ReadStageAsync(repository, stages, 3, cancellationToken);

            string oursRevision = await DescribeRevisionAsync(repository, "HEAD", cancellationToken);
            string theirsRevision = await DescribeIncomingRevisionAsync(repository, cancellationToken);

            return new GitConflictFile(relativePath, workingText, baseText ?? string.Empty, oursText ?? string.Empty, theirsText ?? string.Empty, oursRevision, theirsRevision,
                Convert.ToHexString(SHA256.HashData(originalBytes)), hasUtf8Bom, stages, oursText != null, theirsText != null, workingFileExists);
        }

        public async Task<bool> IsRebaseInProgressAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            GitCommandResult mergePathResult = await _runner.RunAsync(repository.RootPath, _rebaseMergePathArguments, false, cancellationToken);
            string mergePath = Path.GetFullPath(Path.Combine(repository.RootPath, mergePathResult.Output.Trim()));
            if (Directory.Exists(mergePath))
            {
                return true;
            }

            GitCommandResult applyPathResult = await _runner.RunAsync(repository.RootPath, _rebaseApplyPathArguments, false, cancellationToken);
            string applyPath = Path.GetFullPath(Path.Combine(repository.RootPath, applyPathResult.Output.Trim()));
            return Directory.Exists(applyPath);
        }

        public async Task<GitCommandResult> ContinueRebaseAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            GitRepository current = await OpenAsync(repository.RootPath, cancellationToken);
            StringComparison pathComparison = StringComparison.Ordinal;
            if (OperatingSystem.IsWindows())
            {
                pathComparison = StringComparison.OrdinalIgnoreCase;
            }
            if (string.Equals(current.RootPath, repository.RootPath, pathComparison) == false)
            {
                throw new GitException("RebaseRepositoryChanged", null, repository.RootPath);
            }

            bool isRebaseInProgress = await IsRebaseInProgressAsync(current, cancellationToken);
            if (isRebaseInProgress == false)
            {
                throw new GitException("RebaseNoLongerInProgress", null, Array.Empty<object>());
            }

            IReadOnlyList<string> conflicts = await GetConflictPathsAsync(current, cancellationToken);
            if (conflicts.Count > 0)
            {
                throw new GitException("RebaseUnresolvedConflicts", null, conflicts.Count);
            }

            return await _runner.RunAsync(current.RootPath, _continueRebaseArguments, true, cancellationToken);
        }

        public Task<GitConflictStageResult> SaveAndStageAsync(GitRepository repository, GitConflictFile conflict,
            string resolvedText, CancellationToken cancellationToken = default)
        {
            return SaveAndStageAsync(repository, conflict, resolvedText, false, cancellationToken);
        }

        public async Task<GitConflictStageResult> SaveAndStageAsync(GitRepository repository, GitConflictFile conflict,
            string resolvedText, bool deleteFile, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string fullPath = ResolvePath(repository.RootPath, conflict.RelativePath);
            string gitPath = GetConflictGitPath(conflict.RelativePath);
            GitConflictStageOutcome indexOutcome = await CompareConflictStagesAsync(repository, conflict, gitPath, cancellationToken);
            if (indexOutcome != GitConflictStageOutcome.Succeeded)
            {
                return new GitConflictStageResult(indexOutcome);
            }

            if (await IsConflictFileUnchangedAsync(fullPath, conflict, cancellationToken) == false)
            {
                return new GitConflictStageResult(GitConflictStageOutcome.FileChanged);
            }

            ConflictDocument document;
            try
            {
                // Only leftover conflict markers matter here, so these names are never shown.
                document = await Task.Run(() => _parser.Parse(resolvedText, "ours", "theirs"), cancellationToken);
            }
            catch (ConflictParseException exception)
            {
                return new GitConflictStageResult(GitConflictStageOutcome.IncompleteMarkers, exception);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (document.Hunks.Count > 0)
            {
                return new GitConflictStageResult(GitConflictStageOutcome.UnresolvedMarkers);
            }

            indexOutcome = await CompareConflictStagesAsync(repository, conflict, gitPath, cancellationToken);
            if (indexOutcome != GitConflictStageOutcome.Succeeded)
            {
                return new GitConflictStageResult(indexOutcome);
            }
            if (await IsConflictFileUnchangedAsync(fullPath, conflict, cancellationToken) == false)
            {
                return new GitConflictStageResult(GitConflictStageOutcome.FileChanged);
            }
            cancellationToken.ThrowIfCancellationRequested();

            if (deleteFile)
            {
                File.Delete(fullPath);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                UTF8Encoding encoding = new(conflict.HasUtf8Bom, true);
                await File.WriteAllTextAsync(fullPath, resolvedText, encoding, cancellationToken);
            }
            try
            {
                if (Directory.Exists(fullPath))
                {
                    throw new GitException("RepositoryConflictFileChanged", null, conflict.RelativePath);
                }
                await _runner.RunAsync(repository.RootPath, new string[] { "add", "--", ":(literal)" + gitPath }, false, cancellationToken);
            }
            catch (Exception exception)
            {
                if (deleteFile)
                {
                    return new GitConflictStageResult(GitConflictStageOutcome.DeletedNotStaged, exception);
                }
                return new GitConflictStageResult(GitConflictStageOutcome.SavedNotStaged, exception);
            }
            return new GitConflictStageResult(GitConflictStageOutcome.Succeeded);
        }

        private async Task<GitConflictStageOutcome> CompareConflictStagesAsync(GitRepository repository, GitConflictFile conflict, string gitPath, CancellationToken cancellationToken)
        {
            string[] currentStages = await ReadConflictStagesAsync(repository, gitPath, cancellationToken);
            if (currentStages.Length == 0)
            {
                return GitConflictStageOutcome.NoLongerConflicted;
            }
            if (currentStages.SequenceEqual(conflict.IndexStages, StringComparer.Ordinal) == false)
            {
                return GitConflictStageOutcome.IndexChanged;
            }
            return GitConflictStageOutcome.Succeeded;
        }

        private async Task<string[]> ReadConflictStagesAsync(GitRepository repository, string gitPath, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "ls-files", "--unmerged", "-z", "--", ":(literal)" + gitPath }, false, cancellationToken);
            List<string> stages = new();
            foreach (string entry in result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = entry.IndexOf('\t');
                if (separator < 0)
                {
                    throw new GitException("ConflictStageUnavailable", null, Array.Empty<object>());
                }
                if (string.Equals(entry[(separator + 1)..], gitPath, StringComparison.Ordinal) == false)
                {
                    continue;
                }
                stages.Add(entry[..separator]);
            }
            stages.Sort(StringComparer.Ordinal);
            return stages.ToArray();
        }

        private async Task<string> ReadStageAsync(GitRepository repository, string[] stages, int stage, CancellationToken cancellationToken)
        {
            foreach (string metadata in stages)
            {
                string[] fields = metadata.Split(' ');
                if (fields.Length != 3)
                {
                    throw new GitException("ConflictStageUnavailable", null, Array.Empty<object>());
                }
                if (int.TryParse(fields[2], out int entryStage) == false)
                {
                    throw new GitException("ConflictStageUnavailable", null, Array.Empty<object>());
                }
                if (entryStage != stage)
                {
                    continue;
                }
                GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "cat-file", "blob", fields[1] }, false, cancellationToken);
                return result.Output;
            }
            return null;
        }

        private static string GetConflictGitPath(string relativePath)
        {
            if (OperatingSystem.IsWindows() == true)
            {
                return relativePath.Replace('\\', '/');
            }
            return relativePath;
        }

        private static async Task<byte[]> ReadConflictBytesAsync(string fullPath, CancellationToken cancellationToken)
        {
            try
            {
                return await File.ReadAllBytesAsync(fullPath, cancellationToken);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        private static async Task<bool> IsConflictFileUnchangedAsync(string fullPath, GitConflictFile conflict,
            CancellationToken cancellationToken)
        {
            byte[] currentBytes = await ReadConflictBytesAsync(fullPath, cancellationToken);
            if (currentBytes == null)
            {
                return conflict.WorkingFileExists == false;
            }
            if (conflict.WorkingFileExists == false)
            {
                return false;
            }
            return Convert.ToHexString(SHA256.HashData(currentBytes)) == conflict.OriginalContentHash;
        }

        // Null when no operation names the incoming commit, so the text comes from the index only.
        private async Task<string> DescribeIncomingRevisionAsync(GitRepository repository, CancellationToken cancellationToken)
        {
            foreach (string revision in _incomingRevisions)
            {
                GitCommandResult verifyResult = await _runner.RunQueryAsync(repository.RootPath, new string[] { "rev-parse", "--verify", "--quiet", revision }, cancellationToken);

                if (verifyResult.ExitCode == 0)
                {
                    return await DescribeRevisionAsync(repository, revision, cancellationToken);
                }
            }

            return null;
        }

        private async Task<string> DescribeRevisionAsync(GitRepository repository, string revision, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "show", "-s", "--format=%h%x09%s", revision }, true, cancellationToken);
            return result.Output.Trim().Replace('\t', ' ');
        }

        private static string ResolvePath(string repositoryRoot, string relativePath)
        {
            if (Path.IsPathRooted(relativePath) == true)
            {
                throw new GitException("RepositoryRelativePathRequired", null, relativePath);
            }

            string root = Path.GetFullPath(repositoryRoot);
            string fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
            string relative = Path.GetRelativePath(root, fullPath);

            if (relative == "..")
            {
                throw new GitException("RepositoryPathOutsideRoot", null, relativePath);
            }

            string parentPrefix = $"..{Path.DirectorySeparatorChar}";
            if (relative.StartsWith(parentPrefix, StringComparison.Ordinal) == true)
            {
                throw new GitException("RepositoryPathOutsideRoot", null, relativePath);
            }

            return fullPath;
        }
    }
}
