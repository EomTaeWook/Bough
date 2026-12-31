namespace Bough.App.ViewModels.Models
{
    // A part of a long line. Only the parts that are on the screen are drawn.
    public readonly struct DiffPreviewSegment
    {
        public DiffPreviewSegment(int start, int end, double left)
        {
            Start = start;
            End = end;
            Left = left;
        }

        public int Start { get; }

        public int End { get; }

        public double Left { get; }
    }
}
