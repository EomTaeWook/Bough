using System;
using System.Collections.Generic;
using System.Globalization;
using Bough.App.ViewModels.Models;

namespace Bough.App.Services
{
    // Finds the lines to show in a diff and their numbers. The text itself is not copied.
    public static class DiffPreviewLineReader
    {
        public static List<DiffPreviewLine> Read(string text, bool isUnifiedDiff)
        {
            if (isUnifiedDiff == true)
            {
                return ReadUnifiedDiff(text);
            }
            return ReadWholeText(text);
        }

        private static List<DiffPreviewLine> ReadWholeText(string text)
        {
            List<DiffPreviewLine> lines = [];
            int position = 0;
            while (position < text.Length)
            {
                int lineEnd = FindLineEnd(text, position, out int nextPosition);
                lines.Add(new DiffPreviewLine(position, TrimCarriageReturn(text, position, lineEnd), nextPosition, 0, lines.Count + 1));
                position = nextPosition;
            }
            return lines;
        }

        // The file headers and the hunk headers are left out.
        private static List<DiffPreviewLine> ReadUnifiedDiff(string text)
        {
            List<DiffPreviewLine> lines = [];
            bool inHunk = false;
            int position = 0;
            int previousLine = 0;
            int currentLine = 0;
            while (position < text.Length)
            {
                int start = position;
                int lineEnd = FindLineEnd(text, position, out int nextPosition);
                position = nextPosition;
                if (string.CompareOrdinal(text, start, "diff --git ", 0, 11) == 0)
                {
                    inHunk = false;
                    continue;
                }
                if (TryReadHunkHeader(text, start, lineEnd, out int previousStart, out int currentStart) == true)
                {
                    inHunk = true;
                    previousLine = previousStart;
                    currentLine = currentStart;
                    continue;
                }
                if (inHunk == false)
                {
                    continue;
                }
                if (lineEnd == start)
                {
                    continue;
                }

                int previousNumber = 0;
                int currentNumber = 0;
                switch (text[start])
                {
                    case '+':
                        currentNumber = currentLine;
                        currentLine++;
                        break;
                    case '-':
                        previousNumber = previousLine;
                        previousLine++;
                        break;
                    case ' ':
                        previousNumber = previousLine;
                        previousLine++;
                        currentNumber = currentLine;
                        currentLine++;
                        break;
                    default:
                        continue;
                }
                lines.Add(new DiffPreviewLine(start, TrimCarriageReturn(text, start, lineEnd), nextPosition, previousNumber, currentNumber));
            }
            return lines;
        }

        private static int FindLineEnd(string text, int start, out int nextStart)
        {
            int lineEnd = text.IndexOf('\n', start);
            if (lineEnd < 0)
            {
                nextStart = text.Length;
                return text.Length;
            }
            nextStart = lineEnd + 1;
            return lineEnd;
        }

        private static int TrimCarriageReturn(string text, int start, int end)
        {
            if (end == start)
            {
                return end;
            }
            if (text[end - 1] == '\r')
            {
                return end - 1;
            }
            return end;
        }

        private static bool TryReadHunkHeader(string text, int start, int end, out int previousStart, out int currentStart)
        {
            previousStart = 0;
            currentStart = 0;
            if (end - start < 10)
            {
                return false;
            }
            if (string.CompareOrdinal(text, start, "@@ -", 0, 4) != 0)
            {
                return false;
            }
            int position = start + 4;
            if (TryReadRange(text, ref position, end, out previousStart) == false)
            {
                return false;
            }
            if (string.CompareOrdinal(text, position, " +", 0, 2) != 0)
            {
                return false;
            }
            position += 2;
            if (TryReadRange(text, ref position, end, out currentStart) == false)
            {
                return false;
            }
            return string.CompareOrdinal(text, position, " @@", 0, 3) == 0;
        }

        // Reads the first line number of "12,3" and skips the line count.
        private static bool TryReadRange(string text, ref int position, int end, out int firstLine)
        {
            if (TryReadNumber(text, ref position, end, out firstLine) == false)
            {
                return false;
            }
            if (position == end)
            {
                return false;
            }
            if (text[position] != ',')
            {
                return true;
            }
            position++;
            return TryReadNumber(text, ref position, end, out _);
        }

        private static bool TryReadNumber(string text, ref int position, int end, out int number)
        {
            int start = position;
            while (position < end && char.IsAsciiDigit(text[position]) == true)
            {
                position++;
            }
            return int.TryParse(text.AsSpan(start, position - start), NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }
    }
}
