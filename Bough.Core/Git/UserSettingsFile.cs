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

        // True when the file exists but could not be read, so that the default values are in use.
        public bool ReadFailed { get; private set; }

        public T Read<T>() where T : class, new()
        {
            if (File.Exists(FilePath) == false)
            {
                return new T();
            }

            try
            {
                T value = JsonSerializer.Deserialize<T>(File.ReadAllText(FilePath));
                if (value == null)
                {
                    return new T();
                }
                return value;
            }
            catch (Exception exception) when (exception is JsonException || exception is IOException || exception is UnauthorizedAccessException)
            {
                LogHelper.Error($"The settings file could not be read. file:{Path.GetFileName(FilePath)}, reason:{exception.GetType().Name}.");
                ReadFailed = true;
                _keepUnreadFile = true;
                return new T();
            }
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
                    if (File.Exists(FilePath) == true)
                    {
                        string keptName = $"{Path.GetFileNameWithoutExtension(FilePath)}.unread-{DateTime.Now:yyyyMMdd-HHmmss}{Path.GetExtension(FilePath)}";
                        File.Copy(FilePath, Path.Combine(directory, keptName), false);
                    }
                    _keepUnreadFile = false;
                }
                File.Move(temporaryPath, FilePath, true);
            }
        }
    }
}
