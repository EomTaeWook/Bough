using System;
using System.Threading;
using System.Threading.Tasks;
using Bough.Core.Git;
using Bough.Core.Git.Models;

namespace Bough.App.Presenters
{
    public class HistoryCommitPresenter
    {
        private readonly GitCommitInspectionService _inspectionService;
        private readonly GitCommitMessageService _messageService;
        private CancellationTokenSource _commitCancellation;
        private CancellationTokenSource _changesCancellation;
        private Task _lastRead = Task.CompletedTask;
        private int _requestVersion;

        public HistoryCommitPresenter(GitCommitInspectionService inspectionService, GitCommitMessageService messageService)
        {
            _inspectionService = inspectionService;
            _messageService = messageService;
        }

        public void Invalidate()
        {
            _requestVersion++;
            _commitCancellation?.Cancel();
        }

        public bool IsCurrent(int requestVersion)
        {
            return requestVersion == _requestVersion;
        }

        // A newer selection cancels the running read and starts after it has ended, so the reads of one commit run at a time.
        public Task<HistoryCommitResult> LoadAsync(GitRepository repository, string commitHash)
        {
            int requestVersion = ++_requestVersion;
            _commitCancellation?.Cancel();
            _changesCancellation?.Cancel();
            Task<HistoryCommitResult> read = ReadCommitAsync(_lastRead, requestVersion, repository, commitHash);
            _lastRead = read;
            return read;
        }

        // The caller compares its own selection before it uses the result or the error.
        public Task<GitCommitFileChanges> GetChangedFilesAsync(GitRepository repository, string commitHash, string parentHash)
        {
            _changesCancellation?.Cancel();
            Task<GitCommitFileChanges> read = ReadChangesAsync(_lastRead, repository, commitHash, parentHash);
            _lastRead = read;
            return read;
        }

        private async Task<HistoryCommitResult> ReadCommitAsync(Task previous, int requestVersion, GitRepository repository, string commitHash)
        {
            using CancellationTokenSource cancellation = new();
            _commitCancellation = cancellation;
            CancellationToken token = cancellation.Token;
            try
            {
                await previous.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
                Task<GitCommitInspection> inspectionRead = Task.Run(() => _inspectionService.GetCommitAsync(repository, commitHash, token), token);
                Task<string> messageRead = Task.Run(() => _messageService.GetMessageAsync(repository, commitHash, token), token);
                await Task.WhenAll(inspectionRead, messageRead);
                return new HistoryCommitResult(requestVersion, IsCurrent(requestVersion), await inspectionRead, await messageRead, null);
            }
            catch (Exception exception)
            {
                return new HistoryCommitResult(requestVersion, IsCurrent(requestVersion), null, null, exception);
            }
            finally
            {
                if (ReferenceEquals(_commitCancellation, cancellation) == true)
                {
                    _commitCancellation = null;
                }
            }
        }

        private async Task<GitCommitFileChanges> ReadChangesAsync(Task previous, GitRepository repository, string commitHash, string parentHash)
        {
            using CancellationTokenSource cancellation = new();
            _changesCancellation = cancellation;
            CancellationToken token = cancellation.Token;
            try
            {
                await previous.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
                return await Task.Run(() => _inspectionService.GetChangedFilesAsync(repository, commitHash, parentHash, token), token);
            }
            finally
            {
                if (ReferenceEquals(_changesCancellation, cancellation) == true)
                {
                    _changesCancellation = null;
                }
            }
        }
    }

    public class HistoryCommitResult
    {
        public HistoryCommitResult(int requestVersion, bool isCurrent, GitCommitInspection inspection, string message, Exception error)
        {
            RequestVersion = requestVersion;
            IsCurrent = isCurrent;
            Inspection = inspection;
            Message = message;
            Error = error;
        }

        public int RequestVersion { get; }
        public bool IsCurrent { get; }
        public GitCommitInspection Inspection { get; }
        public string Message { get; }
        public Exception Error { get; }
    }
}
