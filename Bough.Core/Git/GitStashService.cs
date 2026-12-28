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

            GitWorktreeFile[] expected = expectedFiles.Where(file => includeUntracked || file.IsUntracked == false).ToArray();
            GitWorktreeFile[] current = currentFiles.Where(file => includeUntracked || file.IsUntracked == false).ToArray();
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
            string[] files = await ReadFilesAsync(repository, entry, "--include-untracked", cancellationToken);
            GitCommandResult diffResult = await _runner.RunAsync(repository.RootPath, new string[] { "-c", "core.quotepath=false", "stash", "show", "--include-untracked", "--patch", "--no-ext-diff", "--no-color", entry.CommitHash }, false, cancellationToken);
            return new GitStashPreview(files, diffResult.Output);
        }

        private async Task<string[]> ReadFilesAsync(GitRepository repository, GitStashEntry entry, string option, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "stash", "show", option, "--name-only", "-z", entry.CommitHash }, false, cancellationToken);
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

        public Task ApplyAsync(GitRepository repository, GitStashEntry entry, CancellationToken cancellationToken = default)
        {
            return RestoreAsync(repository, entry, "apply", false, cancellationToken);
        }

        public Task PopAsync(GitRepository repository, GitStashEntry entry, CancellationToken cancellationToken = default)
        {
            return RestoreAsync(repository, entry, "pop", true, cancellationToken);
        }

        private async Task RestoreAsync(GitRepository repository, GitStashEntry entry, string command, bool stashesMayHaveChanged, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(entry);
            Task<GitWorktreeStatus> statusRead = _workingTreeService.GetStatusAsync(repository, cancellationToken);
            Task<string[]> newFilesRead = ReadFilesAsync(repository, entry, "--only-untracked", cancellationToken);
            await Task.WhenAll(statusRead, newFilesRead);
            GitWorktreeStatus before = await statusRead;
            string[] newFiles = await newFilesRead;
            if (before.Files.Any(file => file.IsConflict) == true)
            {
                throw new GitException("StashApplyResolveConflictsFirst", null, entry.Name);
            }

            // Git restores the other changes first and only then stops at a new file that already exists.
            string[] existingFiles = newFiles.Where(path => File.Exists(Path.Combine(repository.RootPath, path))).ToArray();
            if (existingFiles.Length > 0)
            {
                throw new GitException("StashApplyFileExists", null, entry.Name, FormatFiles(existingFiles));
            }

            await VerifySelectedAsync(repository, entry, cancellationToken);
            try
            {
                await _runner.RunAsync(repository.RootPath, new string[] { "stash", command, entry.Name }, false, cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Exception reason = await FindRestoreFailureAsync(repository, entry, before, exception);
                throw GitStashMutationException.FromError(reason, true, stashesMayHaveChanged);
            }
        }

        // Git tells a conflict only in its normal output, so the state of the files explains why the command failed.
        private async Task<Exception> FindRestoreFailureAsync(GitRepository repository, GitStashEntry entry, GitWorktreeStatus before, Exception exception)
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
                    return new GitException("StashApplyConflict", exception, entry.Name, FormatFiles(conflicts));
                }

                HashSet<string> changedFiles = new(StringComparer.Ordinal);
                foreach (GitWorktreeFile file in before.Files.Where(file => file.IsSubmodule == false))
                {
                    changedFiles.Add(file.Path);
                    if (string.IsNullOrEmpty(file.OriginalPath) == false)
                    {
                        changedFiles.Add(file.OriginalPath);
                    }
                }
                string[] stashedFiles = await ReadFilesAsync(repository, entry, "--no-renames", CancellationToken.None);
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
