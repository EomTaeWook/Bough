using Bough.App.Localization;

namespace Bough.App.ViewModels.Models
{
    // Source stays the same object while its text is translated, and every new report brings a new one.
    public class WorkMessage
    {
        public WorkMessage(object source, LocalizedText text)
        {
            Source = source;
            Text = text;
        }

        public object Source { get; }
        // Read when it is shown, so that the message follows a language change.
        public LocalizedText Text { get; }
    }
}
