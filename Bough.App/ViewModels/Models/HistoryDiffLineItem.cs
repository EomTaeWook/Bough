namespace Bough.App.ViewModels.Models
{
    public class HistoryDiffLineItem
    {
        public HistoryDiffLineItem(int oldNumber, int newNumber, string text, char kind)
        {
            OldNumber = oldNumber;
            NewNumber = newNumber;
            Text = text;
            Kind = kind;
        }

        // Zero when the line is not in that version of the file.
        public int OldNumber { get; }
        public int NewNumber { get; }
        public string Text { get; }
        public char Kind { get; }
        public bool IsHunk { get { return Kind == 'H'; } }
        public bool IsAdded { get { return Kind == '+'; } }
        public bool IsRemoved { get { return Kind == '-'; } }
    }
}
