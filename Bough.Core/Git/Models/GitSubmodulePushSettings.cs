using System.Collections.Generic;

namespace Bough.Core.Git.Models
{
    // Where the branches of a submodule go. It is read when the user asks for a push and must lead to the same place when the submodule is sent.
    public class GitSubmodulePushSettings
    {
        internal GitSubmodulePushSettings(string currentBranch, IReadOnlyDictionary<string, string> upstreams, IReadOnlyDictionary<string, string> pushAddresses)
        {
            CurrentBranch = currentBranch;
            Upstreams = upstreams;
            PushAddresses = pushAddresses;
        }

        // Empty when the submodule is not on a branch.
        internal string CurrentBranch { get; }
        // By branch: the remote and the branch on it, with a null character between them.
        internal IReadOnlyDictionary<string, string> Upstreams { get; }
        // By remote, one address on each line.
        internal IReadOnlyDictionary<string, string> PushAddresses { get; }
    }
}
