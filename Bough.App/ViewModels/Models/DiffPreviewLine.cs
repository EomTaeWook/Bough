namespace Bough.App.ViewModels.Models
{
    // One line that the preview shows. The positions belong to the whole diff text.
    public readonly struct DiffPreviewLine
    {
        public DiffPreviewLine(int start, int end, int nextStart, int previousNumber, int currentNumber)
        {
            Start = start;
            End = end;
            NextStart = nextStart;
            PreviousNumber = previousNumber;
            CurrentNumber = currentNumber;
        }

        public int Start { get; }

        // The line ending comes after this position and is not drawn.
        public int End { get; }

        public int NextStart { get; }

        // Zero when the line is not in that version of the file.
        public int PreviousNumber { get; }

        public int CurrentNumber { get; }
    }
}
