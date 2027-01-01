using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dignus.Collections;
using Bough.Core.Git.Models;
using Bough.Core.Internals;

namespace Bough.Core.Git
{
    public class GitSettingsService
    {
        // The name is already stored when the email could not be stored.
        public const string AuthorEmailFailedCode = "GitAuthorEmailSaveFailed";
        private static readonly string[] _versionArguments = new string[] { "--version" };
        private static readonly string[] _remoteArguments = new string[] { "remote" };
        private readonly GitCommandRunner _runner;
        private readonly GitExecutableSettings _executableSettings;

        public GitSettingsService(GitCommandRunner runner)
            : this(runner, GitExecutableSettings.Default)
        {
        }

        public GitSettingsService(GitCommandRunner runner, GitExecutableSettings executableSettings)
        {
            _runner = runner;
            _executableSettings = executableSettings;
        }

        public string ConfiguredGitPath { get { return _executableSettings.ConfiguredPath; } }
        public GitPullStrategy DefaultPullStrategy { get { return _executableSettings.DefaultPullStrategy; } }
        public event Action<GitPullStrategy> DefaultPullStrategyChanged;
        public bool DefaultPullIncludesSubmodules { get { return _executableSettings.DefaultPullIncludesSubmodules; } }
        public event Action<bool> DefaultPullIncludesSubmodulesChanged;
        public bool DefaultPushIncludesSubmodules { get { return _executableSettings.DefaultPushIncludesSubmodules; } }
        public bool PushAfterCommit { get { return _executableSettings.PushAfterCommit; } }
        public bool AutoFetchEnabled
        {
            get
            {
                return _executableSettings.AutoFetchEnabled;
            }
        }

        public int AutoFetchIntervalMinutes
        {
            get
            {
                return _executableSettings.AutoFetchIntervalMinutes;
            }
        }
        public event Action AutoFetchSettingsChanged;

        public void SaveAutoFetchSettings(bool enabled, int intervalMinutes)
        {
            if (AutoFetchEnabled == enabled && AutoFetchIntervalMinutes == intervalMinutes)
            {
                return;
            }
            _executableSettings.SaveAutoFetchSettings(enabled, intervalMinutes);
            AutoFetchSettingsChanged?.Invoke();
        }

        public void SaveDefaultPullStrategy(GitPullStrategy strategy)
        {
            if (_executableSettings.DefaultPullStrategy == strategy)
            {
                return;
            }

            _executableSettings.SaveDefaultPullStrategy(strategy);
            DefaultPullStrategyChanged?.Invoke(strategy);
        }

        public void SaveDefaultPullIncludesSubmodules(bool includeSubmodules)
        {
            if (_executableSettings.SaveDefaultPullIncludesSubmodules(includeSubmodules) == false)
            {
                return;
            }

            DefaultPullIncludesSubmodulesChanged?.Invoke(includeSubmodules);
        }

        public void SaveDefaultPushIncludesSubmodules(bool includeSubmodules)
        {
            _executableSettings.SaveDefaultPushIncludesSubmodules(includeSubmodules);
        }

        public void SavePushAfterCommit(bool enabled)
        {
            _executableSettings.SavePushAfterCommit(enabled);
        }

        public async Task<string> TestGitAsync(string candidatePath, CancellationToken cancellationToken = default)
        {
            string executable = "git";
            if (string.IsNullOrWhiteSpace(candidatePath) == false)
            {
                executable = candidatePath.Trim();
            }
            if (executable != "git" && Path.IsPathFullyQualified(executable) == false)
            {
                throw new GitException("GitExecutableAbsolutePathRequired", null, candidatePath);
            }
            if (executable != "git" && File.Exists(executable) == false)
            {
                throw new GitException("GitExecutableNotFound", null, executable);
            }

            GitCommandResult result = await _runner.RunWithExecutableAsync(executable, Directory.GetCurrentDirectory(), _versionArguments, false, cancellationToken);
            string version = result.Output.Trim();
            if (version.StartsWith("git version ", StringComparison.OrdinalIgnoreCase) == false)
            {
                throw new GitException("GitExecutableVersionInvalid", null, version);
            }

            return version;
        }

        public async Task<string> SaveGitPathAsync(string candidatePath, CancellationToken cancellationToken = default)
        {
            string selectedPath = candidatePath?.Trim() ?? string.Empty;
            string version = await TestGitAsync(selectedPath, cancellationToken);
            if (selectedPath == "git")
            {
                selectedPath = string.Empty;
            }
            _executableSettings.SavePath(selectedPath);
            return version;
        }

        public async Task<GitSettingsSnapshot> GetSnapshotAsync(GitRepository repository, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            string localName = await ReadConfigAsync(repository, "--local", "user.name", cancellationToken);
            string localEmail = await ReadConfigAsync(repository, "--local", "user.email", cancellationToken);
            string globalName = await ReadConfigAsync(repository, "--global", "user.name", cancellationToken);
            string globalEmail = await ReadConfigAsync(repository, "--global", "user.email", cancellationToken);

            ArrayQueue<GitRemote> remotes = [];
            GitCommandResult remoteResult = await _runner.RunAsync(repository.RootPath, _remoteArguments, false, cancellationToken);
            foreach (string name in remoteResult.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                GitCommandResult urlResult = await _runner.RunAsync(repository.RootPath, new string[] { "remote", "get-url", "--", name }, true, cancellationToken);
                string url = string.Empty;
                if (urlResult.ExitCode == 0)
                {
                    url = GitHubAccountService.MaskUrl(urlResult.Output.TrimEnd('\n', '\r')) ?? string.Empty;
                }
                remotes.Add(new GitRemote(name, url, Array.Empty<GitRemoteBranch>()));
            }

            return new GitSettingsSnapshot(localName, localEmail, globalName, globalEmail, remotes.ToArray());
        }

        public async Task SaveAuthorAsync(GitRepository repository, bool global, string name, string email, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(repository);
            string scope = "--local";
            if (global == true)
            {
                scope = "--global";
            }
            await WriteConfigAsync(repository, scope, "user.name", name, cancellationToken);
            try
            {
                await WriteConfigAsync(repository, scope, "user.email", email, cancellationToken);
            }
            catch (Exception exception)
            {
                throw new GitException(AuthorEmailFailedCode, exception, Array.Empty<object>());
            }
        }

        private async Task<string> ReadConfigAsync(GitRepository repository, string scope, string key, CancellationToken cancellationToken)
        {
            GitCommandResult result = await _runner.RunAsync(repository.RootPath, new string[] { "config", scope, "--get", key }, true, cancellationToken);
            if (result.ExitCode == 0)
            {
                return result.Output.TrimEnd('\r', '\n');
            }
            if (result.ExitCode == 1)
            {
                return string.Empty;
            }

            throw new GitException("GitConfigReadFailed", null, scope, key, result.Error.Trim());
        }

        private async Task WriteConfigAsync(GitRepository repository, string scope, string key, string value, CancellationToken cancellationToken)
        {
            string input = value?.Trim() ?? string.Empty;
            if (input.Length == 0)
            {
                GitCommandResult unsetResult = await _runner.RunAsync(repository.RootPath, new string[] { "config", scope, "--unset-all", key }, true, cancellationToken);
                if (unsetResult.ExitCode != 0 && unsetResult.ExitCode != 5)
                {
                    throw new GitException("GitConfigUnsetFailed", null, scope, key, unsetResult.Error.Trim());
                }

                return;
            }

            await _runner.RunAsync(repository.RootPath, new string[] { "config", scope, key, input }, false, cancellationToken);
        }
    }
}
