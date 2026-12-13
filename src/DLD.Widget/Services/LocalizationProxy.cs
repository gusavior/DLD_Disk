using System.ComponentModel;
using DLD.Core.Localization;

namespace DLD.Widget.Services;

public sealed class LocalizationProxy : INotifyPropertyChanged
{
    public static LocalizationProxy Instance { get; } = new();

    private AppLanguage _language = AppLanguage.Auto;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? LanguageChanged;

    public AppLanguage Language
    {
        get => _language;
        set
        {
            if (_language == value) return;
            _language = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string this[string key] => DldStrings.Get(key, _language);

    public string Format(string key, params object[] args) => DldStrings.Format(key, _language, args);
}
