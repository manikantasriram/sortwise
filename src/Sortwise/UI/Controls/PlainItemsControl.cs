using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Sortwise.UI.Controls;

/// <summary>
/// An ItemsControl that shows its rows to screen readers as the plain content on screen (text, buttons, switches).
/// The stock ItemsControl wraps each row in a "data item" named after the bound object (e.g. "RuleItem { … }") and,
/// once the list reloads, its buttons drop out of the accessibility tree. Lists here are not selectable, so a plain
/// peer is the honest description.
/// </summary>
public class PlainItemsControl : ItemsControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
