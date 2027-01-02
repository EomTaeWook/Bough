namespace Bough.Core.Git.Models
{
    // A parent repository that uses a submodule commit that is on no remote, so others cannot get it.
    public class GitUnsentParentLink
    {
        public GitUnsentParentLink(string parentRootPath, string commitHash)
        {
            ParentRootPath = parentRootPath;
            CommitHash = commitHash;
        }

        public string ParentRootPath { get; }
        public string CommitHash { get; }
    }
}
