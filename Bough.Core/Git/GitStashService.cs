using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dignus.Collections;
using Bough.Core.Git.Models;

namespace Bough.Core.Git
{
    public class GitStashService
    {
        private const int _maximumNamedFiles = 5;
        private static readonly string[] _listArguments = new string[] { "stash", "list", "--format=%gd%x00%H%x00%gs%x00%aI" };
        private readonly GitCommandRunner _runner;
        private readonly GitWorkingTreeService _workingTreeService;

        public GitStashService(GitCommandRunner runner, GitWorkingTreeService workingTreeService)
        {
            _runner = runner;
            _workingTreeService = workingTreeService;
        }

        public void ValidateSaveSelection(IReadOnlyList<GitWorktreeFile> expectedFiles, IReadOnlyList<GitWorktreeFile> currentFiles, bool includeUntracked)
        {
            if (expectedFiles == null)
            {
                throw new GitException("StashTargetsUnavailable", null, Array.Empty<object>());
            }

            // Submodules stay as they are, so a change in one of them does not matter to the stash.
            GitWorktreeFile[] expected = expectedFiles.Where(file => file.IsSubmodule == false && (includeUntracked || file.IsUntracked == false)).ToArray();
            GitWorktreeFile[] current = currentFiles.Where(file => file.IsSubmodule == false && (includeUntracked || file.IsUntracked == false)).ToArray();
            if (expected.Length != current.Length)
            {
                throw new GitException("StashTargetsChanged", null, Array.Empty<object>());
            }

            Dictionary<string, GitWorktreeFile> currentByPath = current.ToDictionary(file => file.Path, StringComparer.Ordinal);
            foreach (GitWorktreeFile file in expected)
            {
                if (currentByPath.TryGetValue(file.Path, out GitWorktreeFile item) == false)
                {
                    throw new GitException("StashTargetChanged", null, file.Path);
                }
                if (file.OriginalPath != item.OriginalPath)
                {
                    throw new GitException("StashTargetChanged", null, file.Path);
                }
                if (file.IndexStatus != item.IndexStatus)
                {
                    throw new GitException("StashTargetIndexChanged", null, file.Path);
                }
                if (file.WorktreeStatus != item.WorktreeStatus)
                {
                    throw new GitException("StashTargetChanged", null, file.Path);
                }
            }
        }

        public async Task<IReadOnlyList<GitStashEntry>> GetStashesAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, _listArguments, false, cancellationToken);
            ArrayQueue<GitStashEntry> entries = [];
            string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                string[] fields = line.TrimEnd('\r').Split('\0');
                if (fields.Length != 4)
                {
                    throw new GitException("StashListFormatInvalid", null, Array.Empty<object>());
                }

                if (DateTimeOffset.TryParse(fields[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset createdAt) == false)
                {
                    throw new GitException("StashDateInvalid", null, fields[0]);
                }

                string branch = ParseBranch(fields[2]);
                entries.Add(new GitStashEntry(fields[0], fields[1], fields[2], branch, createdAt));
            }

            return Array.AsReadOnly(entries.ToArray());
        }

        public async Task<GitStashPreview> GetPreviewAsync(GitRepository repository, GitStashEntry entry, CancellationToken cancellationToken = default)
        {
            await VerifySelectedAsync(repository, entry, cancellationToken);
            string[] files = await ReadFilesAsync(repository, entry, new string[] { "--include-untracked" }, cancellationToken);
            GitCommandResult diffResult = await _runner.RunAsync(repository.RootPath, new string[] { "-c", "core.quotepath=false", "stash", "show", "--include-untracked", "--patch", "--no-ext-diff", "--no-color", entry.CommitHash }, false, cancellationToken);
            return new GitStashPreview(files, diffResult.Output);
        }

        private async Task<string[]> ReadFilesAsync(GitRepository repository, GitStashEntry entry, IReadOnlyList<string> options, CancellationToken cancellationToken)
        {
            string[] arguments = ["stash", "show", .. options, "--name-only", "-z", entry.CommitHash];
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, arguments, false, cancellationToken);
            string[] parts = result.Output.Split('\0');
            if (parts[parts.Length - 1].Length != 0)
            {
                throw new GitException("StashFileListInvalid", null, entry.Name);
            }

            return parts.Where(path => path.Length > 0).ToArray();
        }

        public async Task<GitStashEntry> SaveAsync(GitRepository repository, string message, bool includeUntracked, CancellationToken cancellationToken = default)
        {
            GitStashSaveResult result = await SaveWithEntriesAsync(repository, message, includeUntracked, cancellationToken);
            return result.Created;
        }

        public async Task<GitStashSaveResult> SaveWithEntriesAsync(GitRepository repository, string message, bool includeUntracked, CancellationToken cancellationToken = default)
        {
            GitWorktreeStatus status = await _workingTreeService.GetStatusAsync(repository, cancellationToken);
            if (status.Files.Any(file => file.IsConflict) == true)
            {
                throw new GitException("StashResolveConflictsFirst", null, Array.Empty<object>());
            }

            // Git leaves submodules out of a stash, and a push with nothing else makes no entry but still succeeds.
            bool hasTrackedChanges = status.Files.Any(file => file.IsUntracked == false && file.IsSubmodule == false);
            bool hasUntrackedChanges = status.Files.Any(file => file.IsUntracked);
            if (hasTrackedChanges == false && (includeUntracked == false || hasUntrackedChanges == false))
            {
                throw new GitException("StashNoSelectedChanges", null, Array.Empty<object>());
            }

            IReadOnlyList<GitStashEntry> before = await GetStashesAsync(repository, cancellationToken);
            List<string> arguments = ["stash", "push"];
            if (includeUntracked == true)
            {
                arguments.Add("--include-untracked");
            }

            if (string.IsNullOrWhiteSpace(message) == false)
            {
                arguments.Add("-m");
                arguments.Add(message.Trim());
            }

            try
            {
                await _runner.RunAsync(repository.RootPath, arguments, false, cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                throw GitStashMutationException.FromError(exception, true, true);
            }

            IReadOnlyList<GitStashEntry> after = null;
            try
            {
                after = await GetStashesAsync(repository, cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                return new GitStashSaveResult(null, after, exception);
            }

            bool created = after.Count > 0;
            if (before.Count > 0 && after.Count > 0)
            {
                created = after[0].CommitHash != before[0].CommitHash;
            }
            if (created == false)
            {
                throw GitStashMutationException.FromError(new GitException("StashCreationMissing", null, Array.Empty<object>()), true, true);
            }

            return new GitStashSaveResult(after[0], after);
        }

        // The checks go through every tracked path and the files on the disk, so they do not run on the calling thread.
        public Task ApplyAsync(GitRepository repository, GitStashEntry entry, CancellationToken cancellationToken = default)
        {
            return Task.Run(() => RestoreAsync(repository, entry, "apply", false, cancellationToken), cancellationToken);
        }

        public Task PopAsync(GitRepository repository, GitStashEntry entry, CancellationToken cancellationToken = default)
        {
            return Task.Run(() => RestoreAsync(repository, entry, "pop", true, cancellationToken), cancellationToken);
        }

        private async Task RestoreAsync(GitRepository repository, GitStashEntry entry, string command, bool stashesMayHaveChanged, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(entry);
            Task<GitWorktreeStatus> statusRead = _workingTreeService.GetStatusAsync(repository, cancellationToken);
            Task<string[]> newFilesRead = ReadFilesAsync(repository, entry, new string[] { "--only-untracked" }, cancellationToken);
            Task<string[]> writtenFilesRead = ReadFilesAsync(repository, entry, new string[] { "--no-renames", "--diff-filter=d", "--ignore-submodules=all" }, cancellationToken);
            Task<string[]> indexFilesRead = ReadIndexFilesAsync(repository, cancellationToken);
            Task<StringComparer> pathComparerRead = ReadPathComparerAsync(repository, cancellationToken);
            await Task.WhenAll(statusRead, newFilesRead, writtenFilesRead, indexFilesRead, pathComparerRead);
            GitWorktreeStatus before = await statusRead;
            string[] newFiles = await newFilesRead;
            string[] writtenFiles = await writtenFilesRead;
            string[] indexFiles = await indexFilesRead;
            StringComparer pathComparer = await pathComparerRead;
            if (before.Files.Any(file => file.IsConflict) == true)
            {
                throw new GitException("StashApplyResolveConflictsFirst", null, entry.Name);
            }

            // Git restores the other changes first and only then stops at a new file whose place is taken.
            string[] occupiedPaths = await FindOccupiedPathsAsync(repository, entry, newFiles, indexFiles, pathComparer, cancellationToken);
            string[] indexPaths = indexFiles.Select(file => file.Substring(file.IndexOf('\t') + 1)).ToArray();
            HashSet<string> trackedPaths = new(indexPaths, pathComparer);
            string[] ownPaths = FindOwnPaths(repository.RootPath, writtenFiles, trackedPaths);
            string[] blockedPaths = occupiedPaths.Concat(ownPaths).Distinct().ToArray();
            if (blockedPaths.Length > 0)
            {
                throw new GitException("StashApplyFileExists", null, entry.Name, FormatFiles(blockedPaths));
            }

            // Git restores the new files even after it refused the other changes.
            string[] refusedPaths = await FindRefusedPathsAsync(repository, entry, before, newFiles, pathComparer, cancellationToken);
            if (refusedPaths.Length > 0)
            {
                throw new GitException("StashApplyOverlapsChanges", null, entry.Name, FormatFiles(refusedPaths));
            }

            string[] oldNames = await FindOldNamesAsync(repository, entry, writtenFiles, indexFiles, indexPaths, trackedPaths, cancellationToken);
            await VerifySelectedAsync(repository, entry, cancellationToken);
            try
            {
                await _runner.RunAsync(repository.RootPath, new string[] { "stash", command, entry.Name }, false, cancellationToken);
                await RemoveOldNamesAsync(repository, oldNames);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Exception reason = await FindRestoreFailureAsync(repository, entry, before, oldNames, pathComparer, exception);
                throw GitStashMutationException.FromError(reason, true, stashesMayHaveChanged);
            }
        }

        // Each file is "<mode> <hash> <stage><tab><path>".
        private async Task<string[]> ReadIndexFilesAsync(GitRepository repository, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "ls-files", "--stage", "-z" }, false, cancellationToken);
            return result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }

        // Git keeps in this setting whether the file system of the repository tells upper and lower case apart.
        private async Task<StringComparer> ReadPathComparerAsync(GitRepository repository, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "config", "--type=bool", "--default=false", "--get", "core.ignorecase" }, false, cancellationToken);
            if (result.Output.Trim() == "true")
            {
                return StringComparer.OrdinalIgnoreCase;
            }

            return StringComparer.Ordinal;
        }

        private async Task<string[]> FindOccupiedPathsAsync(GitRepository repository, GitStashEntry entry, IReadOnlyList<string> newFiles, IReadOnlyList<string> indexFiles, StringComparer pathComparer, CancellationToken cancellationToken)
        {
            string[] occupiedPaths = newFiles.Select(path => FindOccupiedPath(repository.RootPath, path)).Where(path => path != null).Distinct().ToArray();
            if (occupiedPaths.Length == 0)
            {
                return occupiedPaths;
            }

            // The stash can also hold the removal of the file or the folder that its new file replaced.
            string[] arguments = new string[] { "stash", "show", "--no-renames", "--diff-filter=D", "--raw", "--no-abbrev", "-z", entry.CommitHash };
            HashSet<string> removedPaths = await ReadRemovedPathsAsync(repository, entry, arguments, indexFiles, pathComparer, cancellationToken);
            return occupiedPaths.Where(path => IsRemovedByStash(repository.RootPath, path, removedPaths) == false).ToArray();
        }

        // Git removes a file only when the index still holds the same content that the stash removed.
        private async Task<HashSet<string>> ReadRemovedPathsAsync(GitRepository repository, GitStashEntry entry, IReadOnlyList<string> arguments, IReadOnlyList<string> indexFiles, StringComparer pathComparer, CancellationToken cancellationToken)
        {
            HashSet<string> removedPaths = new(pathComparer);
            GitCommandResult removalResult = await _runner.RunAsync(repository.RootPath, arguments, false, cancellationToken);
            string[] parts = removalResult.Output.Split('\0');
            if (parts.Length == 1)
            {
                return removedPaths;
            }

            HashSet<string> currentFiles = new(indexFiles, StringComparer.Ordinal);
            for (int index = 0; index + 1 < parts.Length; index += 2)
            {
                // ":100644 000000 <old hash> <new hash> D", followed by the path.
                string[] fields = parts[index].Split(' ');
                if (fields.Length != 5)
                {
                    throw new GitException("StashFileListInvalid", null, entry.Name);
                }

                string path = parts[index + 1];
                if (currentFiles.Contains($"{fields[0].Substring(1)} {fields[2]} 0\t{path}") == true)
                {
                    removedPaths.Add(path);
                }
            }

            return removedPaths;
        }

        // A file in the place of a parent folder blocks the new file too. The path of a folder ends with a slash.
        private static string FindOccupiedPath(string rootPath, string path)
        {
            for (int separator = path.IndexOf('/'); separator >= 0; separator = path.IndexOf('/', separator + 1))
            {
                string parent = path.Substring(0, separator);
                if (File.Exists(Path.Combine(rootPath, parent)) == true)
                {
                    return parent;
                }
            }

            string fullPath = Path.Combine(rootPath, path);
            if (File.Exists(fullPath) == true)
            {
                return path;
            }
            if (Directory.Exists(fullPath) == true)
            {
                return $"{path}/";
            }
            return null;
        }

        // Git keeps a folder that holds another file or an empty folder.
        private static bool IsRemovedByStash(string rootPath, string path, HashSet<string> removedPaths)
        {
            if (path.EndsWith('/') == false)
            {
                return removedPaths.Contains(path);
            }

            if (EnumerateFiles(rootPath, path).All(removedPaths.Contains) == false)
            {
                return false;
            }

            string folder = Path.Combine(rootPath, path);
            IEnumerable<string> folders = Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).Prepend(folder);
            return folders.All(item => Directory.EnumerateFileSystemEntries(item).Any());
        }

        private static IEnumerable<string> EnumerateFiles(string rootPath, string path)
        {
            IEnumerable<string> files = Directory.EnumerateFiles(Path.Combine(rootPath, path), "*", SearchOption.AllDirectories);
            return files.Select(file => Path.GetRelativePath(rootPath, file).Replace(Path.DirectorySeparatorChar, '/'));
        }

        // Git overwrites an ignored file, or a whole folder of them, without telling it.
        private static string[] FindOwnPaths(string rootPath, IReadOnlyList<string> writtenFiles, HashSet<string> trackedPaths)
        {
            IEnumerable<string> occupiedPaths = writtenFiles.Select(path => FindOccupiedPath(rootPath, path)).Where(path => path != null).Distinct();
            return occupiedPaths.Where(path => HasOwnFile(rootPath, path, trackedPaths)).ToArray();
        }

        private static bool HasOwnFile(string rootPath, string path, HashSet<string> trackedPaths)
        {
            if (path.EndsWith('/') == false)
            {
                return trackedPaths.Contains(path) == false;
            }

            return EnumerateFiles(rootPath, path).All(trackedPaths.Contains) == false;
        }

        private async Task<string[]> FindRefusedPathsAsync(GitRepository repository, GitStashEntry entry, GitWorktreeStatus before, IReadOnlyList<string> newFiles, StringComparer pathComparer, CancellationToken cancellationToken)
        {
            if (newFiles.Count == 0)
            {
                return Array.Empty<string>();
            }

            // A tracked file that is only missing on the disk does not stop Git.
            IEnumerable<GitWorktreeFile> changedFiles = before.Files.Where(file => file.IsUnstaged == true && file.IsUntracked == false && file.IsSubmodule == false);
            HashSet<string> changedPaths = new(changedFiles.Select(file => file.Path).Where(path => Path.Exists(Path.Combine(repository.RootPath, path))), pathComparer);
            if (changedPaths.Count == 0)
            {
                return Array.Empty<string>();
            }

            string[] stashedFiles = await ReadFilesAsync(repository, entry, new string[] { "--no-renames" }, cancellationToken);
            return stashedFiles.Where(changedPaths.Contains).ToArray();
        }

        // A new file whose name differs only in case from a tracked one leaves both names in the index.
        // A stash of a renamed file does the same, because Git keeps only the new name of it. Its old name has to be removed after the stash is applied.
        private async Task<string[]> FindOldNamesAsync(GitRepository repository, GitStashEntry entry, IReadOnlyList<string> writtenFiles, IReadOnlyList<string> indexFiles, IReadOnlyList<string> indexPaths, HashSet<string> trackedPaths, CancellationToken cancellationToken)
        {
            HashSet<string> exactPaths = new(indexPaths, StringComparer.Ordinal);
            string[] otherNames = writtenFiles.Where(path => exactPaths.Contains(path) == false && trackedPaths.Contains(path) == true).ToArray();
            if (otherNames.Length == 0)
            {
                return otherNames;
            }

            string[] addedFiles = await ReadFilesAsync(repository, entry, new string[] { "--no-renames", "--diff-filter=A" }, cancellationToken);
            HashSet<string> addedNames = new(addedFiles.Where(otherNames.Contains), trackedPaths.Comparer);
            string[] trackedNames = indexPaths.Where(addedNames.Contains).ToArray();
            if (trackedNames.Length == 0)
            {
                return trackedNames;
            }

            string[] arguments = new string[] { "diff", "--no-renames", "--diff-filter=D", "--raw", "--no-abbrev", "-z", $"{entry.CommitHash}^1", $"{entry.CommitHash}^2" };
            HashSet<string> renamedPaths = await ReadRemovedPathsAsync(repository, entry, arguments, indexFiles, StringComparer.Ordinal, cancellationToken);
            string[] blockedNames = trackedNames.Where(path => renamedPaths.Contains(path) == false).ToArray();
            if (blockedNames.Length > 0)
            {
                throw new GitException("StashApplyCaseDiffers", null, entry.Name, FormatFiles(blockedNames));
            }

            return trackedNames;
        }

        private async Task RemoveOldNamesAsync(GitRepository repository, IReadOnlyList<string> oldNames)
        {
            if (oldNames.Count == 0)
            {
                return;
            }

            string[] arguments = ["update-index", "--force-remove", "--", .. oldNames];
            await _runner.RunAsync(repository.RootPath, arguments, false, CancellationToken.None);
        }

        // Git tells a conflict only in its normal output, so the state of the files explains why the command failed.
        private async Task<Exception> FindRestoreFailureAsync(GitRepository repository, GitStashEntry entry, GitWorktreeStatus before, IReadOnlyList<string> oldNames, StringComparer pathComparer, Exception exception)
        {
            if (exception is not GitException)
            {
                return exception;
            }

            try
            {
                GitWorktreeStatus after = await _workingTreeService.GetStatusAsync(repository, CancellationToken.None);
                string[] conflicts = after.Files.Where(file => file.IsConflict).Select(file => file.Path).ToArray();
                if (conflicts.Length > 0)
                {
                    await RemoveOldNamesAsync(repository, oldNames);
                    return new GitException("StashApplyConflict", exception, entry.Name, FormatFiles(conflicts));
                }

                HashSet<string> changedFiles = new(pathComparer);
                foreach (GitWorktreeFile file in before.Files.Where(file => file.IsSubmodule == false))
                {
                    changedFiles.Add(file.Path);
                    if (string.IsNullOrEmpty(file.OriginalPath) == false)
                    {
                        changedFiles.Add(file.OriginalPath);
                    }
                }
                string[] stashedFiles = await ReadFilesAsync(repository, entry, new string[] { "--no-renames" }, CancellationToken.None);
                string[] overlaps = stashedFiles.Where(changedFiles.Contains).ToArray();
                if (overlaps.Length > 0)
                {
                    return new GitException("StashApplyOverlapsChanges", exception, entry.Name, FormatFiles(overlaps));
                }
            }
            catch (Exception readException) when (readException is not OutOfMemoryException)
            {
                return exception;
            }

            return exception;
        }

        private static string FormatFiles(IReadOnlyList<string> files)
        {
            string names = string.Join(", ", files.Take(_maximumNamedFiles));
            if (files.Count > _maximumNamedFiles)
            {
                return $"{names}, … +{files.Count - _maximumNamedFiles}";
            }

            return names;
        }

        public async Task DropAsync(GitRepository repository, GitStashEntry entry, CancellationToken cancellationToken = default)
        {
            await VerifySelectedAsync(repository, entry, cancellationToken);
            try
            {
                await _runner.RunAsync(repository.RootPath, new string[] { "stash", "drop", entry.Name }, false, cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                throw GitStashMutationException.FromError(exception, false, true);
            }
        }

        private async Task VerifySelectedAsync(GitRepository repository, GitStashEntry entry, CancellationToken cancellationToken)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            if (Regex.IsMatch(entry.Name, @"^stash@\{[0-9]+\}$", RegexOptions.CultureInvariant) == false)
            {
                throw new GitException("StashReferenceInvalid", null, entry.Name);
            }

            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "rev-parse", "--verify", "--quiet", $"{entry.Name}^{{commit}}" }, true, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new GitException("StashSelectionChanged", null, entry.Name);
            }
            if (string.Equals(result.Output.Trim(), entry.CommitHash, StringComparison.OrdinalIgnoreCase) == false)
            {
                throw new GitException("StashSelectionChanged", null, entry.Name);
            }
        }

        private static string ParseBranch(string message)
        {
            string prefix = "On ";
            if (message.StartsWith(prefix, StringComparison.Ordinal) == false)
            {
                prefix = "WIP on ";
            }

            if (message.StartsWith(prefix, StringComparison.Ordinal) == false)
            {
                return string.Empty;
            }

            int separator = message.IndexOf(':', prefix.Length);
            if (separator < 0)
            {
                return string.Empty;
            }

            return message.Substring(prefix.Length, separator - prefix.Length);
        }
    }
}
