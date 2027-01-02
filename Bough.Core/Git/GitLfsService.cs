using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Bough.Core.Git.Models;

namespace Bough.Core.Git
{
    // Finds files that GitHub does not accept and puts files into Git LFS.
    public class GitLfsService
    {
        internal const string AttributesFileName = ".gitattributes";
        // GitHub stops a push when a file in it is larger than 100 MiB.
        private const long _gitHubFileLimit = 100 * 1024 * 1024;
        private const string _gitHubAddressPattern = @"^(?:[a-z+]+://)?(?:[^@/\s]+@)?(?:ssh\.)?github\.com(?::\d+)?[:/]";
        private const int _fileBatchSize = 100;
        private static readonly string[] _versionArguments = new string[] { "lfs", "version" };
        private static readonly string[] _filterArguments = new string[] { "config", "--get", "filter.lfs.clean" };
        private static readonly string[] _updateHooksArguments = new string[] { "lfs", "update" };
        private static readonly string[] _installArguments = new string[] { "lfs", "install", "--local" };
        private static readonly string[] _filterAttributeArguments = new string[] { "check-attr", "-z", "--stdin", "filter" };
        private static readonly string[] _trackedChangesArguments = new string[] { "--no-optional-locks", "status", "--porcelain=v1", "-z", "--untracked-files=no", "--ignore-submodules=dirty" };
        private static readonly string[] _trackedAttributesArguments = new string[] { "ls-files", "-z", "--", AttributesFileName };
        private readonly GitCommandRunner _runner;

        public GitLfsService(GitCommandRunner runner)
        {
            _runner = runner;
        }

        // Lists the files of the commits that the remote does not have yet. Empty when the addresses are not on GitHub.
        // Also empty when Git cannot read them, because the push then reports the problem itself.
        public async Task<IReadOnlyList<GitLargeFileCandidate>> FindRejectedFilesAsync(string root, string commit, string remote, string pushAddresses, CancellationToken cancellationToken)
        {
            if (Regex.IsMatch(pushAddresses, _gitHubAddressPattern, RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant) == false)
            {
                return [];
            }

            string references = "--remotes=" + remote;
            HashSet<string> blobs = await FindLargeBlobsAsync(root, commit, references, cancellationToken);
            if (blobs.Count == 0)
            {
                return [];
            }

            Dictionary<string, long> sizes = new(StringComparer.Ordinal);
            foreach (string blob in blobs)
            {
                GitCommandResult size = await _runner.RunWithoutRemoteAccessAsync(root, ["cat-file", "-s", blob], cancellationToken);
                if (long.TryParse(size.Output.Trim(), out long length) == false)
                {
                    continue;
                }
                sizes[blob] = length;
            }

            // One file can be at several paths, and every path needs its own rule.
            GitCommandResult changes = await _runner.RunWithoutRemoteAccessAsync(root, ["-c", "log.showRoot=true", "log", "--raw", "-r", "-m", "--no-renames", "--no-abbrev", "-z", "--format=", "--diff-filter=AMT", commit, "--not", references], cancellationToken);
            SortedDictionary<string, long> files = new(StringComparer.Ordinal);
            string[] fields = changes.Output.Split('\0');
            for (int index = 0; index + 1 < fields.Length; index++)
            {
                string change = fields[index].TrimStart('\n');
                if (change.StartsWith(':') == false)
                {
                    continue;
                }
                index++;
                string blob = change.Split(' ')[3];
                if (sizes.TryGetValue(blob, out long bytes) == false)
                {
                    continue;
                }
                files[fields[index]] = Math.Max(bytes, files.GetValueOrDefault(fields[index]));
            }
            return files.Select(file => new GitLargeFileCandidate(file.Key, file.Value)).ToArray();
        }

        private async Task<HashSet<string>> FindLargeBlobsAsync(string root, string commit, string excludedReferences, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunWithoutRemoteAccessAsync(root, ["rev-list", "--quiet", "--objects", $"--filter=blob:limit={_gitHubFileLimit + 1}", "--filter-print-omitted", commit, "--not", excludedReferences], cancellationToken);
            HashSet<string> blobs = new(StringComparer.Ordinal);
            if (result.ExitCode != 0)
            {
                return blobs;
            }
            foreach (string row in result.Output.Split('\n', StringSplitOptions.TrimEntries))
            {
                if (row.StartsWith('~'))
                {
                    blobs.Add(row[1..]);
                }
            }
            return blobs;
        }

        // Makes the unsent commits of the current branch again with the files in Git LFS. Their hashes change.
        // Returns the commit that replaces the given one. Empty when Git LFS worked on other commits, because the branch changed just before.
        public async Task<string> ConvertUnsentFilesAsync(string root, string commit, string remote, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            // Git LFS replaces the files in the working folder after it made the commits.
            GitCommandResult changes = await _runner.RunAsync(root, _trackedChangesArguments, false, cancellationToken);
            if (changes.Output.Length > 0)
            {
                throw new GitException("LfsConvertUncommittedChanges", null, changes.Output.Split('\0')[0][3..]);
            }
            if (File.Exists(Path.Combine(root, AttributesFileName)) == true)
            {
                GitCommandResult tracked = await _runner.RunAsync(root, _trackedAttributesArguments, false, cancellationToken);
                if (tracked.Output.Length == 0)
                {
                    throw new GitException("LfsConvertUncommittedChanges", null, AttributesFileName);
                }
            }

            // Git LFS leaves commits that are on any remote as they are, so a file in them would still be too large.
            HashSet<string> rejected = await FindLargeBlobsAsync(root, commit, "--remotes=" + remote, cancellationToken);
            HashSet<string> convertible = await FindLargeBlobsAsync(root, commit, "--remotes", cancellationToken);
            if (convertible.SetEquals(rejected) == false)
            {
                throw new GitException("LfsConvertAlreadySent", null, Array.Empty<object>());
            }

            await PrepareRepositoryAsync(root, cancellationToken);
            // The message of this check names commands that need the step above.
            await VerifyOnlyTheseFilesMatchAsync(root, commit, files, cancellationToken);
            foreach (GitLargeFileCandidate file in files)
            {
                VerifyReplaceable(root, file.Path);
            }
            cancellationToken.ThrowIfCancellationRequested();
            string commitMap = Path.Combine(Path.GetTempPath(), "bough-lfs-" + Guid.NewGuid().ToString("N"));
            try
            {
                // A stop after the new commits are in place would leave wrong files in the working folder, so these two steps always end.
                string paths = string.Join(',', files.Select(file => "/" + CreateListPattern(file.Path)));
                GitCommandResult result = await _runner.RunAsync(root, ["-c", "submodule.recurse=false", "lfs", "migrate", "import", "--yes", "--skip-fetch", "--object-map=" + commitMap, "--include=" + paths], true, CancellationToken.None);
                if (result.ExitCode != 0)
                {
                    throw new GitRemoteOperationException("LfsConvertFailed", (result.Output + result.Error).Trim());
                }
                await RestoreFilesAsync(root, files);
                return FindNewCommit(commitMap, commit);
            }
            finally
            {
                DeleteCommitMap(commitMap);
            }
        }

        // The step before leaves small text files in place of the real ones. Other files can be small on purpose, so they stay as they are.
        private async Task RestoreFilesAsync(string root, IReadOnlyList<GitLargeFileCandidate> files)
        {
            foreach (GitLargeFileCandidate[] batch in files.Chunk(_fileBatchSize))
            {
                // Without the slash, files with the same name in other folders would match too.
                GitCommandResult result = await _runner.RunAsync(root, ["lfs", "checkout", "--", .. batch.Select(file => "/" + CreatePattern(file.Path))], true, CancellationToken.None);
                if (result.ExitCode != 0)
                {
                    throw new GitRemoteOperationException("LfsRestoreFailed", (result.Output + result.Error).Trim());
                }
            }
        }

        // Each row has the hash of a commit before and after.
        private static string FindNewCommit(string commitMap, string commit)
        {
            if (File.Exists(commitMap) == false)
            {
                return string.Empty;
            }
            foreach (string row in File.ReadLines(commitMap))
            {
                string[] hashes = row.Split(',', StringSplitOptions.TrimEntries);
                if (hashes[0] == commit)
                {
                    return hashes[^1];
                }
            }
            return string.Empty;
        }

        private static void DeleteCommitMap(string commitMap)
        {
            try
            {
                File.Delete(commitMap);
            }
            catch (IOException)
            {
                // The commits are already new, so a small file left in the temporary folder must not stop the push.
            }
            catch (UnauthorizedAccessException)
            {
                // The same as above.
            }
        }

        // Brackets make these characters stand for themselves. A backslash cannot be written that way, so any one character stands for it.
        private static string CreatePattern(string path)
        {
            return Regex.Replace(path, @"[*?\[]", "[$0]").Replace('\\', '?');
        }

        // A comma separates the paths in a list, so any one character stands for it as well.
        private static string CreateListPattern(string path)
        {
            return CreatePattern(path).Replace(',', '?');
        }

        // Stops when a path that cannot be written exactly also matches another file in these commits, because that file would move too.
        private async Task VerifyOnlyTheseFilesMatchAsync(string root, string commit, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            string[] patterns = files.Where(file => file.Path.IndexOfAny([',', '\\']) >= 0).Select(file => ":(glob,icase)" + CreateListPattern(file.Path)).ToArray();
            if (patterns.Length == 0)
            {
                return;
            }

            // Git LFS reads all files of each commit, not only the files that the commit changed.
            GitCommandResult present = await _runner.RunAsync(root, ["ls-files", "-z", "--", .. patterns], false, cancellationToken);
            GitCommandResult changed = await _runner.RunAsync(root, ["-c", "log.showRoot=true", "log", "-m", "--no-renames", "--name-only", "-z", "--format=", commit, "--not", "--remotes", "--", .. patterns], false, cancellationToken);
            HashSet<string> others = (present.Output + changed.Output).Split('\0').Select(path => path.TrimStart('\n')).ToHashSet(StringComparer.Ordinal);
            others.Remove(string.Empty);
            others.ExceptWith(files.Select(file => file.Path));
            if (others.Count > 0)
            {
                throw new GitException("LfsConvertOtherFilesMatch", null, string.Join(", ", others));
            }
        }

        // A file that another program holds open, such as a tool that runs, would stop Git after the commits are already new.
        private static void VerifyReplaceable(string root, string path)
        {
            string fullPath = Path.Combine(root, path);
            if (File.Exists(fullPath) == false)
            {
                return;
            }
            if (File.GetAttributes(fullPath).HasFlag(FileAttributes.ReadOnly) == true)
            {
                return;
            }
            try
            {
                using FileStream stream = new(fullPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException exception)
            {
                throw new GitException("LfsConvertFileInUse", exception, path);
            }
        }

        // Writes a rule for each path into the .gitattributes file of the repository.
        public async Task TrackFilesAsync(string root, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            await PrepareRepositoryAsync(root, cancellationToken);
            foreach (GitLargeFileCandidate[] batch in files.Chunk(_fileBatchSize))
            {
                // Without the slash, the rule would also apply to files with the same name in other folders.
                await _runner.RunAsync(root, ["lfs", "track", "--filename", "--", .. batch.Select(file => "/" + file.Path)], false, cancellationToken);
            }
        }

        // Leaves out the files that a commit already stores in Git LFS.
        public async Task<IReadOnlyList<GitLargeFileCandidate>> FindFilesOutsideLfsAsync(string root, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            if (files.Count == 0)
            {
                return files;
            }
            if (await HasFilterAsync(root, cancellationToken) == false)
            {
                return files;
            }

            string input = string.Concat(files.Select(file => file.Path + "\0"));
            GitCommandResult result = await _runner.RunWithInputAsync(root, _filterAttributeArguments, input, cancellationToken);
            HashSet<string> stored = new(StringComparer.Ordinal);
            // Each answer is the path, the name of the attribute and its value.
            foreach (string[] answer in result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Chunk(3))
            {
                if (answer[^1] == "lfs")
                {
                    stored.Add(answer[0]);
                }
            }
            return files.Where(file => stored.Contains(file.Path) == false).ToArray();
        }

        private async Task PrepareRepositoryAsync(string root, CancellationToken cancellationToken)
        {
            GitCommandResult version = await _runner.RunAsync(root, _versionArguments, true, cancellationToken);
            if (version.ExitCode != 0)
            {
                throw new GitException("LfsNotInstalled", null, Array.Empty<object>());
            }

            // The hooks send the files with each push, also when another program pushes.
            string[] arguments = _updateHooksArguments;
            if (await HasFilterAsync(root, cancellationToken) == false)
            {
                arguments = _installArguments;
            }
            GitCommandResult result = await _runner.RunAsync(root, arguments, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("LfsSetupFailed", null, (result.Output + result.Error).Trim());
            }
        }

        private async Task<bool> HasFilterAsync(string root, CancellationToken cancellationToken)
        {
            GitCommandResult filter = await _runner.RunQueryAsync(root, _filterArguments, cancellationToken);
            return filter.Output.Trim().Length > 0;
        }
    }
}
