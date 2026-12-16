using System.IO;
using System.Windows;
using System.Windows.Markup;
using AirBridge.Core;
using Windows.Storage;

namespace AirBridge.App;

public partial class MainWindow
{
    private bool _english;
    private const string Preference = "Language";
    private readonly ResourceDictionary _labels = new();

    // Die Sprache wird unabhängig vom Autostart gespeichert.
    private void InitializeLanguage(bool? choice)
    {
        Resources.MergedDictionaries.Add(_labels);
        SetLanguage(choice ?? ReadEnglishPreference());
    }

    private static bool ReadEnglishPreference()
    {
        try { return ApplicationData.Current.LocalSettings.Values.TryGetValue(Preference, out var saved) && saved as string == "en"; }
        catch (Exception)
        {
            try { return File.ReadAllText(PortableLanguagePath).Trim() == "en"; }
            catch (Exception) { return false; }
        }
    }

    private static string PortableLanguagePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "QuestAirBridge", "language.txt");

    internal Action<bool> SaveLanguage { get; set; } = WriteLanguagePreference;

    private void Language_Checked(object sender, RoutedEventArgs e)
    {
        bool english = sender == EnglishOption;
        if (_english == english) return;
        SetLanguage(english);
        SaveLanguage(english);
    }

    private static void WriteLanguagePreference(bool english)
    {
        try { ApplicationData.Current.LocalSettings.Values[Preference] = english ? "en" : "de"; }
        catch (Exception)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PortableLanguagePath)!);
                File.WriteAllText(PortableLanguagePath, english ? "en" : "de");
            }
            catch (Exception) { /* Die gewählte Sprache gilt trotzdem bis zum Schließen. */ }
        }
    }

    internal void SetLanguage(bool english)
    {
        HidePassword();
        _english = english;
        _shownRadioState = null;
        var file = english ? "English" : "Deutsch";
        _labels.Source = new Uri($"/AirBridge.Quest3;component/Language/{file}.xaml", UriKind.Relative);
        Language = XmlLanguage.GetLanguage(english ? "en-US" : "de-DE");
        EnglishOption.IsChecked = english;
        GermanOption.IsChecked = !english;
        Window_StateChanged(this, EventArgs.Empty);
        // Nur den zuletzt ermittelten Zustand neu zeichnen. Kein Netzaufruf.
        if (_lastStatus is not null) DisplayStatus(_lastStatus, translating: true);
        if (_inputError is { } key) ShowInputError(key);
        UpdateTray();
    }

    private string T(string german, string english) => _english ? english : german;
    private string Translate(string value) => _english ? BridgeText.English(value) : value;
}
