using System;
using System.Collections.Generic;
using System.Linq;

namespace Bough.Core.Git.Models
{
    public class GitStashPreview
    {
        public GitStashPreview(IEnumerable<string> files, string diff, bool isDiffTooLarge)
        {
            Files = Array.AsReadOnly(files.ToArray());
            Diff = diff;
            IsDiffTooLarge = isDiffTooLarge;
        }

        public IReadOnlyList<string> Files { get; }

        public string Diff { get; }

        // The text is left out until the user asks for it.
        public bool IsDiffTooLarge { get; }
    }
}
