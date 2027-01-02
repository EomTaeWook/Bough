namespace Bough.Core.Git.Models
{
    // A submodule commit that the pushed commit uses and that others cannot get.
    public class GitUnsentSubmodule
    {
        public GitUnsentSubmodule(string path, string commitHash, string missingRemote, bool isNew)
        {
            Path = path;
            CommitHash = commitHash;
            MissingRemote = missingRemote;
            IsNew = isNew;
        }

        public string Path { get; }
        public string CommitHash { get; }
        // The remote that others use, when the submodule has more than one. Null when it is not known.
        public string MissingRemote { get; }
        // False when an earlier push already had the submodule in this state.
        public bool IsNew { get; }
    }
}
