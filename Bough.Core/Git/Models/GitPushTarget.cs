using System.Collections.Generic;

namespace Bough.Core.Git.Models
{
    // Where a push goes. It is read when the user asks for the push and must be the same when the push runs.
    public class GitPushTarget
    {
        public GitPushTarget(string remoteName, string branchName, string pushAddresses, IReadOnlyDictionary<string, GitSubmodulePushSettings> submoduleSettings)
        {
            RemoteName = remoteName;
            BranchName = branchName;
            PushAddresses = pushAddresses;
            SubmoduleSettings = submoduleSettings;
        }

        public string RemoteName { get; }
        public string BranchName { get; }
        public string PushAddresses { get; }
        // By the folder of the submodule. Null when only this repository is sent.
        public IReadOnlyDictionary<string, GitSubmodulePushSettings> SubmoduleSettings { get; }
    }
}
