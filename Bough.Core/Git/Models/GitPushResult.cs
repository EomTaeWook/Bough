using System;

namespace Bough.Core.Git.Models
{
    public class GitPushResult
    {
        public GitPushResult(bool hasSent, Exception upstreamError = null, GitUnsentParentLink unsentParentLink = null)
        {
            HasSent = hasSent;
            UpstreamError = upstreamError;
            UnsentParentLink = unsentParentLink;
        }

        // False when there was nothing new to send.
        public bool HasSent { get; }
        // Why the target could not become the upstream although the first push arrived. Null otherwise.
        public Exception UpstreamError { get; }
        // Set when this is a submodule and its parent still uses a commit that was not sent. Null otherwise.
        public GitUnsentParentLink UnsentParentLink { get; }
    }
}
