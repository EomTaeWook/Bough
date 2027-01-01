using Bough.App.Localization;
using System;
using System.IO;

namespace Bough.App.ViewModels.Models
{
    public class RepositoryItem : ViewModelBase
    {
        private readonly StringHelper _stringHelper;
        private bool _isActive;
        private bool _hasStagedChanges;

        public RepositoryItem(string rootPath, StringHelper stringHelper)
        {
            _stringHelper = stringHelper;
            RootPath = rootPath;
            Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(rootPath));
            if (string.IsNullOrEmpty(Name) == true)
            {
                Name = rootPath;
            }
        }

        public string RootPath { get; }

        public string Name { get; }

        public bool HasStagedChanges
        {
            get { return _hasStagedChanges; }
            internal set
            {
                if (SetProperty(ref _hasStagedChanges, value) == true)
                {
                    OnPropertyChanged(nameof(RepositoryHelpText));
                }
            }
        }

        public string RepositoryHelpText
        {
            get
            {
                if (HasStagedChanges == false)
                {
                    return RootPath;
                }

                return RootPath + Environment.NewLine + _stringHelper.GetString("RepositoryHasStagedChanges");
            }
        }

        public bool IsActive
        {
            get { return _isActive; }
            set { SetProperty(ref _isActive, value); }
        }
    }
}
