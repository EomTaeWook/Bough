using System;
using System.Collections.Generic;

namespace Bough.Core.Git.Models
{
    // Asks a push to send the submodules first. It keeps what was sent, also when a later step of the push fails.
    public class GitSubmodulePush
    {
        private readonly List<string> _sentPaths = new();
        private readonly IProgress<string> _progress;

        // progress receives the path of the submodule that is being sent, and an empty text when all of them are sent.
        public GitSubmodulePush(string operationName, IProgress<string> progress)
        {
            OperationName = operationName;
            _progress = progress;
        }

        public string OperationName { get; }
        public IReadOnlyList<string> SentPaths { get { return _sentPaths; } }

        internal void ReportSending(string path)
        {
            _progress.Report(path);
        }

        internal void ReportAllSent()
        {
            _progress.Report(string.Empty);
        }

        internal void AddSent(string path)
        {
            _sentPaths.Add(path);
        }
    }
}
