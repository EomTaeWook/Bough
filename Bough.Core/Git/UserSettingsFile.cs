using System;
using System.IO;
using System.Text.Json;
using Dignus.Log;

namespace Bough.Core.Git
{
    // A settings file of the user. A file that could not be read is kept under another name before the first save replaces it.
    public class UserSettingsFile
    {
        private readonly object _lock = new();
        private bool _keepUnreadFile;

        public UserSettingsFile(string path)
        {
            FilePath = path;
        }

        public string FilePath { get; }

        // True when the file exists but could not be read or holds no value, so that the default values are in use.
        public bool ReadFailed { get; private set; }

        public T Read<T>() where T : class, new()
        {
            // File.Exists also returns false for a file that cannot be accessed, so only the read itself tells whether the file is missing.
            string reason;
            try
            {
                T value = JsonSerializer.Deserialize<T>(File.ReadAllText(FilePath));
                if (value != null)
                {
                    return value;
                }
                reason = "NoValue";
            }
            catch (FileNotFoundException)
            {
                return new T();
            }
            catch (DirectoryNotFoundException)
            {
                return new T();
            }
            catch (Exception exception) when (exception is JsonException || exception is IOException || exception is UnauthorizedAccessException)
            {
                reason = exception.GetType().Name;
            }

            LogHelper.Error($"The settings file could not be read. file:{Path.GetFileName(FilePath)}, reason:{reason}.");
            ReadFailed = true;
            _keepUnreadFile = true;
            return new T();
        }

        public void Write<T>(T value)
        {
            string directory = Path.GetDirectoryName(FilePath);
            Directory.CreateDirectory(directory);
            string temporaryPath = FilePath + ".tmp";
            lock (_lock)
            {
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(value));
                if (_keepUnreadFile == true)
                {
                    string keptName = $"{Path.GetFileNameWithoutExtension(FilePath)}.unread-{DateTime.Now:yyyyMMdd-HHmmss}{Path.GetExtension(FilePath)}";
                    try
                    {
                        // A failed copy also stops the save, so that the file is never replaced without a copy.
                        File.Copy(FilePath, Path.Combine(directory, keptName), false);
                    }
                    catch (FileNotFoundException)
                    {
                        // The file was removed after the read, so there is nothing to keep.
                    }
                    _keepUnreadFile = false;
                }
                File.Move(temporaryPath, FilePath, true);
            }
        }
    }
}
