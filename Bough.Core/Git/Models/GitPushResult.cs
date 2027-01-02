namespace Bough.Core.Git.Models
{
    public class GitPushResult
    {
        public GitPushResult(bool hasSent, string upstreamError = null)
        {
            HasSent = hasSent;
            UpstreamError = upstreamError;
        }

        // False when there was nothing new to send.
        public bool HasSent { get; }
        // What Git said when the first push arrived but its target could not become the upstream. Null otherwise.
        public string UpstreamError { get; }
    }
}
