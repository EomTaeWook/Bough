using System;
using System.Collections.Generic;

namespace Bough.Core.Git.Models
{
    public class GitPushResult
    {
        // For a push that had nothing new to send.
        public GitPushResult()
        {
            UnsentSubmodules = [];
        }

        public GitPushResult(Exception upstreamError, GitUnsentParentLink unsentParentLink, IReadOnlyList<GitUnsentSubmodule> unsentSubmodules)
        {
            HasSent = true;
            UpstreamError = upstreamError;
            UnsentParentLink = unsentParentLink;
            UnsentSubmodules = unsentSubmodules;
        }

        public bool HasSent { get; }
        // Why the target could not become the upstream although the first push arrived. Null otherwise.
        public Exception UpstreamError { get; }
        // Set when this is a submodule and its parent uses a commit that others cannot get. Null otherwise.
        public GitUnsentParentLink UnsentParentLink { get; }
        // Empty also when the push was asked to send the submodules, because it does not leave them out.
        public IReadOnlyList<GitUnsentSubmodule> UnsentSubmodules { get; }
    }
}
