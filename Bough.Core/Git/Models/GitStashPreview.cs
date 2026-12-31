using System;
using System.Collections.Generic;
using System.Linq;

namespace Bough.Core.Git.Models
{
    public class GitStashPreview
    {
        public GitStashPreview(IEnumerable<string> files, string diff, bool isDiffTooLarge, bool canLoadLargeDiff)
        {
            Files = Array.AsReadOnly(files.ToArray());
            Diff = diff;
            IsDiffTooLarge = isDiffTooLarge;
            CanLoadLargeDiff = canLoadLargeDiff;
        }

        public IReadOnlyList<string> Files { get; }

        public string Diff { get; }

        // The text is left out. It can be loaded when the user asks for it, unless it is over the maximum.
        public bool IsDiffTooLarge { get; }

        public bool CanLoadLargeDiff { get; }
    }
}
