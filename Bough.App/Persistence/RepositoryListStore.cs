using System;
using System.IO;
using Bough.Core.Git;

namespace Bough.App.Persistence
{
    public class RepositoryListStore
    {
        private readonly UserSettingsFile _file;

        public RepositoryListStore()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _file = new UserSettingsFile(Path.Combine(appData, "Bough", "repositories.json"));
        }

        public UserSettingsFile SettingsFile { get { return _file; } }

        public RepositoryListState Load()
        {
            return _file.Read<RepositoryListState>();
        }

        public void Save(RepositoryListState state)
        {
            _file.Write(state);
        }
    }
}
