using System;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Bough.App.Views
{
    // Lets a screen reader read the whole text, including the lines that are not drawn.
    public class DiffPreviewAutomationPeer : ControlAutomationPeer, IValueProvider
    {
        private readonly DiffPreviewTextBlock _owner;

        public DiffPreviewAutomationPeer(DiffPreviewTextBlock owner) : base(owner)
        {
            _owner = owner;
        }

        public bool IsReadOnly { get { return true; } }

        public string Value { get { return _owner.GetShownText(); } }

        public void SetValue(string value)
        {
            throw new InvalidOperationException();
        }

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Edit;
        }
    }
}
