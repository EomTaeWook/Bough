namespace Bough.Core.Git.Models
{
    public class GitCommitTreeEntry
    {
        public GitCommitTreeEntry(string path, string mode, string objectType, string objectHash, string size)
        {
            Path = path;
            Mode = mode;
            ObjectType = objectType;
            ObjectHash = objectHash;
            Size = size;
        }

        public string Path { get; }

        public string Mode { get; }

        public string ObjectType { get; }

        public string ObjectHash { get; }

        // The size in bytes as Git wrote it, or an empty string when it was not asked for.
        public string Size { get; }

        public bool IsDirectory { get { return ObjectType == "tree"; } }

        public bool IsGitlink { get { return Mode == "160000"; } }
    }
}
