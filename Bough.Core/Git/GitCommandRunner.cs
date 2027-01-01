using Dignus.DependencyInjection.Attributes;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bough.Core.Git.Models;

namespace Bough.Core.Git
{
    [Injectable(Dignus.DependencyInjection.LifeScope.Transient)]
    public class GitCommandRunner
    {
        private readonly GitExecutableSettings _executableSettings;

        public GitCommandRunner(GitExecutableSettings executableSettings)
        {
            _executableSettings = executableSettings;
        }

        public async Task<GitCommandResult> RunAsync(string workingDirectory, IEnumerable<string> arguments, bool allowFailure = false, CancellationToken cancellationToken = default)
        {
            return await RunWithExecutableAsync(_executableSettings.ExecutablePath, workingDirectory, arguments, allowFailure, cancellationToken);
        }

        // For questions that Git answers with exit code 1 when there is nothing to find. Any other code is a failure to read.
        public async Task<GitCommandResult> RunQueryAsync(string workingDirectory, IEnumerable<string> arguments, CancellationToken cancellationToken = default)
        {
            GitCommandResult result = await RunAsync(workingDirectory, arguments, true, cancellationToken);
            if (result.ExitCode != 0 && result.ExitCode != 1)
            {
                throw CreateFailure(result);
            }
            return result;
        }

        public Task<GitCommandResult> RunWithExecutableAsync(string executablePath, string workingDirectory, IEnumerable<string> arguments, bool allowFailure = false, CancellationToken cancellationToken = default)
        {
            return RunCoreAsync(executablePath, workingDirectory, arguments, null, allowFailure, cancellationToken, null);
        }

        public Task<GitCommandResult> RunWithProgressAsync(string workingDirectory, IEnumerable<string> arguments, IProgress<string> standardErrorProgress, bool allowFailure = false, CancellationToken cancellationToken = default, Action processStarted = null)
        {
            ArgumentNullException.ThrowIfNull(standardErrorProgress);
            return RunCoreAsync(_executableSettings.ExecutablePath, workingDirectory, arguments, standardErrorProgress, allowFailure, cancellationToken, processStarted);
        }

        internal Task<GitCommandResult> RunNonInteractiveAsync(string workingDirectory, IEnumerable<string> arguments, CancellationToken cancellationToken, bool useDefaultSshBatchMode = false)
        {
            return RunCoreAsync(_executableSettings.ExecutablePath, workingDirectory, arguments, null, true, cancellationToken, null, nonInteractive: true, useDefaultSshBatchMode: useDefaultSshBatchMode);
        }

        internal Task<GitCommandResult> RunWithoutRemoteAccessAsync(string workingDirectory, IEnumerable<string> arguments, CancellationToken cancellationToken, string ceilingDirectory = null)
        {
            return RunCoreAsync(_executableSettings.ExecutablePath, workingDirectory, arguments, null, true, cancellationToken, null, disableRemoteAccess: true, ceilingDirectory: ceilingDirectory);
        }

        private async Task<GitCommandResult> RunCoreAsync(string executablePath, string workingDirectory, IEnumerable<string> arguments, IProgress<string> standardErrorProgress, bool allowFailure, CancellationToken cancellationToken, Action processStarted, string standardInput = null, bool nonInteractive = false, bool useDefaultSshBatchMode = false, bool disableRemoteAccess = false, string ceilingDirectory = null)
        {
            ProcessStartInfo startInfo = new()
            {
                FileName = executablePath,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            if (ceilingDirectory != null)
            {
                // An inherited explicit repository would bypass discovery and its ceiling.
                startInfo.Environment.Remove("GIT_DIR");
                startInfo.Environment.Remove("GIT_WORK_TREE");
                startInfo.Environment.Remove("GIT_COMMON_DIR");
                startInfo.Environment.Remove("GIT_INDEX_FILE");
                startInfo.Environment["GIT_CEILING_DIRECTORIES"] = ceilingDirectory;
            }
            if (disableRemoteAccess)
            {
                startInfo.Environment["GIT_NO_LAZY_FETCH"] = "1";
                // Older Git can ignore GIT_NO_LAZY_FETCH. A list of empty entries permits no transport.
                startInfo.Environment["GIT_ALLOW_PROTOCOL"] = ":";
            }
            if (nonInteractive == true)
            {
                startInfo.RedirectStandardInput = true;
                startInfo.Environment["GIT_TERMINAL_PROMPT"] = "false";
                startInfo.Environment["GCM_INTERACTIVE"] = "false";
                startInfo.Environment["GCM_TRACE"] = "0";
                startInfo.Environment["GIT_TRACE"] = "0";
                startInfo.Environment["GIT_TRACE_CURL"] = "0";
                startInfo.Environment["GIT_CURL_VERBOSE"] = "0";
                startInfo.Environment["GIT_ASKPASS"] = string.Empty;
                startInfo.Environment["SSH_ASKPASS"] = string.Empty;
                startInfo.Environment["SSH_ASKPASS_REQUIRE"] = "never";
                // Git/GCM options are scoped to this child process, never saved to Git settings.
                startInfo.ArgumentList.Add("-c");
                startInfo.ArgumentList.Add("credential.interactive=false");
                startInfo.ArgumentList.Add("-c");
                startInfo.ArgumentList.Add("core.askPass=");
                if (useDefaultSshBatchMode == true)
                {
                    // Do not replace a wrapper introduced since Core checked the transport.
                    if (startInfo.Environment.TryGetValue("GIT_SSH", out string sshExecutable) == true)
                    {
                        if (string.IsNullOrWhiteSpace(sshExecutable) == false)
                        {
                            throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                        }
                    }
                    if (startInfo.Environment.TryGetValue("GIT_SSH_COMMAND", out string sshCommand) == true)
                    {
                        if (string.IsNullOrWhiteSpace(sshCommand) == false)
                        {
                            throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                        }
                    }
                    if (startInfo.Environment.TryGetValue("GIT_SSH_VARIANT", out string sshVariant) == true)
                    {
                        if (string.IsNullOrWhiteSpace(sshVariant) == false)
                        {
                            if (sshVariant != "ssh")
                            {
                                throw new GitException("RemoteAutoFetchConfigurationUnavailable", null, Array.Empty<object>());
                            }
                        }
                    }
                    startInfo.Environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";
                    startInfo.Environment["GIT_SSH_VARIANT"] = "ssh";
                }
            }
            if (standardInput != null)
            {
                startInfo.RedirectStandardInput = true;
                startInfo.StandardInputEncoding = new UTF8Encoding(false);
            }

            foreach (string argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using Process process = new();
            process.StartInfo = startInfo;

            try
            {
                process.Start();
            }
            catch (InvalidOperationException exception)
            {
                throw new GitException(GitException.ProcessStartFailedCode, exception, executablePath);
            }
            catch (System.ComponentModel.Win32Exception exception)
            {
                throw new GitException(GitException.ProcessStartFailedCode, exception, executablePath);
            }

            using GitProcessGroup processGroup = new(process);
            using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task<string> outputTask = null;
            Task<string> errorTask = null;
            bool finished = false;
            try
            {
                processStarted?.Invoke();

                if (nonInteractive == true)
                {
                    process.StandardInput.Close();
                }

                outputTask = process.StandardOutput.ReadToEndAsync(reading.Token);
                if (standardErrorProgress == null)
                {
                    errorTask = process.StandardError.ReadToEndAsync(reading.Token);
                }
                else
                {
                    errorTask = ReadErrorWithProgressAsync(process.StandardError, standardErrorProgress, reading.Token);
                }

                if (standardInput != null)
                {
                    await process.StandardInput.WriteAsync(standardInput.AsMemory(), cancellationToken);
                    await process.StandardInput.FlushAsync(cancellationToken);
                    process.StandardInput.Close();
                }

                await process.WaitForExitAsync(cancellationToken);
                await Task.WhenAll(outputTask, errorTask);
                finished = true;
                GitCommandResult result = new(process.ExitCode, await outputTask, await errorTask);

                if (allowFailure == false)
                {
                    if (result.ExitCode != 0)
                    {
                        throw CreateFailure(result);
                    }
                }

                return result;
            }
            finally
            {
                if (finished == false)
                {
                    await processGroup.StopAsync();
                    await StopReadingAsync(reading, outputTask, errorTask);
                }
            }
        }

        private static GitException CreateFailure(GitCommandResult result)
        {
            string error = result.Error.Trim();
            if (error.Length == 0)
            {
                return new GitException(GitException.ExitWithoutErrorMessageCode, null, result.ExitCode);
            }
            return new GitException(error);
        }

        // Waits until the output is no longer read. The caller still reports why Git was stopped, not a failure of the reading.
        private static async Task StopReadingAsync(CancellationTokenSource reading, Task outputTask, Task errorTask)
        {
            reading.Cancel();
            if (outputTask != null)
            {
                await outputTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            if (errorTask != null)
            {
                await errorTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        private static async Task<string> ReadErrorWithProgressAsync(StreamReader reader, IProgress<string> progress, CancellationToken cancellationToken)
        {
            StringBuilder output = new();
            StringBuilder line = new();
            char[] buffer = new char[4096];
            while (true)
            {
                int count = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
                if (count == 0)
                {
                    break;
                }
                output.Append(buffer, 0, count);
                for (int index = 0; index < count; index++)
                {
                    char character = buffer[index];
                    if (character == '\r' || character == '\n')
                    {
                        if (line.Length > 0)
                        {
                            progress.Report(line.ToString());
                            line.Clear();
                        }
                        continue;
                    }
                    if (line.Length < 512)
                    {
                        line.Append(character);
                    }
                }
            }
            if (line.Length > 0)
            {
                progress.Report(line.ToString());
            }
            return output.ToString();
        }

        public Task<GitCommandResult> RunWithInputAsync(string workingDirectory, IEnumerable<string> arguments, string standardInput, CancellationToken cancellationToken = default)
        {
            if (standardInput == null)
            {
                throw new ArgumentNullException(nameof(standardInput));
            }

            return RunCoreAsync(_executableSettings.ExecutablePath, workingDirectory, arguments, null, false, cancellationToken, null, standardInput);
        }

        public async Task<byte[]> RunBytesAsync(string workingDirectory, IEnumerable<string> arguments, int maxBytes, CancellationToken cancellationToken = default)
        {
            if (maxBytes < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            ProcessStartInfo startInfo = new()
            {
                FileName = _executableSettings.ExecutablePath,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            foreach (string argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using Process process = new();
            process.StartInfo = startInfo;
            try
            {
                process.Start();
            }
            catch (InvalidOperationException exception)
            {
                throw new GitException(GitException.ProcessStartFailedCode, exception, startInfo.FileName);
            }
            catch (System.ComponentModel.Win32Exception exception)
            {
                throw new GitException(GitException.ProcessStartFailedCode, exception, startInfo.FileName);
            }

            using GitProcessGroup processGroup = new(process);
            using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task<string> standardErrorTask = null;
            bool finished = false;
            try
            {
                standardErrorTask = process.StandardError.ReadToEndAsync(reading.Token);
                using MemoryStream output = new();
                byte[] buffer = new byte[81920];
                int count;
                while ((count = await process.StandardOutput.BaseStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    if (output.Length + count > maxBytes)
                    {
                        throw new GitOutputLimitException(maxBytes);
                    }

                    output.Write(buffer, 0, count);
                }

                await process.WaitForExitAsync(cancellationToken);
                string standardError = await standardErrorTask;
                finished = true;
                if (process.ExitCode != 0)
                {
                    standardError = standardError.Trim();
                    if (standardError.Length == 0)
                    {
                        throw new GitException(GitException.ExitWithoutErrorMessageCode, null, process.ExitCode);
                    }

                    throw new GitException(standardError);
                }

                return output.ToArray();
            }
            finally
            {
                if (finished == false)
                {
                    await processGroup.StopAsync();
                    await StopReadingAsync(reading, null, standardErrorTask);
                }
            }
        }
    }
}
