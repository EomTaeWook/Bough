using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bough.Core.Git.Models;
using Bough.Core.Internals;

namespace Bough.Core.Git
{
    public class GitIgnoreService
    {
        private const long _maximumIgnoreFileBytes = 8 * 1024 * 1024;
        private static readonly string[] _excludePathArguments = new string[] { "rev-parse", "--git-path", "info/exclude" };
        private static readonly UTF8Encoding _strictUtf8 = new(false, true);
        private readonly GitWorkingTreeService _workingTreeService;
        private readonly GitCommandRunner _runner;

        public GitIgnoreService(GitWorkingTreeService workingTreeService, GitCommandRunner runner)
        {
            ArgumentNullException.ThrowIfNull(workingTreeService);
            ArgumentNullException.ThrowIfNull(runner);
            _workingTreeService = workingTreeService;
            _runner = runner;
        }

        public async Task<GitIgnorePlan> PrepareAsync(GitRepository repository, IReadOnlyList<GitWorktreeFile> files, GitIgnoreLocation location, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(files);
            if (files.Count == 0)
            {
                throw new GitException("IgnoreSelectUntrackedFile", null, Array.Empty<object>());
            }

            string targetPath = await GetTargetPathAsync(repository, location, cancellationToken);
            GitWorktreeStatus status = await _workingTreeService.GetStatusAsync(repository, cancellationToken);
            // A file that is removed only from the index is listed twice, as deleted and as untracked.
            ILookup<string, GitWorktreeFile> currentFiles = status.Files.ToLookup(file => file.Path, StringComparer.Ordinal);
            List<GitIgnoreEntry> entries = [];
            HashSet<string> paths = new(StringComparer.Ordinal);
            foreach (GitWorktreeFile file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (file == null)
                {
                    throw new GitException("IgnoreSelectedFileMissing", null, Array.Empty<object>());
                }

                if (paths.Add(file.Path) == false)
                {
                    throw new GitException("IgnoreDuplicateSelection", null, file.Path);
                }

                if (file.IsUntracked == false)
                {
                    throw new GitException("IgnoreTrackedFile", null, file.Path);
                }

                if (currentFiles.Contains(file.Path) == false)
                {
                    throw new GitException("IgnoreSelectedFileChanged", null, file.Path);
                }

                if (currentFiles[file.Path].Any(current => current.IsUntracked) == false)
                {
                    throw new GitException("IgnoreFileNowTracked", null, file.Path);
                }

                string fullPath = ResolveFilePath(repository, file.Path);
                FileInfo information = new(fullPath);
                if (information.Exists == false)
                {
                    throw new GitException("IgnoreUntrackedFileMissing", null, file.Path);
                }

                if ((information.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new GitException("IgnoreSymlinkUnsafe", null, file.Path);
                }

                if (Path.GetFullPath(fullPath).Equals(targetPath, StringComparison.OrdinalIgnoreCase) == true)
                {
                    throw new GitException("IgnoreSelf", null, file.Path);
                }

                entries.Add(new GitIgnoreEntry(file.Path, CreateRule(file.Path)));
            }

            return await PrepareRulePlanAsync(location, targetPath, entries, false, cancellationToken);
        }

        public async Task<GitIgnorePlan> PrepareDirectoryAsync(GitRepository repository, string directoryPath, GitIgnoreLocation location, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            cancellationToken.ThrowIfCancellationRequested();
            string fullPath;
            try
            {
                fullPath = ResolveFilePath(repository, directoryPath, true);
            }
            catch (ArgumentException exception)
            {
                throw new GitException("IgnoreDirectoryUnavailable", exception, directoryPath);
            }
            catch (NotSupportedException exception)
            {
                throw new GitException("IgnoreDirectoryUnavailable", exception, directoryPath);
            }
            catch (PathTooLongException exception)
            {
                throw new GitException("IgnoreDirectoryUnavailable", exception, directoryPath);
            }

            string relativePath = Path.GetRelativePath(Path.GetFullPath(repository.RootPath), fullPath).Replace(Path.DirectorySeparatorChar, '/').TrimEnd('/');
            string rule = CreateRule(relativePath) + "/";
            string targetPath = await GetTargetPathAsync(repository, location, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            GitIgnoreEntry[] entries = [new GitIgnoreEntry(relativePath + "/", rule)];
            return await PrepareRulePlanAsync(location, targetPath, entries, false, cancellationToken, relativePath);
        }

        public async Task<GitIgnorePlan> PreparePatternAsync(GitRepository repository, string pattern, GitIgnoreLocation location, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(pattern) == true)
            {
                throw new GitException("IgnorePatternInvalid", null, Array.Empty<object>());
            }

            foreach (char character in pattern)
            {
                if (char.IsControl(character) == true)
                {
                    throw new GitException("IgnorePatternInvalid", null, Array.Empty<object>());
                }
                UnicodeCategory category = char.GetUnicodeCategory(character);
                if (category == UnicodeCategory.LineSeparator)
                {
                    throw new GitException("IgnorePatternInvalid", null, Array.Empty<object>());
                }
                if (category == UnicodeCategory.ParagraphSeparator)
                {
                    throw new GitException("IgnorePatternInvalid", null, Array.Empty<object>());
                }
            }

            string targetPath = await GetTargetPathAsync(repository, location, cancellationToken);
            GitIgnoreEntry[] entries = [new GitIgnoreEntry(pattern, pattern)];
            return await PrepareRulePlanAsync(location, targetPath, entries, false, cancellationToken, null, pattern);
        }

        internal async Task<GitIgnorePlan> PrepareStopTrackingAsync(GitRepository repository, IReadOnlyList<GitDiscardPlan> files, CancellationToken cancellationToken)
        {
            string targetPath = await GetTargetPathAsync(repository, GitIgnoreLocation.Repository, cancellationToken);
            List<GitIgnoreEntry> entries = new();
            foreach (GitDiscardPlan file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string fullPath = ResolveFilePath(repository, file.Path);
                if (fullPath.Equals(targetPath, StringComparison.OrdinalIgnoreCase) == true)
                {
                    throw new GitException("IgnoreSelf", null, file.Path);
                }

                entries.Add(new GitIgnoreEntry(file.Path, CreateRule(file.Path)));
            }

            return await PrepareRulePlanAsync(GitIgnoreLocation.Repository, targetPath, entries, true, cancellationToken);
        }

        private static async Task<GitIgnorePlan> PrepareRulePlanAsync(GitIgnoreLocation location, string targetPath, IReadOnlyList<GitIgnoreEntry> entries, bool allowExistingRules, CancellationToken cancellationToken, string directoryPath = null, string pattern = null)
        {
            byte[] originalBytes = await ReadTargetAsync(targetPath, cancellationToken);
            string content = DecodeIgnoreFile(originalBytes);
            HashSet<string> existingRules = new(content.Split('\n').Select(line => line.TrimEnd('\r')), StringComparer.Ordinal);
            List<GitIgnoreEntry> additions = new();
            foreach (GitIgnoreEntry entry in entries)
            {
                if (existingRules.Contains(entry.Rule) == true)
                {
                    if (allowExistingRules == false)
                    {
                        // The user typed this rule, so there is no file whose state could be wrong.
                        if (pattern != null)
                        {
                            throw new GitException("IgnoreRuleAlreadyExists", null, pattern);
                        }
                        throw new GitException("IgnoreExistingRuleUntracked", null, entry.Path);
                    }

                    continue;
                }

                additions.Add(entry);
            }

            string newLine = "\n";
            int lastNewLine = content.LastIndexOf('\n');
            if (lastNewLine > 0)
            {
                if (content[lastNewLine - 1] == '\r')
                {
                    newLine = "\r\n";
                }
            }

            return new GitIgnorePlan(location, targetPath, additions, originalBytes, newLine, directoryPath, pattern);
        }

        public async Task ApplyAsync(GitRepository repository, GitIgnorePlan plan, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            ArgumentNullException.ThrowIfNull(plan);
            GitIgnorePlan current;
            if (plan.Pattern != null)
            {
                current = await PreparePatternAsync(repository, plan.Pattern, plan.Location, cancellationToken);
            }
            else if (plan.DirectoryPath != null)
            {
                current = await PrepareDirectoryAsync(repository, plan.DirectoryPath, plan.Location, cancellationToken);
            }
            else
            {
                List<GitWorktreeFile> files = plan.Entries.Select(entry => new GitWorktreeFile(entry.Path, null, '?', '?')).ToList();
                current = await PrepareAsync(repository, files, plan.Location, cancellationToken);
            }
            ValidatePlan(plan, current);
            await ApplyRulesAsync(current, cancellationToken);
        }

        internal static void ValidatePlan(GitIgnorePlan plan, GitIgnorePlan current)
        {
            if (current.Pattern != plan.Pattern)
            {
                throw new GitException("IgnoreSelectedFilesChanged", null, Array.Empty<object>());
            }
            if (current.DirectoryPath != plan.DirectoryPath)
            {
                throw new GitException("IgnoreSelectedFilesChanged", null, Array.Empty<object>());
            }
            if (current.TargetPath != plan.TargetPath)
            {
                throw new GitException("IgnoreLocationChanged", null, Array.Empty<object>());
            }

            if (OriginalBytesMatch(current.OriginalBytes, plan.OriginalBytes) == false)
            {
                throw new GitException("IgnoreFileChangedBeforeConfirmation", null, Array.Empty<object>());
            }

            if (current.Entries.Count != plan.Entries.Count)
            {
                throw new GitException("IgnoreSelectedFilesChanged", null, Array.Empty<object>());
            }

            for (int index = 0; index < current.Entries.Count; index++)
            {
                if (current.Entries[index].Path != plan.Entries[index].Path)
                {
                    throw new GitException("IgnoreSelectedFileChanged", null, plan.Entries[index].Path);
                }

                if (current.Entries[index].Rule != plan.Entries[index].Rule)
                {
                    throw new GitException("IgnoreSelectedFileChanged", null, plan.Entries[index].Path);
                }
            }
        }

        internal static Task ApplyRulesAsync(GitIgnorePlan plan, CancellationToken cancellationToken)
        {
            if (plan.Entries.Count == 0)
            {
                return Task.CompletedTask;
            }

            return Task.Run(() => AppendRules(plan, cancellationToken), cancellationToken);
        }

        private async Task<string> GetTargetPathAsync(GitRepository repository, GitIgnoreLocation location, CancellationToken cancellationToken)
        {
            if (location == GitIgnoreLocation.Repository)
            {
                return Path.GetFullPath(Path.Combine(repository.RootPath, ".gitignore"));
            }

            if (location != GitIgnoreLocation.Local)
            {
                throw new ArgumentOutOfRangeException(nameof(location));
            }

            GitCommandResult result = await _runner.RunAsync(repository.RootPath, _excludePathArguments, false, cancellationToken);
            string gitPath = result.Output.TrimEnd('\r', '\n');
            if (string.IsNullOrWhiteSpace(gitPath) == true)
            {
                throw new GitException("IgnoreExcludePathMissing", null, Array.Empty<object>());
            }

            string targetPath = Path.GetFullPath(Path.Combine(repository.RootPath, gitPath));
            if (Path.GetFileName(targetPath) != "exclude")
            {
                throw new GitException("IgnoreExcludePathUnexpected", null, targetPath);
            }

            if (Path.GetFileName(Path.GetDirectoryName(targetPath)) != "info")
            {
                throw new GitException("IgnoreExcludePathUnexpected", null, targetPath);
            }

            return targetPath;
        }

        private static string ResolveFilePath(GitRepository repository, string path, bool allowDirectory = false)
        {
            if (string.IsNullOrWhiteSpace(path) == true)
            {
                throw new GitException("IgnoreRelativePathMissing", null, Array.Empty<object>());
            }

            if (Path.IsPathRooted(path) == true)
            {
                throw new GitException("IgnorePathOutsideRoot", null, path);
            }

            string root = Path.GetFullPath(repository.RootPath);
            string fullPath = Path.GetFullPath(Path.Combine(root, path));
            string relativePath = Path.GetRelativePath(root, fullPath);
            if (relativePath == ".")
            {
                throw new GitException("IgnoreRootDisallowed", null, Array.Empty<object>());
            }

            if (relativePath == "..")
            {
                throw new GitException("IgnorePathOutsideRoot", null, path);
            }

            if (Path.IsPathRooted(relativePath) == true)
            {
                throw new GitException("IgnorePathOutsideRoot", null, path);
            }

            if (relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) == true)
            {
                throw new GitException("IgnorePathOutsideRoot", null, path);
            }

            string parent = root;
            string[] segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (int index = 0; index < segments.Length; index++)
            {
                if (segments[index].Equals(".git", StringComparison.OrdinalIgnoreCase) == true)
                {
                    throw new GitException("IgnoreMetadataDisallowed", null, path);
                }

                if (index == segments.Length - 1)
                {
                    break;
                }

                parent = Path.Combine(parent, segments[index]);
                if (Directory.Exists(parent) == false)
                {
                    throw new GitException("IgnoreParentMissing", null, path);
                }

                if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new GitException("IgnorePathSymlink", null, path);
                }
            }

            if (allowDirectory == true)
            {
                if (Directory.Exists(fullPath) == false)
                {
                    throw new GitException("IgnoreDirectoryUnavailable", null, path);
                }
                if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new GitException("IgnorePathSymlink", null, path);
                }
            }
            else if (Directory.Exists(fullPath) == true)
            {
                throw new GitException("IgnoreOnlyFiles", null, path);
            }

            return fullPath;
        }

        private static string CreateRule(string path)
        {
            StringBuilder rule = new("/");
            foreach (char character in path)
            {
                if (char.IsControl(character) == true)
                {
                    throw new GitException("IgnoreFileNameUnsafe", null, path);
                }

                switch (character)
                {
                    case '/':
                        rule.Append('/');
                        continue;
                    case '\\':
                    case '*':
                    case '?':
                    case '[':
                    case ']':
                    case '#':
                    case '!':
                    case ' ':
                        rule.Append('\\');
                        break;
                }

                rule.Append(character);
            }

            return rule.ToString();
        }

        private static async Task<byte[]> ReadTargetAsync(string targetPath, CancellationToken cancellationToken)
        {
            string parent = Path.GetDirectoryName(targetPath);
            if (Directory.Exists(parent) == false)
            {
                throw new GitException("IgnoreDirectoryMissing", null, parent);
            }

            if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
            {
                throw new GitException("IgnoreDirectorySymlink", null, parent);
            }

            if (Directory.Exists(targetPath) == true)
            {
                throw new GitException("IgnoreTargetDirectory", null, targetPath);
            }

            if (File.Exists(targetPath) == false)
            {
                return null;
            }

            FileInfo information = new(targetPath);
            if ((information.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new GitException("IgnoreTargetSymlink", null, targetPath);
            }

            if (information.Length > _maximumIgnoreFileBytes)
            {
                throw new GitException("IgnoreFileTooLarge", null, targetPath);
            }

            byte[] bytes = await File.ReadAllBytesAsync(targetPath, cancellationToken);
            if (bytes.Length > _maximumIgnoreFileBytes)
            {
                throw new GitException("IgnoreFileGrewTooLarge", null, targetPath);
            }

            return bytes;
        }

        private static string DecodeIgnoreFile(byte[] bytes)
        {
            if (bytes == null)
            {
                return string.Empty;
            }

            try
            {
                string content = _strictUtf8.GetString(bytes);
                if (content.Length > 0)
                {
                    if (content[0] == '\uFEFF')
                    {
                        return content.Substring(1);
                    }
                }

                return content;
            }
            catch (DecoderFallbackException exception)
            {
                throw new GitException("IgnoreFileInvalidUtf8", exception, Array.Empty<object>());
            }
        }

        private static bool OriginalBytesMatch(byte[] expected, byte[] current)
        {
            if (expected == null)
            {
                return current == null;
            }

            if (current == null)
            {
                return false;
            }

            return expected.SequenceEqual(current);
        }

        private static void AppendRules(GitIgnorePlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] expectedBytes = plan.OriginalBytes;
            string expectedText = DecodeIgnoreFile(expectedBytes);
            HashSet<string> existingRules = new(expectedText.Split('\n').Select(line => line.TrimEnd('\r')), StringComparer.Ordinal);
            List<string> additions = [];
            foreach (GitIgnoreEntry entry in plan.Entries)
            {
                if (existingRules.Add(entry.Rule) == false)
                {
                    throw new GitException("IgnoreRuleAlreadyExists", null, entry.Path);
                }

                additions.Add(entry.Rule);
            }

            string prefix = string.Empty;
            if (expectedBytes != null)
            {
                if (expectedBytes.Length > 0)
                {
                    if (expectedBytes[expectedBytes.Length - 1] != '\n')
                    {
                        prefix = plan.NewLine;
                    }
                }
            }

            byte[] additionBytes = new UTF8Encoding(false).GetBytes(prefix + string.Join(plan.NewLine, additions) + plan.NewLine);
            bool existed = plan.OriginalBytes != null;
            FileMode mode = FileMode.CreateNew;
            if (existed == true)
            {
                mode = FileMode.Open;
            }

            string parent = Path.GetDirectoryName(plan.TargetPath);
            if (Directory.Exists(parent) == false)
            {
                throw new GitException("IgnoreDirectoryRemoved", null, parent);
            }

            if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
            {
                throw new GitException("IgnoreDirectorySymlink", null, parent);
            }

            if (existed == true)
            {
                if (File.Exists(plan.TargetPath) == false)
                {
                    throw new GitException("IgnoreFileDisappeared", null, Array.Empty<object>());
                }

                if ((File.GetAttributes(plan.TargetPath) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new GitException("IgnoreFileBecameSymlink", null, Array.Empty<object>());
                }
            }

            bool created = false;
            try
            {
                using FileStream stream = new(plan.TargetPath, mode, FileAccess.ReadWrite, FileShare.None);
                created = existed == false;
                if (existed == true)
                {
                    if ((File.GetAttributes(plan.TargetPath) & FileAttributes.ReparsePoint) != 0)
                    {
                        throw new GitException("IgnoreFileBecameSymlink", null, Array.Empty<object>());
                    }
                }

                if (stream.Length > _maximumIgnoreFileBytes)
                {
                    throw new GitException("IgnoreFileTooLarge", null, plan.TargetPath);
                }

                byte[] currentBytes = new byte[(int)stream.Length];
                stream.ReadExactly(currentBytes);
                if (existed == false)
                {
                    if (currentBytes.Length != 0)
                    {
                        throw new GitException("IgnoreTargetAppeared", null, Array.Empty<object>());
                    }
                }
                else if (OriginalBytesMatch(expectedBytes, currentBytes) == false)
                {
                    throw new GitException("IgnoreFileChangedBeforeWriting", null, Array.Empty<object>());
                }

                stream.Seek(0, SeekOrigin.End);
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    stream.Write(additionBytes);
                    stream.Flush(true);
                }
                catch
                {
                    if (existed == true)
                    {
                        stream.SetLength(currentBytes.Length);
                        stream.Flush(true);
                    }

                    throw;
                }
            }
            catch
            {
                if (created == true)
                {
                    File.Delete(plan.TargetPath);
                }

                throw;
            }
        }
    }
}
