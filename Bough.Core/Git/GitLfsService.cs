using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
        // Git LFS reads no more than this to tell a pointer from a file.
        private const int _pointerSizeLimit = 1024;
        private const string _pointerPattern = @"\Aversion https://git-lfs\.github\.com/spec/v1\n(?:ext-\d+-[^\n]+\n)*oid sha256:(?<hash>[0-9a-f]{64})\nsize (?<size>\d+)\n?\z";
        private const int _fileBatchSize = 100;
        private const int _indexAttemptCount = 15;
        private const int _indexRetryMilliseconds = 200;
        private static readonly string[] _versionArguments = new string[] { "lfs", "version" };
        private static readonly string[] _filterArguments = new string[] { "config", "--get", "filter.lfs.clean" };
        private static readonly string[] _updateHooksArguments = new string[] { "lfs", "update" };
        private static readonly string[] _installArguments = new string[] { "lfs", "install", "--local" };
        private static readonly string[] _filterAttributeArguments = new string[] { "check-attr", "-z", "--stdin", "filter" };
        private static readonly string[] _trackedChangesArguments = new string[] { "--no-optional-locks", "status", "--porcelain=v1", "-z", "--untracked-files=no", "--ignore-submodules=dirty" };
        private static readonly string[] _trackedAttributesArguments = new string[] { "ls-files", "-z", "--", AttributesFileName };
        private static readonly string[] _locationArguments = new string[] { "rev-parse", "--path-format=absolute", "--git-common-dir", "--git-path", "objects", "--git-path", "shallow", "--show-object-format" };
        private static readonly string[] _referenceArguments = new string[] { "for-each-ref", "--format=%(objectname) %(*objectname) %(refname) %(worktreepath)", "refs/heads", "refs/tags" };
        private static readonly string[] _storageArguments = new string[] { "config", "--get", "--type=path", "lfs.storage" };
        private static readonly string[] _headArguments = new string[] { "rev-parse", "HEAD", "--symbolic-full-name", "HEAD" };
        private static readonly string[] _writeAttributesArguments = new string[] { "checkout-index", "-f", "-q", "--", AttributesFileName };
        private static readonly string[] _refreshIndexArguments = new string[] { "update-index", "-q", "--refresh" };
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

        // Makes the unsent commits of the branch again with the files in Git LFS, and returns the one that replaces the given commit.
        // In the repository itself, Git LFS would write the whole folder again and lose what was saved meanwhile. So it works in a
        // scratch repository that borrows the objects, and nothing changes here before the branch moves to the new commits.
        public async Task<string> ConvertUnsentFilesAsync(string root, string branch, string commit, string remote, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            GitCommandResult changes = await _runner.RunAsync(root, _trackedChangesArguments, false, cancellationToken);
            if (changes.Output.Length > 0)
            {
                throw new GitException("LfsConvertUncommittedChanges", null, changes.Output.Split('\0')[0][3..]);
            }
            await VerifyAttributesFileAsync(root, commit, cancellationToken);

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

            string[] locations = (await _runner.RunAsync(root, _locationArguments, false, cancellationToken)).Output.Split('\n', StringSplitOptions.TrimEntries);
            string storage = await FindStorageAsync(root, locations[0], cancellationToken);
            string scratch = Path.Combine(locations[0], "bough-lfs-" + Guid.NewGuid().ToString("N"));
            try
            {
                string branchReference = "refs/heads/" + branch;
                GitCommandResult unsent = await _runner.RunAsync(root, ["rev-list", "--boundary", commit, "--not", "--remotes"], false, cancellationToken);
                string[] commits = unsent.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                // Rows with a dash are the last commits that a remote already has.
                string[] sentCommits = commits.Where(row => row.StartsWith('-')).Select(row => row[1..]).ToArray();
                Dictionary<string, string> references = await FindReferencesAsync(root, branchReference, commits.ToHashSet(StringComparer.Ordinal), cancellationToken);
                if (references.GetValueOrDefault(branchReference) != commit)
                {
                    throw new GitException("LfsConvertBranchChanged", null, Array.Empty<object>());
                }
                await CreateScratchRepositoryAsync(root, scratch, locations, references, cancellationToken);
                string output = await MakeCommitsAsync(scratch, storage, branchReference, sentCommits, files, cancellationToken);
                Dictionary<string, string> newReferences = await ReadNewReferencesAsync(scratch, references, cancellationToken);
                if (newReferences.TryGetValue(branchReference, out string newCommit) == false)
                {
                    throw new GitRemoteOperationException("LfsConvertFailed", output);
                }

                string newObjects = string.Join('\n', newReferences.Values.Concat(sentCommits.Select(hash => "^" + hash)));
                await _runner.RunWithInputAsync(scratch, ["--git-dir=" + scratch, "pack-objects", "-q", "--revs", "--local", Path.Combine(locations[1], "pack", "pack")], newObjects, cancellationToken);
                await VerifyUnchangedAsync(root, branchReference, commit, cancellationToken);
                await StageNewFilesAsync(root, branchReference, commit, newCommit, files, cancellationToken);
                try
                {
                    await VerifyUnchangedAsync(root, branchReference, commit, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    await MoveReferencesAsync(root, branchReference, references, newReferences);
                }
                catch (Exception exception)
                {
                    GitException stagedFilesError = await RestoreStagedFilesAsync(root, storage, commit, newCommit, files, exception);
                    if (stagedFilesError != null)
                    {
                        throw stagedFilesError;
                    }
                    throw;
                }
                await WriteAttributesFileAsync(root);
                return newCommit;
            }
            finally
            {
                DeleteScratchRepository(scratch);
            }
        }

        // Another program can commit, switch the branch or write the rules while the commits are made.
        private async Task VerifyUnchangedAsync(string root, string branchReference, string commit, CancellationToken cancellationToken)
        {
            GitCommandResult head = await _runner.RunAsync(root, _headArguments, true, cancellationToken);
            if (head.Output.Trim() != commit + "\n" + branchReference)
            {
                throw new GitException("LfsConvertBranchChanged", null, Array.Empty<object>());
            }
            await VerifyAttributesFileAsync(root, commit, cancellationToken);
        }

        // The new rules are written into this file, so changes that the user made in it would be lost.
        private async Task VerifyAttributesFileAsync(string root, string commit, CancellationToken cancellationToken)
        {
            GitCommandResult changes = await _runner.RunQueryAsync(root, ["diff", "--quiet", "--no-ext-diff", commit, "--", AttributesFileName], cancellationToken);
            bool hasChanges = changes.ExitCode != 0;
            if (File.Exists(Path.Combine(root, AttributesFileName)) == true)
            {
                GitCommandResult tracked = await _runner.RunAsync(root, _trackedAttributesArguments, false, cancellationToken);
                if (tracked.Output.Length == 0)
                {
                    hasChanges = true;
                }
            }
            if (hasChanges == true)
            {
                throw new GitException("LfsConvertUncommittedChanges", null, AttributesFileName);
            }
        }

        // Lists the branches and tags on these commits. They move to the new commits together.
        private async Task<Dictionary<string, string>> FindReferencesAsync(string root, string branchReference, HashSet<string> commits, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(root, _referenceArguments, false, cancellationToken);
            Dictionary<string, string> references = new(StringComparer.Ordinal);
            foreach (string row in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                // The hash, the commit of an annotated tag, the name and the folder that has the branch checked out.
                string[] fields = row.Split(' ', 4);
                bool isOnCommits = commits.Contains(fields[0]) == true || commits.Contains(fields[1]) == true;
                if (isOnCommits == false)
                {
                    continue;
                }
                bool isInOtherFolder = fields[3].Trim().Length > 0 && fields[2] != branchReference;
                if (isInOtherFolder == true)
                {
                    // The files of that folder would no longer fit its branch.
                    continue;
                }
                references[fields[2]] = fields[0];
            }
            return references;
        }

        private async Task CreateScratchRepositoryAsync(string root, string scratch, string[] locations, Dictionary<string, string> references, CancellationToken cancellationToken)
        {
            await _runner.RunAsync(root, ["init", "-q", "--bare", "--template=", "--object-format=" + locations[3], scratch], false, cancellationToken);
            string information = Path.Combine(scratch, "objects", "info");
            Directory.CreateDirectory(information);
            await File.WriteAllTextAsync(Path.Combine(information, "alternates"), locations[1] + "\n", cancellationToken);
            if (File.Exists(locations[2]) == true)
            {
                // Without this list, Git would look for the commits that a shallow clone does not have.
                File.Copy(locations[2], Path.Combine(scratch, "shallow"));
            }
            string commands = string.Concat(references.Select(reference => $"create {reference.Key} {reference.Value}\n"));
            await _runner.RunWithInputAsync(scratch, ["--git-dir=" + scratch, "update-ref", "--stdin"], commands, cancellationToken);
        }

        // Returns the folder where the repository keeps the content of its LFS files.
        private async Task<string> FindStorageAsync(string root, string commonDirectory, CancellationToken cancellationToken)
        {
            GitCommandResult storage = await _runner.RunQueryAsync(root, _storageArguments, cancellationToken);
            string storagePath = storage.Output.Trim();
            if (storagePath.Length == 0)
            {
                storagePath = "lfs";
            }
            return Path.GetFullPath(Path.Combine(commonDirectory, storagePath));
        }

        private async Task<string> MakeCommitsAsync(string scratch, string storage, string branchReference, string[] sentCommits, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            string paths = string.Join(',', files.Select(file => "/" + CreatePattern(file.Path)));
            // The large files go straight to the storage of the repository.
            List<string> arguments = ["--git-dir=" + scratch, "-c", "lfs.storage=" + storage, "-c", "core.hooksPath=" + Path.Combine(scratch, "hooks")];
            arguments.AddRange(["lfs", "migrate", "import", "--yes", "--skip-fetch", "--include-ref=" + branchReference, "--include=" + paths]);
            arguments.AddRange(sentCommits.Select(hash => "--exclude-ref=" + hash));
            GitCommandResult result = await _runner.RunAsync(scratch, arguments, true, cancellationToken);
            string output = (result.Output + result.Error).Trim();
            if (result.ExitCode != 0)
            {
                throw new GitRemoteOperationException("LfsConvertFailed", output);
            }
            return output;
        }

        // Returns only the branches and tags that Git LFS moved.
        private async Task<Dictionary<string, string>> ReadNewReferencesAsync(string scratch, Dictionary<string, string> references, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(scratch, ["--git-dir=" + scratch, "for-each-ref", "--format=%(objectname) %(refname)"], false, cancellationToken);
            Dictionary<string, string> newReferences = new(StringComparer.Ordinal);
            foreach (string row in result.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                string[] fields = row.Split(' ', 2);
                if (fields[0] != references[fields[1]])
                {
                    newReferences[fields[1]] = fields[0];
                }
            }
            return newReferences;
        }

        // Git moves all of them or none. It moves none when one of them is no longer on the commit that was read before.
        private async Task MoveReferencesAsync(string root, string branchReference, Dictionary<string, string> references, Dictionary<string, string> newReferences)
        {
            string commands = string.Concat(newReferences.Select(reference => $"update {reference.Key} {reference.Value} {references[reference.Key]}\n"));
            try
            {
                await _runner.RunWithInputAsync(root, ["update-ref", "-m", "lfs: move large files to Git LFS", "--stdin"], commands, CancellationToken.None);
            }
            catch (GitException exception)
            {
                GitCommandResult branch = await _runner.RunQueryAsync(root, ["rev-parse", "-q", "--verify", branchReference], CancellationToken.None);
                if (branch.Output.Trim() != references[branchReference])
                {
                    throw new GitException("LfsConvertBranchChanged", exception, Array.Empty<object>());
                }
                throw new GitRemoteOperationException("LfsConvertFailed", exception.Message);
            }
        }

        // Replaces the staged files of one commit with those of the other and leaves everything else that is staged.
        // Git replaces all of them or none. It replaces none when one of them was staged differently in the meantime.
        private static string[] CreateIndexArguments(string fromCommit, string toCommit)
        {
            return ["-c", "submodule.recurse=false", "read-tree", "-i", "-m", fromCommit, toCommit];
        }

        // Runs before the branch moves. What the user staged in the meantime can be the only copy, so it stops this work.
        private async Task StageNewFilesAsync(string root, string branchReference, string commit, string newCommit, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            GitCommandResult result = await RunWithRetryAsync(root, CreateIndexArguments(commit, newCommit), cancellationToken);
            if (result.ExitCode == 0)
            {
                return;
            }

            await VerifyUnchangedAsync(root, branchReference, commit, cancellationToken);
            string[] changed = await FindStagedFilesAsync(root, commit, files, cancellationToken);
            if (changed.Length > 0)
            {
                throw new GitException("LfsConvertUncommittedChanges", null, changed[0]);
            }
            throw new GitRemoteOperationException("LfsConvertFailed", (result.Output + result.Error).Trim());
        }

        // Runs when the branch did not move to the new commits after all, because of the given reason.
        // Returns an error with that reason when the user has to look after staged files, and null otherwise.
        private async Task<GitException> RestoreStagedFilesAsync(string root, string storage, string commit, string newCommit, IReadOnlyList<GitLargeFileCandidate> files, Exception reason)
        {
            string details = string.Empty;
            if (reason is GitRemoteOperationException remoteReason)
            {
                details = remoteReason.Details;
            }
            try
            {
                string[] changed = await FindStagedFilesAsync(root, "HEAD", files, CancellationToken.None);
                if (changed.Length > 0)
                {
                    GitCommandResult result = await RunWithRetryAsync(root, CreateIndexArguments(newCommit, commit), CancellationToken.None);
                    if (result.ExitCode == 0)
                    {
                        return null;
                    }
                    details = (details + "\n\n" + result.Output + result.Error).Trim();
                    return await DescribeStagedFilesAsync(root, storage, newCommit, files, reason, details);
                }

                // Another program committed the new files just now. The old ones would look like staged changes back to them.
                // The folder gets the rules of that commit, unless the user wrote other ones.
                GitCommandResult rules = await _runner.RunQueryAsync(root, ["diff", "--quiet", "--no-ext-diff", commit, "--", AttributesFileName], CancellationToken.None);
                if (rules.ExitCode == 0)
                {
                    await WriteAttributesFileAsync(root);
                }
                return null;
            }
            catch (GitException exception) when (exception.ErrorCode == "LfsAttributesWriteFailed")
            {
                throw;
            }
            catch (Exception exception)
            {
                // Without an answer from Git, no file can be named. The first error must not get lost because of this one.
                return new GitRemoteOperationException("LfsStagedFilesUnknown", details, reason, exception);
            }
        }

        // Nothing is lost, but the user has to know about staged files that came from this work, and why the work stopped.
        private async Task<GitException> DescribeStagedFilesAsync(string root, string storage, string newCommit, IReadOnlyList<GitLargeFileCandidate> files, Exception reason, string details)
        {
            string[] staged = await FindStagedFilesAsync(root, "HEAD", files, CancellationToken.None);
            // These have content that the user staged, so they must not be named as files to unstage.
            string[] others = await FindStagedFilesAsync(root, newCommit, files, CancellationToken.None);
            string[] left = staged.Except(others).ToArray();
            if (left.Length == 0)
            {
                return null;
            }

            GitRemoteOperationException error = new("LfsStagedFilesLeft", details, reason, string.Join('\n', left));
            List<string> unchangedFiles = [];
            List<string> changedFiles = [];
            foreach (KeyValuePair<string, Match> pointer in await ReadStagedPointersAsync(root, staged.Intersect(others).ToArray()))
            {
                string hash = pointer.Value.Groups["hash"].Value;
                if (await HasContentAsync(Path.Combine(root, pointer.Key), hash, pointer.Value.Groups["size"].Value) == true)
                {
                    unchangedFiles.Add(pointer.Key);
                    continue;
                }
                // Staging this file again replaces what the user staged, so the message names the only copy of it.
                changedFiles.Add($"{pointer.Key} → {Path.Combine(storage, "objects", hash[..2], hash[2..4], hash)}");
            }
            if (unchangedFiles.Count > 0)
            {
                error = new GitRemoteOperationException("LfsStagedPointersLeft", details, error, string.Join('\n', unchangedFiles));
            }
            if (changedFiles.Count > 0)
            {
                error = new GitRemoteOperationException("LfsStagedPointersChanged", details, error, string.Join('\n', changedFiles));
            }
            return error;
        }

        // The new rules were staged already, so Git made pointers of large files that the user staged after them.
        private async Task<Dictionary<string, Match>> ReadStagedPointersAsync(string root, string[] paths)
        {
            Dictionary<string, Match> pointers = new(StringComparer.Ordinal);
            if (paths.Length == 0)
            {
                return pointers;
            }
            List<string> arguments = ["grep", "--cached", "--no-recurse-submodules", "-l", "-z", "-F", "-e", "version https://git-lfs.github.com/spec/v1", "--"];
            arguments.AddRange(paths.Select(path => ":(top,literal)" + path));
            GitCommandResult result = await _runner.RunQueryAsync(root, arguments, CancellationToken.None);
            foreach (string path in result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                // Other files can have the same text in them, and they can be too large to read here.
                GitCommandResult size = await _runner.RunAsync(root, ["cat-file", "-s", ":0:" + path], false, CancellationToken.None);
                if (long.Parse(size.Output, CultureInfo.InvariantCulture) > _pointerSizeLimit)
                {
                    continue;
                }
                GitCommandResult content = await _runner.RunAsync(root, ["cat-file", "blob", ":0:" + path], false, CancellationToken.None);
                Match pointer = Regex.Match(content.Output, _pointerPattern, RegexOptions.CultureInvariant);
                if (pointer.Success == true)
                {
                    pointers[path] = pointer;
                }
            }
            return pointers;
        }

        // Tells whether the file in the folder is the one that the pointer stands for.
        private static async Task<bool> HasContentAsync(string path, string hash, string size)
        {
            try
            {
                using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (file.Length.ToString(CultureInfo.InvariantCulture) != size)
                {
                    return false;
                }
                byte[] actual = await SHA256.HashDataAsync(file);
                return Convert.ToHexStringLower(actual) == hash;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The file is gone or cannot be read, so the staged content has to be kept.
                return false;
            }
        }

        // Returns the files of this work that are staged with other content than in the commit.
        private async Task<string[]> FindStagedFilesAsync(string root, string commit, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            GitCommandResult staged = await _runner.RunAsync(root, ["diff", "--cached", "--name-only", "--no-renames", "--no-ext-diff", "-z", commit], false, cancellationToken);
            HashSet<string> replaced = files.Select(file => file.Path).Append(AttributesFileName).ToHashSet(StringComparer.Ordinal);
            return staged.Output.Split('\0').Where(replaced.Contains).ToArray();
        }

        // Without the rules in the folder, the large files would look changed.
        private async Task WriteAttributesFileAsync(string root)
        {
            GitCommandResult tracked = await _runner.RunAsync(root, _trackedAttributesArguments, false, CancellationToken.None);
            if (tracked.Output.Length == 0)
            {
                // Another program committed without the rules or switched the branch just now, so there is nothing to write.
                return;
            }

            GitCommandResult result = await RunWithRetryAsync(root, _writeAttributesArguments, CancellationToken.None);
            if (result.ExitCode != 0)
            {
                throw new GitRemoteOperationException("LfsAttributesWriteFailed", (result.Output + result.Error).Trim());
            }
            // Keeps Git from reading the large files again each time it lists the changes. The list is also right without it.
            await RunWithRetryAsync(root, _refreshIndexArguments, CancellationToken.None);
        }

        // Another program, such as an editor that reads the status, can hold the index or a file for a moment.
        private async Task<GitCommandResult> RunWithRetryAsync(string root, string[] arguments, CancellationToken cancellationToken)
        {
            for (int attempt = 1; true; attempt++)
            {
                // A command that is stopped while it writes the index would leave its lock behind.
                GitCommandResult result = await _runner.RunAsync(root, arguments, true, CancellationToken.None);
                if (result.ExitCode == 0)
                {
                    return result;
                }
                if (attempt == _indexAttemptCount)
                {
                    return result;
                }
                await Task.Delay(_indexRetryMilliseconds, cancellationToken);
            }
        }

        private static void DeleteScratchRepository(string scratch)
        {
            if (Directory.Exists(scratch) == false)
            {
                return;
            }
            try
            {
                foreach (string file in Directory.EnumerateFiles(scratch, "*", SearchOption.AllDirectories))
                {
                    // Git makes its object files read-only.
                    File.SetAttributes(file, FileAttributes.Normal);
                }
                Directory.Delete(scratch, true);
            }
            catch (IOException)
            {
                // A folder that stays behind is not used again and must not hide the result.
            }
            catch (UnauthorizedAccessException)
            {
                // The same as above.
            }
        }

        // Brackets make these characters stand for themselves. A comma separates the paths and a backslash cannot be written, so a question mark, which is any one character, stands for them.
        private static string CreatePattern(string path)
        {
            return Regex.Replace(Regex.Replace(path, @"[*?\[]", "[$0]"), @"[,\\]", "?");
        }

        // Stops when a path that cannot be written exactly also matches another file in these commits, because that file would move too.
        private async Task VerifyOnlyTheseFilesMatchAsync(string root, string commit, IReadOnlyList<GitLargeFileCandidate> files, CancellationToken cancellationToken)
        {
            string[] patterns = files.Where(file => file.Path.IndexOfAny([',', '\\']) >= 0).Select(file => ":(glob,icase)" + CreatePattern(file.Path)).ToArray();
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
