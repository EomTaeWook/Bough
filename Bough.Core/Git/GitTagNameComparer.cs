using System.Collections.Generic;

namespace Bough.Core.Git
{
    // Numbers are compared by value, so v0.0.9 comes before v0.0.10. A hyphen marks a pre-release, so v1.0.0-beta comes before v1.0.0.
    public class GitTagNameComparer : IComparer<string>
    {
        public int Compare(string left, string right)
        {
            int leftIndex = 0;
            int rightIndex = 0;
            while (leftIndex < left.Length || rightIndex < right.Length)
            {
                string leftNumber = ReadNumber(left, leftIndex);
                string rightNumber = ReadNumber(right, rightIndex);
                int result;
                if (leftNumber.Length > 0 && rightNumber.Length > 0)
                {
                    result = CompareNumbers(leftNumber, rightNumber);
                    leftIndex += leftNumber.Length;
                    rightIndex += rightNumber.Length;
                }
                else
                {
                    result = GetRank(left, leftIndex).CompareTo(GetRank(right, rightIndex));
                    leftIndex++;
                    rightIndex++;
                }
                if (result != 0)
                {
                    return result;
                }
            }
            return string.CompareOrdinal(left, right);
        }

        private static string ReadNumber(string name, int start)
        {
            int end = start;
            while (end < name.Length)
            {
                if (char.IsAsciiDigit(name[end]) == false)
                {
                    break;
                }
                end++;
            }
            if (end == start)
            {
                return string.Empty;
            }
            return name[start..end];
        }

        // The numbers stay text because a tag can hold more digits than a number type.
        private static int CompareNumbers(string left, string right)
        {
            string leftDigits = left.TrimStart('0');
            string rightDigits = right.TrimStart('0');
            if (leftDigits.Length != rightDigits.Length)
            {
                return leftDigits.Length.CompareTo(rightDigits.Length);
            }
            return string.CompareOrdinal(leftDigits, rightDigits);
        }

        private static int GetRank(string name, int index)
        {
            if (index >= name.Length)
            {
                return 1;
            }
            if (name[index] == '-')
            {
                return 0;
            }
            return name[index] + 2;
        }
    }
}
