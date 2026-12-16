using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

// WPF-Bedienmuster direkt am Testfenster aufrufen. Kein echter Tastendruck.
internal static class AssistiveInput
{
    internal static void Toggle(CheckBox element) =>
        Pattern<IToggleProvider>(element, PatternInterface.Toggle).Toggle();

    internal static void Select(RadioButton element) =>
        Pattern<ISelectionItemProvider>(element, PatternInterface.SelectionItem).Select();

    private static T Pattern<T>(UIElement element, PatternInterface pattern) where T : class =>
        UIElementAutomationPeer.CreatePeerForElement(element)?.GetPattern(pattern) as T ??
            throw new InvalidOperationException($"Bedienmuster {pattern} fehlt.");
}
