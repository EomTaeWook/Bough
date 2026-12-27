namespace Bough.App.ViewModels.Models
{
    // Source stays the same object while its text is translated, and every new report brings a new one.
    public class WorkMessage
    {
        public WorkMessage(object source, string text)
        {
            Source = source;
            Text = text;
        }

        public object Source { get; }
        public string Text { get; }
    }
}
