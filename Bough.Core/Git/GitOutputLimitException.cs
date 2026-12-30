namespace Bough.Core.Git
{
    public class GitOutputLimitException : GitException
    {
        public GitOutputLimitException(int maxBytes)
            : base("GitOutputLimitExceeded", null, maxBytes / (1024 * 1024))
        {
        }
    }
}
