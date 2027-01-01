using System.ComponentModel;

namespace Bough.App.Interfaces
{
    // A row that gets taller when the user opens it.
    public interface IExpandableRow : INotifyPropertyChanged
    {
        bool IsExpanded { get; }

        // Its height still changes.
        bool IsLoading { get; }
    }
}
