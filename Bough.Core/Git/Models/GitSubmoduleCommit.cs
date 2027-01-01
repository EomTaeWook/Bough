namespace Bough.Core.Git.Models
{
    // A submodule commit that a commit of the parent uses, and the folder whose repository can hold it.
    internal class GitSubmoduleCommit
    {
        public GitSubmoduleCommit(string path, string commitHash, string rootPath)
        {
            Path = path;
            CommitHash = commitHash;
            RootPath = rootPath;
        }

        public string Path { get; }
        public string CommitHash { get; }
        public string RootPath { get; }
    }
}
