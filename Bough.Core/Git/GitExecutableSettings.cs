using System;
using System.IO;
using Bough.Core.Internals;

namespace Bough.Core.Git
{
    public class GitExecutableSettings
    {
        private readonly UserSettingsFile _file;
        private readonly object _saveLock = new();
        private string _configuredPath;
        private GitPullStrategy _defaultPullStrategy;
        private bool _defaultPullIncludesSubmodules;
        private bool _defaultPushIncludesSubmodules;
        private bool _autoFetchEnabled;
        private int _autoFetchIntervalMinutes;
        private bool _pushAfterCommit;

        public static GitExecutableSettings Default { get; } = new GitExecutableSettings();

        public GitExecutableSettings()
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bough", "git-settings.json"))
        {
        }

        public GitExecutableSettings(string filePath)
        {
            _file = new UserSettingsFile(filePath);
            GitExecutableState state = _file.Read<GitExecutableState>();
            _configuredPath = state.Path ?? string.Empty;
            _defaultPullStrategy = NormalizePullStrategy(state.DefaultPullStrategy);
            _defaultPullIncludesSubmodules = state.DefaultPullIncludesSubmodules;
            _defaultPushIncludesSubmodules = state.DefaultPushIncludesSubmodules;
            _autoFetchEnabled = state.AutoFetchEnabled;
            _autoFetchIntervalMinutes = NormalizeAutoFetchInterval(state.AutoFetchIntervalMinutes);
            _pushAfterCommit = state.PushAfterCommit;
        }

        public UserSettingsFile SettingsFile { get { return _file; } }
        public string ConfiguredPath { get { return _configuredPath; } }
        public GitPullStrategy DefaultPullStrategy { get { return _defaultPullStrategy; } }
        public bool DefaultPullIncludesSubmodules { get { return _defaultPullIncludesSubmodules; } }
        public bool DefaultPushIncludesSubmodules { get { return _defaultPushIncludesSubmodules; } }
        public bool PushAfterCommit { get { return _pushAfterCommit; } }
        public bool AutoFetchEnabled
        {
            get
            {
                return _autoFetchEnabled;
            }
        }

        public int AutoFetchIntervalMinutes
        {
            get
            {
                return _autoFetchIntervalMinutes;
            }
        }
        public string ExecutablePath
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_configuredPath) == true)
                {
                    return "git";
                }

                return _configuredPath;
            }
        }

        public void SavePath(string path)
        {
            string selectedPath = path?.Trim() ?? string.Empty;
            if (selectedPath.Length > 0 && Path.IsPathFullyQualified(selectedPath) == false)
            {
                throw new GitException("GitExecutableAbsolutePathRequired", null, selectedPath);
            }

            lock (_saveLock)
            {
                SaveState(selectedPath, _defaultPullStrategy, _defaultPullIncludesSubmodules, _defaultPushIncludesSubmodules, _autoFetchEnabled, _autoFetchIntervalMinutes, _pushAfterCommit);
                _configuredPath = selectedPath;
            }
        }

        public void SaveDefaultPullStrategy(GitPullStrategy strategy)
        {
            if (Enum.IsDefined(strategy) == false)
            {
                throw new ArgumentOutOfRangeException(nameof(strategy), strategy, null);
            }

            lock (_saveLock)
            {
                SaveState(_configuredPath, strategy, _defaultPullIncludesSubmodules, _defaultPushIncludesSubmodules, _autoFetchEnabled, _autoFetchIntervalMinutes, _pushAfterCommit);
                _defaultPullStrategy = strategy;
            }
        }

        internal bool SaveDefaultPullIncludesSubmodules(bool includeSubmodules)
        {
            lock (_saveLock)
            {
                if (_defaultPullIncludesSubmodules == includeSubmodules)
                {
                    return false;
                }

                SaveState(_configuredPath, _defaultPullStrategy, includeSubmodules, _defaultPushIncludesSubmodules, _autoFetchEnabled, _autoFetchIntervalMinutes, _pushAfterCommit);
                _defaultPullIncludesSubmodules = includeSubmodules;
                return true;
            }
        }

        internal void SaveDefaultPushIncludesSubmodules(bool includeSubmodules)
        {
            lock (_saveLock)
            {
                if (_defaultPushIncludesSubmodules == includeSubmodules)
                {
                    return;
                }

                SaveState(_configuredPath, _defaultPullStrategy, _defaultPullIncludesSubmodules, includeSubmodules, _autoFetchEnabled, _autoFetchIntervalMinutes, _pushAfterCommit);
                _defaultPushIncludesSubmodules = includeSubmodules;
            }
        }

        internal void SavePushAfterCommit(bool enabled)
        {
            lock (_saveLock)
            {
                if (_pushAfterCommit == enabled)
                {
                    return;
                }

                SaveState(_configuredPath, _defaultPullStrategy, _defaultPullIncludesSubmodules, _defaultPushIncludesSubmodules, _autoFetchEnabled, _autoFetchIntervalMinutes, enabled);
                _pushAfterCommit = enabled;
            }
        }

        public void SaveAutoFetchSettings(bool enabled, int intervalMinutes)
        {
            if (NormalizeAutoFetchInterval(intervalMinutes) != intervalMinutes)
            {
                throw new ArgumentOutOfRangeException(nameof(intervalMinutes), intervalMinutes, null);
            }

            lock (_saveLock)
            {
                SaveState(_configuredPath, _defaultPullStrategy, _defaultPullIncludesSubmodules, _defaultPushIncludesSubmodules, enabled, intervalMinutes, _pushAfterCommit);
                _autoFetchEnabled = enabled;
                _autoFetchIntervalMinutes = intervalMinutes;
            }
        }

        private static int NormalizeAutoFetchInterval(int intervalMinutes)
        {
            if (intervalMinutes == 1 || intervalMinutes == 5 || intervalMinutes == 10 || intervalMinutes == 30)
            {
                return intervalMinutes;
            }
            return 5;
        }

        private void SaveState(string path, GitPullStrategy strategy, bool pullIncludesSubmodules, bool pushIncludesSubmodules, bool autoFetchEnabled, int autoFetchIntervalMinutes, bool pushAfterCommit)
        {
            if (Path.GetDirectoryName(_file.FilePath) == null)
            {
                throw new GitException("GitExecutableSettingsPathInvalid", null, _file.FilePath);
            }

            GitExecutableState state = new()
            {
                Path = path,
                DefaultPullStrategy = strategy,
                DefaultPullIncludesSubmodules = pullIncludesSubmodules,
                DefaultPushIncludesSubmodules = pushIncludesSubmodules,
                AutoFetchEnabled = autoFetchEnabled,
                AutoFetchIntervalMinutes = autoFetchIntervalMinutes,
                PushAfterCommit = pushAfterCommit
            };
            _file.Write(state);
        }

        private static GitPullStrategy NormalizePullStrategy(GitPullStrategy strategy)
        {
            if (Enum.IsDefined(strategy) == false)
            {
                return GitPullStrategy.FastForwardOnly;
            }

            return strategy;
        }

        private class GitExecutableState
        {
            public string Path { get; set; }
            public GitPullStrategy DefaultPullStrategy { get; set; }
            public bool DefaultPullIncludesSubmodules { get; set; }
            // Files saved before this setting existed have no value and keep this one.
            public bool DefaultPushIncludesSubmodules { get; set; } = true;
            public bool AutoFetchEnabled { get; set; }
            public int AutoFetchIntervalMinutes { get; set; }
            public bool PushAfterCommit { get; set; }
        }
    }
}
