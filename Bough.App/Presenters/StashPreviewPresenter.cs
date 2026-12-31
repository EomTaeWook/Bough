using System;
using System.Threading;
using System.Threading.Tasks;
using Bough.App.ViewModels;
using Bough.Core.Git;
using Bough.Core.Git.Models;

namespace Bough.App.Presenters
{
    public class StashPreviewPresenter
    {
        private readonly StashViewModel _screen;
        private readonly GitStashService _service;
        private GitRepository _pendingRepository;
        private GitStashEntry _pendingEntry;
        private bool _pendingLoadLargeDiff;
        private int _pendingRequestVersion;
        private int _version;
        private Task _consumerTask;
        private CancellationTokenSource _activeCancellation;
        private bool _suspended;
        private bool _resumeNeeded;
        private bool _stopped;

        public StashPreviewPresenter(StashViewModel screen, GitStashService service)
        {
            _screen = screen;
            _service = service;
        }

        public void Request(GitStashEntry entry, bool loadLargeDiff)
        {
            Invalidate();
            _stopped = false;
            _pendingRepository = _screen.CurrentRepository;
            if (_pendingRepository == null)
            {
                return;
            }
            _pendingEntry = entry;
            _pendingLoadLargeDiff = loadLargeDiff;
            _pendingRequestVersion = _screen.RequestVersion;
            if (_suspended)
            {
                _resumeNeeded = true;
                return;
            }
            if (_consumerTask == null)
            {
                _consumerTask = ConsumeAsync();
            }
        }

        public void Invalidate()
        {
            if (IsRequested() == true)
            {
                _stopped = true;
            }
            _version++;
            _pendingEntry = null;
            _pendingRepository = null;
            _resumeNeeded = false;
            _activeCancellation?.Cancel();
        }

        // Other work can stop a preview that is still read. When that work ends without selecting the entry again, the preview starts over.
        public void RestartStopped()
        {
            if (_stopped == false)
            {
                return;
            }
            if (_screen.SelectedStash == null)
            {
                return;
            }
            Request(_screen.SelectedStash, false);
        }

        private bool IsRequested()
        {
            if (_pendingEntry != null)
            {
                return true;
            }
            if (_resumeNeeded == true)
            {
                return true;
            }
            return _activeCancellation != null;
        }

        public void Suspend()
        {
            bool resumeNeeded = _consumerTask != null;
            if (_resumeNeeded)
            {
                resumeNeeded = true;
            }
            Invalidate();
            _suspended = true;
            _resumeNeeded = resumeNeeded;
        }

        public void Resume()
        {
            _suspended = false;
            if (_resumeNeeded == false)
            {
                return;
            }
            _resumeNeeded = false;
            if (_screen.SelectedStash == null)
            {
                return;
            }
            Request(_screen.SelectedStash, false);
        }

        private async Task ConsumeAsync()
        {
            await Task.Yield();
            try
            {
                while (_pendingEntry != null)
                {
                    if (_suspended)
                    {
                        return;
                    }
                    GitRepository repository = _pendingRepository;
                    GitStashEntry entry = _pendingEntry;
                    bool loadLargeDiff = _pendingLoadLargeDiff;
                    int requestVersion = _pendingRequestVersion;
                    int version = _version;
                    _pendingEntry = null;
                    using CancellationTokenSource cancellation = new();
                    _activeCancellation = cancellation;
                    try
                    {
                        if (IsCurrent(repository, entry, requestVersion, version) == false)
                        {
                            continue;
                        }
                        GitStashPreview preview = await Task.Run(() => _service.GetPreviewAsync(repository, entry, loadLargeDiff, cancellation.Token), cancellation.Token);
                        if (IsCurrent(repository, entry, requestVersion, version) == false)
                        {
                            continue;
                        }
                        _screen.ApplyPreviewDisplay(preview);
                    }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                    {
                    }
                    catch (Exception exception)
                    {
                        if (IsCurrent(repository, entry, requestVersion, version))
                        {
                            _screen.ApplyPreviewError(exception, loadLargeDiff);
                        }
                    }
                    finally
                    {
                        _activeCancellation = null;
                    }
                }
            }
            finally
            {
                _consumerTask = null;
            }
        }

        private bool IsCurrent(GitRepository repository, GitStashEntry entry, int requestVersion, int version)
        {
            if (version != _version)
            {
                return false;
            }
            if (_suspended)
            {
                return false;
            }
            if (ReferenceEquals(repository, _screen.CurrentRepository) == false)
            {
                return false;
            }
            if (requestVersion != _screen.RequestVersion)
            {
                return false;
            }
            if (ReferenceEquals(entry, _screen.SelectedStash) == false)
            {
                return false;
            }
            return true;
        }
    }
}
