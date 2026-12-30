using System;
using System.Threading;
using System.Threading.Tasks;
using Bough.Core.Git;
using Bough.Core.Git.Models;

namespace Bough.App.Presenters
{
    public delegate Task<bool> ReferenceBranchRunner(Func<Task<GitRepository>> action);

    public class ReferenceMutationPresenter
    {
        private readonly GitReferenceService _referenceService;
        private readonly GitCommitActionService _actionService;
        private readonly GitOperationQueue _operationQueue;

        public ReferenceMutationPresenter(GitReferenceService referenceService, GitCommitActionService actionService,
            GitOperationQueue operationQueue)
        {
            _referenceService = referenceService ?? throw new ArgumentNullException(nameof(referenceService));
            _actionService = actionService ?? throw new ArgumentNullException(nameof(actionService));
            _operationQueue = operationQueue ?? throw new ArgumentNullException(nameof(operationQueue));
        }

        public Task<bool> DeleteLocalBranchAsync(GitRepository repository, GitLocalBranch branch, string operationName,
            Func<Task<bool>> applyResult)
        {
            return RunDeletionAsync(repository, operationName,
                token => _referenceService.DeleteLocalBranchAsync(repository, branch, token), applyResult);
        }

        public Task<GitRemoteBranchDeletionPreview> GetRemoteBranchDeletionPreviewAsync(GitRepository repository, GitRemoteBranch branch)
        {
            return Task.Run(() => _referenceService.GetRemoteBranchDeletionPreviewAsync(repository, branch));
        }

        // applyResult receives why the entry in the local list was kept, or null when it was removed.
        public Task<bool> DeleteRemoteBranchAsync(GitRepository repository, GitRemoteBranchDeletionPreview preview, string operationName,
            Func<GitException, Task<bool>> applyResult)
        {
            return _operationQueue.EnqueueAsync(repository.RootPath, operationName, async token =>
            {
                token.ThrowIfCancellationRequested();
                GitException cleanupError = await _referenceService.DeleteRemoteBranchAsync(repository, preview, token);
                return await applyResult(cleanupError);
            });
        }

        public Task<bool> CreateTagAsync(GitRepository repository, string name, string commitHash, string operationName,
            Func<Task<bool>> applyResult)
        {
            return _operationQueue.EnqueueAsync(repository.RootPath, operationName, async token =>
            {
                token.ThrowIfCancellationRequested();
                await _referenceService.CreateLightweightTagAsync(repository, name, commitHash);
                return await applyResult();
            });
        }

        public Task<GitRemoteTagDeletionPreview> GetRemoteTagDeletionPreviewAsync(GitRepository repository, GitTag tag,
            string remoteName, CancellationToken cancellationToken = default)
        {
            return _referenceService.GetRemoteTagDeletionPreviewAsync(repository, tag.Name, remoteName, cancellationToken);
        }

        public Task<bool> DeleteLocalTagAsync(GitRepository repository, GitTag tag, string operationName,
            Func<Task<bool>> applyResult)
        {
            return RunDeletionAsync(repository, operationName,
                token => _referenceService.DeleteLocalTagAsync(repository, tag, token), applyResult);
        }

        public Task<bool> DeleteRemoteTagAsync(GitRepository repository, GitRemoteTagDeletionPreview preview, string operationName,
            Func<Task<bool>> applyResult)
        {
            return RunDeletionAsync(repository, operationName,
                token => _referenceService.DeleteRemoteTagAsync(repository, preview, token), applyResult);
        }

        public Task<bool> PushTagAsync(GitRepository repository, GitTag tag, string remoteName, string pushUrl, string operationName)
        {
            return _operationQueue.EnqueueAsync(repository.RootPath, operationName, cancellationToken => Task.Run(() => _referenceService.PushTagAsync(repository, tag, remoteName, pushUrl, cancellationToken), cancellationToken));
        }

        public Task<bool> RenameLocalBranchAsync(GitRepository repository, GitReferenceRenameRequest request,
            string operationName, Func<GitReferenceRenameResult, Task<bool>> applyResult)
        {
            return RunRenameAsync(repository, operationName,
                token => _referenceService.RenameLocalBranchAsync(repository, request, token), applyResult);
        }

        public Task<bool> RenameLocalTagAsync(GitRepository repository, GitReferenceRenameRequest request,
            string operationName, Func<GitReferenceRenameResult, Task<bool>> applyResult)
        {
            return RunRenameAsync(repository, operationName,
                token => _referenceService.RenameLocalTagAsync(repository, request, token), applyResult);
        }

        private Task<bool> RunRenameAsync(GitRepository repository, string operationName,
            Func<CancellationToken, Task<GitReferenceRenameResult>> action, Func<GitReferenceRenameResult, Task<bool>> applyResult)
        {
            return _operationQueue.EnqueueAsync(repository.RootPath, operationName, async token =>
            {
                token.ThrowIfCancellationRequested();
                GitReferenceRenameResult result = await action(token);
                return await applyResult(result);
            });
        }

        public Task<bool> CreateFromBranchAsync(GitRepository repository, GitLocalBranch branch, string newName,
            string operationName, ReferenceBranchRunner runAndApply)
        {
            return RunBranchChangeAsync(repository, operationName,
                () => _actionService.CreateFromBranchAsync(repository, branch.Name, branch.CommitHash, newName, true), runAndApply);
        }

        public Task<bool> TrackRemoteAsync(GitRepository repository, GitRemoteBranch branch, string localName,
            string operationName, ReferenceBranchRunner runAndApply)
        {
            return RunBranchChangeAsync(repository, operationName,
                () => _actionService.TrackRemoteAsync(repository, branch, localName), runAndApply);
        }

        public Task<bool> CreateBranchAsync(GitRepository repository, string name, string commitHash, string operationName,
            ReferenceBranchRunner runAndApply)
        {
            return RunBranchChangeAsync(repository, operationName,
                () => _referenceService.CreateBranchAsync(repository, name, commitHash), runAndApply);
        }

        private Task<bool> RunDeletionAsync(GitRepository repository, string operationName,
            Func<CancellationToken, Task> action, Func<Task<bool>> applyResult)
        {
            return _operationQueue.EnqueueAsync(repository.RootPath, operationName, async token =>
            {
                token.ThrowIfCancellationRequested();
                await action(token);
                return await applyResult();
            });
        }

        private Task<bool> RunBranchChangeAsync(GitRepository repository, string operationName,
            Func<Task<GitRepository>> action, ReferenceBranchRunner runAndApply)
        {
            return _operationQueue.EnqueueAsync(repository.RootPath, operationName, async token =>
            {
                token.ThrowIfCancellationRequested();
                return await runAndApply(action);
            });
        }
    }
}
