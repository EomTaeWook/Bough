using System;

namespace Bough.Core.Git.Models
{
    public class GitPushResult
    {
        public GitPushResult(bool hasSent, Exception upstreamError = null)
        {
            HasSent = hasSent;
            UpstreamError = upstreamError;
        }

        // False when there was nothing new to send.
        public bool HasSent { get; }
        // Why the target could not become the upstream although the first push arrived. Null otherwise.
        public Exception UpstreamError { get; }
    }
}
