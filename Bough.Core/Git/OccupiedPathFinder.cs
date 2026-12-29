using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bough.Core.Git
{
    // Finds what already stands on the disk where Git would write its files.
    // A link counts as a file, because what it points to is not in the repository.
    public class OccupiedPathFinder
    {
        private readonly string _rootPath;
        private readonly HashSet<string> _trackedPaths;
        private readonly Lazy<HashSet<string>> _trackedFolders;
        private readonly Dictionary<string, string> _blockersByFolder;

        public OccupiedPathFinder(string rootPath, HashSet<string> trackedPaths)
        {
            _rootPath = rootPath;
            _trackedPaths = trackedPaths;
            _trackedFolders = new Lazy<HashSet<string>>(ReadTrackedFolders);
            _blockersByFolder = new Dictionary<string, string>(trackedPaths.Comparer);
        }

        // Git overwrites an ignored file, or a whole folder of them, without telling it.
        public string[] FindOwnPaths(IReadOnlyList<string> writtenFiles)
        {
            IEnumerable<string> occupiedPaths = writtenFiles.Select(Find).Where(path => path != null).Distinct();
            return occupiedPaths.Where(HasOwnFile).ToArray();
        }

        // A file in the place of a parent folder blocks the new file too. The path of a folder ends with a slash.
        public string Find(string path)
        {
            int separator = path.LastIndexOf('/');
            if (separator > 0)
            {
                string blocker = FindBlocker(path.Substring(0, separator));
                if (blocker != null)
                {
                    return blocker;
                }
            }

            string fullPath = Path.Combine(_rootPath, path);
            if (File.Exists(fullPath) == true)
            {
                return path;
            }
            if (IsLink(fullPath) == true)
            {
                return path;
            }
            if (Directory.Exists(fullPath) == true)
            {
                return $"{path}/";
            }
            return null;
        }

        // The path of the folder ends with a slash.
        public IEnumerable<string> EnumerateFiles(string path)
        {
            foreach (FileSystemInfo item in new DirectoryInfo(Path.Combine(_rootPath, path)).EnumerateFileSystemInfos())
            {
                string itemPath = $"{path}{item.Name}";
                if (IsRealFolder(item) == false)
                {
                    yield return itemPath;
                    continue;
                }
                foreach (string file in EnumerateFiles($"{itemPath}/"))
                {
                    yield return file;
                }
            }
        }

        public bool HasEmptyFolder(string path)
        {
            return HasEmptyFolder(new DirectoryInfo(Path.Combine(_rootPath, path)));
        }

        private static bool HasEmptyFolder(DirectoryInfo folder)
        {
            FileSystemInfo[] items = folder.GetFileSystemInfos();
            if (items.Length == 0)
            {
                return true;
            }
            return items.Where(IsRealFolder).Cast<DirectoryInfo>().Any(HasEmptyFolder);
        }

        private bool HasOwnFile(string path)
        {
            if (path.EndsWith('/') == false)
            {
                return _trackedPaths.Contains(path) == false;
            }

            return EnumerateFiles(path).All(_trackedPaths.Contains) == false;
        }

        // The file or the link that stands in the place of the folder or of one of its parents, or null.
        private string FindBlocker(string folder)
        {
            if (_blockersByFolder.TryGetValue(folder, out string blocker) == true)
            {
                return blocker;
            }

            int separator = folder.LastIndexOf('/');
            if (separator > 0)
            {
                blocker = FindBlocker(folder.Substring(0, separator));
            }
            if (blocker == null)
            {
                if (IsBlocked(folder) == true)
                {
                    blocker = folder;
                }
            }
            _blockersByFolder.Add(folder, blocker);
            return blocker;
        }

        private bool IsBlocked(string folder)
        {
            string fullPath = Path.Combine(_rootPath, folder);
            if (File.Exists(fullPath) == true)
            {
                return true;
            }
            if (IsLink(fullPath) == false)
            {
                return false;
            }

            // Git tracks the files behind a junction as if it were a folder of the repository.
            return _trackedFolders.Value.Contains(folder) == false;
        }

        private HashSet<string> ReadTrackedFolders()
        {
            HashSet<string> folders = new(_trackedPaths.Comparer);
            foreach (string path in _trackedPaths)
            {
                int separator = path.LastIndexOf('/');
                while (separator > 0)
                {
                    if (folders.Add(path.Substring(0, separator)) == false)
                    {
                        break;
                    }
                    separator = path.LastIndexOf('/', separator - 1);
                }
            }
            return folders;
        }

        private static bool IsRealFolder(FileSystemInfo item)
        {
            if (item is not DirectoryInfo)
            {
                return false;
            }
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) == false)
            {
                return true;
            }
            return item.LinkTarget == null;
        }

        private static bool IsLink(string fullPath)
        {
            return new DirectoryInfo(fullPath).LinkTarget != null;
        }
    }
}
