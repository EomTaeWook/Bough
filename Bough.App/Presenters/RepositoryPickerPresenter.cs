using Bough.App.ViewModels;
using Bough.App.ViewModels.Models;
using Bough.Core.Git;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Bough.App.Presenters
{
    public class RepositoryPickerPresenter
    {
        private readonly GitRepositoryService _repositoryService;
        private readonly RepositoryListViewModel _repositoryList;
        private readonly SemaphoreSlim _readSlots = new(4, 4);
        private CancellationTokenSource _cancellation;

        public RepositoryPickerPresenter(GitRepositoryService repositoryService, RepositoryListViewModel repositoryList)
        {
            _repositoryService = repositoryService;
            _repositoryList = repositoryList;
        }

        public async Task OpenAsync()
        {
            Close();
            using CancellationTokenSource cancellation = new();
            _cancellation = cancellation;
            try
            {
                RepositoryItem[] items = _repositoryList.RepositoryGroups.SelectMany(group => group.Repositories).ToArray();
                await Task.WhenAll(items.Select(item => ReadAsync(item, cancellation.Token)));
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested == true)
            {
                // The picker closed while rows were waiting for a slot or reading Git.
            }
            finally
            {
                if (_cancellation == cancellation)
                {
                    _cancellation = null;
                }
            }
        }

        public void Close()
        {
            _cancellation?.Cancel();
        }

        private async Task ReadAsync(RepositoryItem item, CancellationToken cancellationToken)
        {
            // A slow filesystem lookup keeps its slot across close and reopen until it actually returns.
            await _readSlots.WaitAsync(cancellationToken);
            bool hasStagedChanges;
            try
            {
                hasStagedChanges = await Task.Run(() => _repositoryService.HasStagedChangesAsync(item.RootPath, cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested == true)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                hasStagedChanges = false;
            }
            finally
            {
                _readSlots.Release();
            }

            if (cancellationToken.IsCancellationRequested == true)
            {
                return;
            }

            item.HasStagedChanges = hasStagedChanges;
        }
    }
}
