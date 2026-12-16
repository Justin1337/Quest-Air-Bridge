using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AirBridge.App;

public partial class MainWindow
{
    // Passwort und QR-Code sind nie gleichzeitig sichtbar. Im Leerlauf
    // bleiben beide Timer angehalten.
    private readonly DispatcherTimer _displayTimeout = new(DispatcherPriority.Input);
    private readonly DispatcherTimer _copyFeedback = new() { Interval = TimeSpan.FromSeconds(2) };
    internal Action<string> CopyPassword { get; set; } = Clipboard.SetText;

    private void InitializePrivacy(TimeSpan displayLimit)
    {
        _displayTimeout.Interval = displayLimit;
        _displayTimeout.Tick += (_, _) =>
        {
            _displayTimeout.Stop();
            HideSensitiveViews();
        };
        _copyFeedback.Tick += (_, _) => ResetCopyFeedback();
        Deactivated += (_, _) => HideSensitiveViews();
        Closed += (_, _) =>
        {
            _displayTimeout.Stop();
            _copyFeedback.Stop();
            _pendingTimer.Stop();
        };
        SsidBox.TextChanged += (_, _) => ClearInputError("UiInvalidName");
        PasswordBox.PasswordChanged += (_, _) => PasswordEdited();
        VisiblePasswordBox.TextChanged += (_, _) =>
        {
            if (VisiblePasswordBox.Visibility != Visibility.Visible) return;
            PasswordEdited();
            RestartDisplayTimeout();
        };
    }

    private void PasswordEdited()
    {
        if (_copyFeedback.IsEnabled) ResetCopyFeedback();
        ClearInputError("UiInvalidPassword");
    }

    private void ClearInputError(string key)
    {
        if (_inputError != key) return;
        _inputError = null;
        if (_lastStatus is not null) Render(_lastStatus);
    }

    private void RestartDisplayTimeout()
    {
        _displayTimeout.Stop();
        _displayTimeout.Start();
    }

    internal void HideSensitiveViews()
    {
        HidePassword();
        HideQr();
    }

    private void HidePassword()
    {
        if (VisiblePasswordBox.Visibility != Visibility.Visible) return;
        _displayTimeout.Stop();
        bool hadFocus = VisiblePasswordBox.IsKeyboardFocusWithin;
        // Auch gelöschte Zeichen und Leerzeichen unverändert übernehmen.
        VisiblePasswordBox.Visibility = Visibility.Collapsed;
        if (PasswordBox.Password != VisiblePasswordBox.Text)
            PasswordBox.Password = VisiblePasswordBox.Text;
        VisiblePasswordBox.Clear();
        RevealBox.IsChecked = false;
        PasswordBox.Visibility = Visibility.Visible;
        if (hadFocus && IsActive) PasswordBox.Focus();
    }

    private void RevealBox_Changed(object sender, RoutedEventArgs e)
    {
        if (RevealBox.IsChecked != true) { HidePassword(); return; }
        if (!RevealBox.IsEnabled || MenuOverlay.Visibility == Visibility.Visible ||
            CredentialsPanel.Visibility != Visibility.Visible || _suspended || _closeRequested)
        {
            RevealBox.IsChecked = false;
            return;
        }
        VisiblePasswordBox.Text = PasswordBox.Password;
        VisiblePasswordBox.Visibility = Visibility.Visible;
        PasswordBox.Visibility = Visibility.Collapsed;
        RestartDisplayTimeout();
    }

    private void CopyPassword_Click(object sender, RoutedEventArgs e)
    {
        if (!CopyPasswordButton.IsEnabled || MenuOverlay.Visibility == Visibility.Visible ||
            CredentialsPanel.Visibility != Visibility.Visible || _suspended || _closeRequested) return;
        HidePassword();
        ResetCopyFeedback();
        try
        {
            CopyPassword(PasswordBox.Password);
            CopyPasswordButton.SetResourceReference(ContentControl.ContentProperty, "UiCopied");
        }
        catch (Exception)
        {
            // Keine Ausnahmetexte oder Eingaben im Verbindungsstatus ausgeben.
            CopyPasswordButton.SetResourceReference(ContentControl.ContentProperty, "UiCopyFailed");
            CopyPasswordButton.SetResourceReference(ToolTipProperty, "UiCopyRetry");
        }
        _copyFeedback.Start();
    }

    private void ResetCopyFeedback()
    {
        _copyFeedback.Stop();
        CopyPasswordButton.ClearValue(ToolTipProperty);
        CopyPasswordButton.SetResourceReference(ContentControl.ContentProperty, "UiCopy");
    }
}
