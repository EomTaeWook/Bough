using System.Collections.Generic;

namespace Bough.Core.Git.Models
{
    // The tags that the server at this address does not have. They must not be sent to any other address.
    public class GitTagPushCandidates
    {
        public GitTagPushCandidates(string pushUrl, IReadOnlyList<GitTag> tags)
        {
            PushUrl = pushUrl;
            Tags = tags;
        }

        public string PushUrl { get; }
        public IReadOnlyList<GitTag> Tags { get; }
    }
}
