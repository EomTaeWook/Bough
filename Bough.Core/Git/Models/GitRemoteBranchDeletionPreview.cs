namespace Bough.Core.Git.Models
{
    // The addresses of the remote when the user was asked to confirm. A deletion must not run on any other server.
    public class GitRemoteBranchDeletionPreview
    {
        public GitRemoteBranchDeletionPreview(GitRemoteBranch branch, string fetchAddresses, string pushAddresses)
        {
            Branch = branch;
            FetchAddresses = fetchAddresses;
            PushAddresses = pushAddresses;
        }

        public GitRemoteBranch Branch { get; }
        public string FetchAddresses { get; }
        public string PushAddresses { get; }
    }
}
