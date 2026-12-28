using System;
using System.Collections.Generic;
using System.Linq;
using Bough.Core.Git;

namespace Bough.App.Localization
{
    public class LocalizedText
    {
        private readonly string _key;
        private readonly object[] _arguments;
        private readonly Exception _error;
        private readonly object[] _lines;

        public LocalizedText(string key, params object[] arguments)
        {
            _key = key;
            _arguments = arguments;
        }

        public LocalizedText(Exception error)
        {
            _error = error;
        }

        private LocalizedText(object[] lines)
        {
            _lines = lines;
        }

        // Each line is another LocalizedText or a text that stays as it is, such as a path.
        public static LocalizedText Lines(params object[] lines)
        {
            return new LocalizedText(lines);
        }

        // True when this text is the given message or was made from it.
        public bool Includes(string message, StringHelper strings)
        {
            if (GetText(strings) == message)
            {
                return true;
            }
            object[] parts = _lines ?? _arguments;
            if (parts == null)
            {
                return false;
            }
            return parts.OfType<LocalizedText>().Any(text => text.Includes(message, strings));
        }

        // True when this text or one of its parts reports an exception.
        public bool HasError
        {
            get
            {
                if (_error != null)
                {
                    return true;
                }
                object[] parts = _lines ?? _arguments;
                if (parts == null)
                {
                    return false;
                }
                return parts.OfType<LocalizedText>().Any(text => text.HasError == true);
            }
        }

        // The code of the Git error that this text reports, or null.
        public string ErrorCode
        {
            get
            {
                if (_error is GitException gitException)
                {
                    return gitException.ErrorCode;
                }
                return null;
            }
        }

        public string GetText(StringHelper strings)
        {
            if (_error != null)
            {
                return new GitErrorLocalizer(strings).GetDisplayMessage(_error);
            }
            if (_lines != null)
            {
                return GetLines(strings);
            }
            if (string.IsNullOrEmpty(_key))
            {
                return string.Empty;
            }
            object[] arguments = new object[_arguments.Length];
            for (int index = 0; index < _arguments.Length; index++)
            {
                if (_arguments[index] is LocalizedText text)
                {
                    arguments[index] = text.GetText(strings);
                }
                else
                {
                    arguments[index] = _arguments[index];
                }
            }
            return strings.Format(_key, arguments) ?? _key;
        }

        private string GetLines(StringHelper strings)
        {
            List<string> texts = new();
            foreach (object line in _lines)
            {
                string text = line as string;
                if (line is LocalizedText localized)
                {
                    text = localized.GetText(strings);
                }
                if (string.IsNullOrWhiteSpace(text) == true)
                {
                    continue;
                }
                if (texts.Contains(text) == true)
                {
                    continue;
                }
                texts.Add(text);
            }
            return string.Join(Environment.NewLine, texts);
        }
    }
}
