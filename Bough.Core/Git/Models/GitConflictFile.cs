using System;
using System.Collections.Generic;

namespace Bough.Core.Git.Models
{
    public class GitConflictFile
    {
        public GitConflictFile(string relativePath, string workingText, string baseText, string oursText, string theirsText, string oursRevision, string theirsRevision, string originalContentHash, bool hasUtf8Bom, string[] indexStages,
            bool hasOurs = true, bool hasTheirs = true, bool workingFileExists = true)
        {
            RelativePath = relativePath;
            WorkingText = workingText;
            BaseText = baseText;
            OursText = oursText;
            TheirsText = theirsText;
            OursRevision = oursRevision;
            TheirsRevision = theirsRevision;
            OriginalContentHash = originalContentHash;
            HasUtf8Bom = hasUtf8Bom;
            IndexStages = Array.AsReadOnly((string[])indexStages.Clone());
            HasOurs = hasOurs;
            HasTheirs = hasTheirs;
            WorkingFileExists = workingFileExists;
        }

        public string RelativePath { get; }

        public string WorkingText { get; }

        public string BaseText { get; }

        public string OursText { get; }

        public string TheirsText { get; }

        public string OursRevision { get; }

        // Null when only the index holds the incoming text.
        public string TheirsRevision { get; }

        public string OriginalContentHash { get; }

        public bool HasUtf8Bom { get; }

        internal IReadOnlyList<string> IndexStages { get; }

        public bool HasOurs { get; }

        public bool HasTheirs { get; }

        public bool WorkingFileExists { get; }
    }
}
