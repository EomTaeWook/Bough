using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Bough.App.ViewModels;
using Bough.App.Localization;
using Bough.App.ViewModels.Models;
using Bough.Core.Git;
using Bough.Core.Git.Models;
using Bough.App.Internals;

namespace Bough.App.Views
{
    public partial class ReferenceExplorerView : UserControl
    {
        private ReferenceTreeNode _menuNode;
        private string _menuRepositoryRoot;
        private string _menuHeadCommitHash;
        private int _clipboardRequestVersion;

        public ReferenceExplorerView()
        {
            InitializeComponent();
            LanguageChangeBinding.Bind(this, () => (DataContext as ReferenceExplorerViewModel)?.Strings);
            ReferenceTree.AddHandler(InputElement.PointerPressedEvent, TreeNodePointerPressed, RoutingStrategies.Bubble, true);
            DataContextChanged += (_, _) =>
            {
                _clipboardRequestVersion++;
            };
            DetachedFromVisualTree += (_, _) =>
            {
                _clipboardRequestVersion++;
            };
        }

        // Only the rows on the screen exist, so the tree cannot find the row of a node that is further away.
        private void TreeSelectionChanged(object sender, SelectionChangedEventArgs eventArgs)
        {
            Dispatcher.UIThread.Post(() => ScrollToTreeNode(ReferenceTree, ReferenceTree.SelectedItem), DispatcherPriority.Loaded);
        }

        private static bool ScrollToTreeNode(ItemsControl parent, object node)
        {
            if (node == null)
            {
                return false;
            }
            if (parent.Items.Contains(node) == true)
            {
                parent.ScrollIntoView(node);
                return true;
            }
            return parent.GetRealizedContainers().OfType<ItemsControl>().Any(child => ScrollToTreeNode(child, node));
        }

        private void TreeNodeTapped(object sender, TappedEventArgs eventArgs)
        {
            if (sender is not Border border)
            {
                return;
            }
            if (border.DataContext is not ReferenceTreeNode node)
            {
                return;
            }
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            viewModel.SelectedTreeNode = node;
            if (node.Kind == ReferenceTreeNodeKind.Branch)
            {
                return;
            }
            if (node.Kind == ReferenceTreeNodeKind.RemoteBranch)
            {
                return;
            }
            ActivateNonBranchNode(viewModel, node);
        }

        private void TreeNodePointerPressed(object sender, PointerPressedEventArgs eventArgs)
        {
            if (eventArgs.Source is not Control source)
            {
                return;
            }
            ReferenceTreeNode node = FindTreeNode(source);
            if (node == null)
            {
                return;
            }
            if (eventArgs.GetCurrentPoint(ReferenceTree).Properties.IsRightButtonPressed)
            {
                _menuNode = node;
                _menuRepositoryRoot = (DataContext as ReferenceExplorerViewModel)?.CurrentRepository?.RootPath;
            }
        }

        private async void TreeNodeDoubleTapped(object sender, TappedEventArgs eventArgs)
        {
            if (sender is not Border border)
            {
                return;
            }
            if (border.DataContext is not ReferenceTreeNode node)
            {
                return;
            }
            if (node.Kind != ReferenceTreeNodeKind.Branch && node.Kind != ReferenceTreeNodeKind.RemoteBranch)
            {
                return;
            }
            eventArgs.Handled = true;
            await ActivateBranchNodeAsync(node);
        }

        private static ReferenceTreeNode FindTreeNode(Control source)
        {
            if (source.DataContext is ReferenceTreeNode node)
            {
                return node;
            }
            foreach (Control ancestor in source.GetVisualAncestors().OfType<Control>())
            {
                if (ancestor.DataContext is ReferenceTreeNode ancestorNode)
                {
                    return ancestorNode;
                }
            }
            return null;
        }

        private void IgnoreTreeTap(object sender, TappedEventArgs eventArgs)
        {
            eventArgs.Handled = true;
        }

        private async void TreeKeyDown(object sender, KeyEventArgs eventArgs)
        {
            if (eventArgs.Source is Button)
            {
                return;
            }
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (eventArgs.Key != Key.Enter)
            {
                return;
            }
            if (viewModel.SelectedTreeNode == null)
            {
                return;
            }

            eventArgs.Handled = true;
            ReferenceTreeNode node = viewModel.SelectedTreeNode;
            if (node.Kind == ReferenceTreeNodeKind.Branch)
            {
                await ActivateBranchNodeAsync(node);
                return;
            }
            if (node.Kind == ReferenceTreeNodeKind.RemoteBranch)
            {
                await ActivateBranchNodeAsync(node);
                return;
            }
            ActivateNonBranchNode(viewModel, node);
        }

        private async Task ActivateBranchNodeAsync(ReferenceTreeNode node)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (node == null)
            {
                return;
            }

            viewModel.SelectedTreeNode = node;
            if (node.Kind == ReferenceTreeNodeKind.Branch)
            {
                await viewModel.SwitchBranchAsync(node.Target as GitLocalBranch);
                return;
            }
            if (node.Kind == ReferenceTreeNodeKind.RemoteBranch)
            {
                await CheckoutRemoteBranchAsync(viewModel, (GitRemoteBranch)node.Target, viewModel.CurrentRepository?.RootPath);
            }
        }

        private void ActivateNonBranchNode(ReferenceExplorerViewModel viewModel, ReferenceTreeNode node)
        {
            if (node.Kind == ReferenceTreeNodeKind.Branch)
            {
                return;
            }
            if (node.Kind == ReferenceTreeNodeKind.RemoteBranch)
            {
                return;
            }
            if (node.IsStashSection == true)
            {
                viewModel.OpenStashes();
                return;
            }
            if (node.Kind == ReferenceTreeNodeKind.Section || node.Kind == ReferenceTreeNodeKind.Remote)
            {
                node.IsExpanded = node.IsExpanded == false;
                return;
            }
            if (node.Kind == ReferenceTreeNodeKind.Tag)
            {
                viewModel.SelectTag((GitTag)node.Target);
                return;
            }
            if (node.Kind == ReferenceTreeNodeKind.Stash)
            {
                viewModel.SelectStash((GitStashEntry)node.Target);
            }
        }

        private void TreeContextOpened(object sender, RoutedEventArgs eventArgs)
        {
            ReferenceTreeNode pointerNode = _menuNode;
            string pointerRepositoryRoot = _menuRepositoryRoot;
            _menuNode = null;
            _menuRepositoryRoot = null;
            if (sender is not ContextMenu menu)
            {
                return;
            }
            ReferenceTreeNode node = menu.Tag as ReferenceTreeNode;
            if (node == null)
            {
                node = pointerNode;
            }
            if (node == null)
            {
                node = menu.DataContext as ReferenceTreeNode;
            }
            if (node == null)
            {
                if (menu.PlacementTarget is Control target)
                {
                    node = FindTreeNode(target);
                }
            }
            if (node == null)
            {
                menu.Close();
                return;
            }
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                menu.Close();
                return;
            }
            if (viewModel.CurrentRepository == null)
            {
                menu.Close();
                return;
            }
            if (pointerRepositoryRoot != null)
            {
                StringComparison pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (string.Equals(pointerRepositoryRoot, viewModel.CurrentRepository.RootPath, pathComparison) == false)
                {
                    menu.Close();
                    return;
                }
            }

            _menuNode = node;
            _menuRepositoryRoot = viewModel.CurrentRepository.RootPath;
            _menuHeadCommitHash = viewModel.HeadCommitHash;
            viewModel.SelectedTreeNode = node;
            if (node.IsEmpty == true)
            {
                menu.Close();
                return;
            }
            MenuItem[] items = menu.Items.OfType<MenuItem>().ToArray();
            if (items.Length < 15)
            {
                menu.Close();
                return;
            }
            foreach (MenuItem item in items)
            {
                item.DataContext = node;
                item.CommandParameter = viewModel.CurrentRepository.RootPath;
                item.Tag = node;
            }

            items[0].Header = viewModel.ReferenceText("ReferenceCreateBranch");
            items[1].Header = viewModel.ReferenceText("ReferenceCreateTag");
            items[2].Header = viewModel.ReferenceText("ReferenceOpenStashes");
            items[3].Header = viewModel.ReferenceText("ReferenceSwitchBranch");
            items[4].Header = viewModel.ReferenceText("ReferenceCreateFromBranch");
            items[5].Header = viewModel.ReferenceText("ReferenceCheckoutRemoteBranch");
            items[6].Header = viewModel.ReferenceText("ReferenceCreatePullRequest");
            items[7].Header = viewModel.ReferenceText("ReferenceRenameBranchMenu");
            items[8].Header = viewModel.ReferenceText("ReferenceRenameTagMenu");
            items[9].Header = viewModel.ReferenceText("ReferenceCopyName");
            items[10].Header = viewModel.ReferenceText("TagPushAction");
            items[11].Header = viewModel.ReferenceText("ReferenceDeleteLocalBranch");
            items[12].Header = viewModel.ReferenceText("ReferenceDeleteRemoteBranch");
            items[13].Header = viewModel.ReferenceText("TagDeleteLocalMenu");
            items[14].Header = viewModel.ReferenceText("RepositoryAddExistingAction");
            items[0].IsVisible = node.IsBranchSection;
            items[0].IsEnabled = true;
            items[1].IsVisible = node.IsTagSection;
            items[1].IsEnabled = true;
            items[2].IsVisible = node.IsStashSection;
            items[3].IsVisible = node.Kind == ReferenceTreeNodeKind.Branch;
            items[3].IsEnabled = true;
            items[4].IsVisible = node.Kind == ReferenceTreeNodeKind.Branch;
            items[4].IsEnabled = true;
            items[5].IsVisible = node.Kind == ReferenceTreeNodeKind.RemoteBranch;
            items[5].IsEnabled = true;
            items[6].IsVisible = node.Kind == ReferenceTreeNodeKind.Branch || node.Kind == ReferenceTreeNodeKind.RemoteBranch;
            items[6].IsEnabled = true;
            items[7].IsVisible = node.Kind == ReferenceTreeNodeKind.Branch;
            items[7].IsEnabled = true;
            items[8].IsVisible = node.Kind == ReferenceTreeNodeKind.Tag;
            items[8].IsEnabled = true;
            items[9].IsVisible = node.IsEmpty == false;
            items[9].CommandParameter = viewModel.CurrentRepository;
            items[10].IsVisible = node.Kind == ReferenceTreeNodeKind.Tag;
            items[10].IsEnabled = true;
            items[10].CommandParameter = viewModel.CurrentRepository;
            items[11].IsVisible = node.Kind == ReferenceTreeNodeKind.Branch;
            items[11].IsEnabled = node.IsCurrent == false;
            items[12].IsVisible = node.Kind == ReferenceTreeNodeKind.RemoteBranch;
            items[12].IsEnabled = viewModel.IsRemoteDefaultBranch(node.Target as GitRemoteBranch) == false;
            items[13].IsVisible = node.Kind == ReferenceTreeNodeKind.Tag;
            items[13].IsEnabled = true;
            items[14].IsVisible = node.Kind == ReferenceTreeNodeKind.Submodule;
            items[14].IsEnabled = node.Target is GitSubmodule;
            items[14].CommandParameter = viewModel.CurrentRepository;
            foreach (Separator separator in menu.Items.OfType<Separator>())
            {
                separator.IsVisible = false;
                if (items[11].IsVisible == true)
                {
                    separator.IsVisible = true;
                }
                if (items[12].IsVisible == true)
                {
                    separator.IsVisible = true;
                }
                if (items[13].IsVisible == true)
                {
                    separator.IsVisible = true;
                }
            }
        }

        private async void PushTagClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            if (sender is not MenuItem menuItem)
            {
                return;
            }
            if (menuItem.Tag is not ReferenceTreeNode node)
            {
                return;
            }
            if (node.Target is not GitTag tag)
            {
                return;
            }
            if (menuItem.CommandParameter is not GitRepository repository)
            {
                return;
            }
            await GitActionDialogs.RequestTagPushAsync(owner, viewModel, repository, tag);
        }

        private void TreeContextClosed(object sender, RoutedEventArgs eventArgs)
        {
            _menuNode = null;
            _menuRepositoryRoot = null;
        }

        private void OpenSubmoduleClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (sender is not MenuItem item)
            {
                return;
            }
            if (item.Tag is not ReferenceTreeNode node)
            {
                return;
            }
            if (node.Target is not GitSubmodule submodule)
            {
                return;
            }
            if (item.CommandParameter is not GitRepository parentRepository)
            {
                return;
            }
            viewModel.OpenSubmodule(parentRepository, submodule);
        }

        private async void DeleteTagClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            if (sender is not MenuItem item)
            {
                return;
            }
            if (item.Tag is not ReferenceTreeNode node)
            {
                return;
            }
            if (node.Target is not GitTag tag)
            {
                return;
            }
            string repositoryRoot = item.CommandParameter as string;
            string[] remoteNames = viewModel.Remotes.Select(remote => remote.Name).ToArray();
            await GitActionDialogs.RequestTagDeletionAsync(owner, tag, remoteNames,
                (remoteName, token) => viewModel.GetRemoteTagDeletionPreviewAsync(repositoryRoot, tag, remoteName, token),
                async () =>
                {
                    bool deleted = await viewModel.DeleteLocalTagAsync(repositoryRoot, tag,
                        viewModel.ReferenceText("TagDeleteLocalTitle") + ": " + tag.Name,
                        new LocalizedText("TagDeleteLocalSucceeded", tag.Name));
                    if (deleted)
                    {
                        return null;
                    }
                    return viewModel.StatusMessage;
                },
                async preview =>
                {
                    bool deleted = await viewModel.DeleteRemoteTagAsync(repositoryRoot, preview,
                        viewModel.ReferenceText("TagDeleteRemoteTitle") + ": " + preview.RemoteName + "/" + preview.TagName,
                        new LocalizedText("TagDeleteRemoteSucceeded", preview.RemoteName, preview.TagName));
                    if (deleted)
                    {
                        return null;
                    }
                    return viewModel.StatusMessage;
                }, viewModel.Strings);
        }

        private async void RenameLocalBranchClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            if (sender is not MenuItem item)
            {
                return;
            }
            if (item.Tag is not ReferenceTreeNode node)
            {
                return;
            }
            if (node.Target is not GitLocalBranch branch)
            {
                return;
            }
            string repositoryRoot = item.CommandParameter as string;
            string referenceName = "refs/heads/" + branch.Name;
            await GitActionDialogs.RequestReferenceRenameAsync(owner, viewModel.ReferenceText("ReferenceRenameBranchMenu"),
                branch.Name, false, async newName =>
                {
                    GitReferenceRenameRequest request = new(repositoryRoot, referenceName, branch.CommitHash, newName);
                    bool renamed = await viewModel.RenameLocalBranchAsync(request,
                        viewModel.ReferenceText("ReferenceRenameBranchMenu") + ": " + branch.Name,
                        result => DescribeRenameResult(result, "ReferenceRenameBranchSucceeded", branch.Name, newName));
                    if (renamed)
                    {
                        return null;
                    }
                    return viewModel.StatusMessage;
                }, viewModel.Strings);
        }

        private async void RenameLocalTagClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            if (sender is not MenuItem item)
            {
                return;
            }
            if (item.Tag is not ReferenceTreeNode node)
            {
                return;
            }
            if (node.Target is not GitTag tag)
            {
                return;
            }
            string repositoryRoot = item.CommandParameter as string;
            await GitActionDialogs.RequestReferenceRenameAsync(owner, viewModel.ReferenceText("ReferenceRenameTagMenu"),
                tag.Name, true, async newName =>
                {
                    GitReferenceRenameRequest request = new(repositoryRoot, tag.ReferenceName, tag.ObjectId, newName);
                    bool renamed = await viewModel.RenameLocalTagAsync(request,
                        viewModel.ReferenceText("ReferenceRenameTagMenu") + ": " + tag.Name,
                        result => DescribeRenameResult(result, "ReferenceRenameTagSucceeded", tag.Name, newName));
                    if (renamed)
                    {
                        return null;
                    }
                    return viewModel.StatusMessage;
                }, viewModel.Strings);
        }

        private static LocalizedText DescribeRenameResult(GitReferenceRenameResult result, string successKey, string oldName, string newName)
        {
            if (result.Changed == false)
            {
                return new LocalizedText("ReferenceRenameUnchanged", oldName);
            }
            return new LocalizedText(successKey, oldName, newName);
        }

        private void CreateSectionAddClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (sender is not Button button)
            {
                return;
            }
            if (button.DataContext is not ReferenceTreeNode node)
            {
                return;
            }
            if (node.IsTagSection)
            {
                CreateTagSectionClicked(sender, eventArgs);
                return;
            }
            if (node.IsBranchSection)
            {
                CreateBranchSectionClicked(sender, eventArgs);
            }
        }

        private async void CreateTagSectionClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            if (viewModel.CurrentRepository == null)
            {
                return;
            }

            string repositoryRoot = viewModel.CurrentRepository.RootPath;
            string commitHash = viewModel.HeadCommitHash;
            if (sender is MenuItem item)
            {
                repositoryRoot = item.CommandParameter as string ?? repositoryRoot;
                commitHash = _menuHeadCommitHash;
            }
            await GitActionDialogs.RequestTagAsync(owner, FormatHeadCommit(commitHash), async name =>
            {
                bool created = await viewModel.CreateTagFromSectionAsync(repositoryRoot, commitHash, name);
                if (created)
                {
                    return null;
                }
                return viewModel.StatusMessage;
            }, viewModel.Strings);
        }

        private static string FormatHeadCommit(string commitHash)
        {
            if (string.IsNullOrEmpty(commitHash) == true)
            {
                return "HEAD";
            }
            return $"HEAD ({commitHash.Substring(0, 8)})";
        }

        private async void CreateBranchSectionClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            if (viewModel.CurrentRepository == null)
            {
                return;
            }
            string repositoryRoot = viewModel.CurrentRepository.RootPath;
            string commitHash = viewModel.HeadCommitHash;
            if (sender is MenuItem menuItem)
            {
                repositoryRoot = menuItem.CommandParameter as string ?? repositoryRoot;
                commitHash = _menuHeadCommitHash;
            }
            await GitActionDialogs.RequestNewBranchAsync(owner, viewModel.ReferenceText("ReferenceCreateBranch"), FormatHeadCommit(commitHash), string.Empty, async name =>
            {
                bool created = await viewModel.CreateBranchFromSectionAsync(repositoryRoot, commitHash, name);
                if (created == true)
                {
                    return null;
                }
                return viewModel.StatusMessage;
            }, viewModel.Strings);
        }

        private void OpenStashesClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            viewModel.OpenStashes();
        }

        private async void SwitchMenuBranchClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (sender is not MenuItem item)
            {
                return;
            }
            GitLocalBranch branch = (item.Tag as ReferenceTreeNode)?.Target as GitLocalBranch;
            if (branch == null)
            {
                branch = (item.DataContext as ReferenceTreeNode)?.Target as GitLocalBranch;
            }
            string repositoryRoot = item.CommandParameter as string;
            await viewModel.SwitchMenuBranchAsync(repositoryRoot, branch);
        }

        private async void CreateFromBranchClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            GitLocalBranch branch = _menuNode?.Target as GitLocalBranch;
            if (branch == null)
            {
                if (sender is MenuItem item)
                {
                    branch = (item.DataContext as ReferenceTreeNode)?.Target as GitLocalBranch;
                }
            }
            if (branch == null)
            {
                return;
            }

            string repositoryRoot = (sender as MenuItem)?.CommandParameter as string ?? _menuRepositoryRoot ?? viewModel.CurrentRepository?.RootPath;
            await GitActionDialogs.RequestNewBranchAsync(owner, viewModel.ReferenceText("ReferenceCreateFromBranch"), branch.Name, string.Empty, async name =>
            {
                bool created = await viewModel.CreateFromBranchAsync(repositoryRoot, branch, name);
                if (created == true)
                {
                    return null;
                }
                return viewModel.StatusMessage;
            }, viewModel.Strings);
        }

        private async void DeleteLocalBranchClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            if (sender is not MenuItem item)
            {
                return;
            }
            GitLocalBranch branch = (item.Tag as ReferenceTreeNode)?.Target as GitLocalBranch;
            if (branch == null)
            {
                return;
            }
            string repositoryRoot = item.CommandParameter as string;
            bool confirmed = await GitActionDialogs.ConfirmAsync(owner,
                viewModel.ReferenceText("ReferenceDeleteLocalBranchTitle"),
                viewModel.Strings.Format("ReferenceDeleteLocalBranchConfirm", branch.Name),
                viewModel.ReferenceText("ReferenceDeleteBranchAction"), viewModel.Strings);
            if (confirmed == false)
            {
                return;
            }
            await viewModel.DeleteLocalBranchAsync(repositoryRoot, branch);
        }

        private async void TrackMenuRemoteClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            GitRemoteBranch branch = null;
            if (sender is MenuItem item)
            {
                branch = (item.Tag as ReferenceTreeNode)?.Target as GitRemoteBranch;
                if (branch == null)
                {
                    branch = (item.DataContext as ReferenceTreeNode)?.Target as GitRemoteBranch;
                }
            }
            if (branch == null)
            {
                branch = _menuNode?.Target as GitRemoteBranch;
            }
            string repositoryRoot = (sender as MenuItem)?.CommandParameter as string ?? _menuRepositoryRoot ?? viewModel.CurrentRepository?.RootPath;
            await CheckoutRemoteBranchAsync(viewModel, branch, repositoryRoot);
        }

        private async void DeleteRemoteBranchClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (sender is not MenuItem item)
            {
                return;
            }
            GitRemoteBranch branch = (item.Tag as ReferenceTreeNode)?.Target as GitRemoteBranch;
            if (branch == null)
            {
                return;
            }
            string repositoryRoot = item.CommandParameter as string;
            GitRemoteBranchDeletionPreview preview = await viewModel.GetRemoteBranchDeletionPreviewAsync(repositoryRoot, branch);
            if (preview == null)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            bool confirmed = await GitActionDialogs.ConfirmAsync(owner,
                viewModel.ReferenceText("ReferenceDeleteRemoteBranchTitle"),
                viewModel.Strings.Format("ReferenceDeleteRemoteBranchConfirm", branch.FullName),
                viewModel.ReferenceText("ReferenceDeleteBranchAction"), viewModel.Strings);
            if (confirmed == false)
            {
                return;
            }
            await viewModel.DeleteRemoteBranchAsync(repositoryRoot, preview);
        }

        private async Task CheckoutRemoteBranchAsync(ReferenceExplorerViewModel viewModel, GitRemoteBranch branch, string repositoryRoot)
        {
            bool showDialog = await viewModel.PrepareRemoteBranchCheckoutAsync(repositoryRoot, branch);
            if (showDialog == false)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            string warning = viewModel.RemoteCheckoutWarning;
            string suggestedName = branch.Name;
            if (warning.Length > 0)
            {
                suggestedName = string.Empty;
            }

            await GitActionDialogs.RequestNewBranchAsync(owner, viewModel.ReferenceText("ReferenceCheckoutRemoteBranch"), branch.FullName, suggestedName, async name =>
            {
                bool created = await viewModel.TrackMenuRemoteAsync(repositoryRoot, branch, name);
                if (created == true)
                {
                    return null;
                }
                return viewModel.StatusMessage;
            }, viewModel.Strings, true, warning);
        }

        private void OpenPullRequestClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            ReferenceTreeNode node = _menuNode;
            if (node == null && sender is MenuItem item)
            {
                node = item.Tag as ReferenceTreeNode ?? item.DataContext as ReferenceTreeNode;
            }
            if (node == null)
            {
                return;
            }
            string repositoryRoot = (sender as MenuItem)?.CommandParameter as string ?? _menuRepositoryRoot ?? viewModel.CurrentRepository?.RootPath;
            viewModel.OpenPullRequest(repositoryRoot, node.Target as GitLocalBranch, node.Target as GitRemoteBranch);
        }

        private async void CopyTreeNameClicked(object sender, RoutedEventArgs eventArgs)
        {
            if (DataContext is not ReferenceExplorerViewModel viewModel)
            {
                return;
            }
            if (sender is not MenuItem menuItem)
            {
                return;
            }
            if (menuItem.CommandParameter is not GitRepository menuRepository)
            {
                return;
            }
            ReferenceTreeNode menuNode = _menuNode;
            if (menuNode == null)
            {
                menuNode = menuItem.DataContext as ReferenceTreeNode;
            }
            if (menuNode == null)
            {
                return;
            }
            GitRepository repository = viewModel.CurrentRepository;
            if (repository == null)
            {
                return;
            }
            string referenceName = menuNode.Label;
            if (menuNode.Target is GitRemoteBranch remoteBranch)
            {
                referenceName = remoteBranch.FullName;
            }
            ReferenceTreeNode selectedTreeNode = viewModel.SelectedTreeNode;
            int bindingVersion = viewModel.ReferenceBindingVersion;
            int clipboardRequestVersion = ++_clipboardRequestVersion;
            try
            {
                if (repository.RootPath != menuRepository.RootPath)
                {
                    throw new GitException("ReferenceSwitchMenuRepositoryChanged", null, Array.Empty<object>());
                }
                IClipboard clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard == null)
                {
                    return;
                }
                await clipboard.SetTextAsync(referenceName);
            }
            catch (Exception exception)
            {
                if (ReferenceEquals(DataContext, viewModel) == false)
                {
                    return;
                }
                if (clipboardRequestVersion != _clipboardRequestVersion)
                {
                    return;
                }
                if (ReferenceEquals(viewModel.CurrentRepository, repository) == false)
                {
                    return;
                }
                if (bindingVersion != viewModel.ReferenceBindingVersion)
                {
                    return;
                }
                if (ReferenceEquals(viewModel.SelectedTreeNode, selectedTreeNode) == false)
                {
                    return;
                }
                viewModel.ReportActionError(exception);
            }
        }
    }
}
