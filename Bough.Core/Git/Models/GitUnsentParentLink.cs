namespace Bough.Core.Git.Models
{
    // A parent repository that uses a submodule commit that others cannot get from the address in its .gitmodules file.
    public class GitUnsentParentLink
    {
        public GitUnsentParentLink(string parentRootPath, string commitHash, string missingRemote)
        {
            ParentRootPath = parentRootPath;
            CommitHash = commitHash;
            MissingRemote = missingRemote;
        }

        public string ParentRootPath { get; }
        public string CommitHash { get; }
        // The remote with that address, when the push went to another one. Null otherwise.
        public string MissingRemote { get; }
    }
}
