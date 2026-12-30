namespace Bough.Core.Git.Models
{
    // Where a push goes. It is read when the user asks for the push and must be the same when the push runs.
    public class GitPushTarget
    {
        public GitPushTarget(string remoteName, string branchName, string pushAddresses)
        {
            RemoteName = remoteName;
            BranchName = branchName;
            PushAddresses = pushAddresses;
        }

        public string RemoteName { get; }
        public string BranchName { get; }
        public string PushAddresses { get; }
    }
}
