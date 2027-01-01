using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Bough.App.Internals;
using Bough.Core.Git;
using Bough.Core.Git.Models;

namespace Bough.App.Views
{
    public partial class LargeFileStageWindow : Window
    {
        private CancellationToken _cancellationToken;

        public LargeFileStageWindow()
        {
            InitializeComponent();
        }

        // continueText is null when the files cannot be used without Git LFS.
        public LargeFileStageWindow(IReadOnlyList<GitLargeFileCandidate> files, string title, string description, string continueText, string lfsText, string cancelText)
            : this()
        {
            if (files == null)
            {
                throw new ArgumentNullException(nameof(files));
            }

            Title = title;
            Heading.Text = title;
            Description.Text = description;
            ContinueButton.Content = continueText;
            LfsButton.Content = lfsText;
            CancelButton.Content = cancelText;
            FilesList.ItemsSource = files;
            if (continueText == null)
            {
                ContinueButton.IsVisible = false;
                LfsButton.Classes.Add("primary");
            }
            Opened += OnOpened;
        }

        public async Task<LargeFileChoice> ShowForAsync(Window owner, CancellationToken cancellationToken)
        {
            _cancellationToken = cancellationToken;
            if (cancellationToken.IsCancellationRequested == true)
            {
                return LargeFileChoice.Cancel;
            }

            using CancellationTokenRegistration registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(() =>
            {
                if (IsVisible == true)
                {
                    Close(LargeFileChoice.Cancel);
                }
            }));
            return await ShowDialog<LargeFileChoice>(owner);
        }

        private void OnOpened(object sender, EventArgs eventArgs)
        {
            if (_cancellationToken.IsCancellationRequested == true)
            {
                Close(LargeFileChoice.Cancel);
                return;
            }

            CancelButton.Focus();
        }

        private void ContinueClicked(object sender, RoutedEventArgs eventArgs)
        {
            Close(LargeFileChoice.Continue);
        }

        private void LfsClicked(object sender, RoutedEventArgs eventArgs)
        {
            Close(LargeFileChoice.UseLfs);
        }

        private void CancelClicked(object sender, RoutedEventArgs eventArgs)
        {
            Close(LargeFileChoice.Cancel);
        }
    }
}
