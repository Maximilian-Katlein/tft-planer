using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;

namespace TFTPlaner;

public partial class AccountMetaWindow : Window
{
    private readonly AppState _state;
    private bool _syncing;

    public AccountMetaWindow(AppState state)
    {
        _state = state;
        InitializeComponent();
        System.ComponentModel.PropertyChangedEventHandler onChange = (_, _) => Dispatcher.Invoke(Sync);
        _state.PropertyChanged += onChange;
        Closed += (_, _) => _state.PropertyChanged -= onChange;
        Sync();
    }

    private void Sync()
    {
        _syncing = true;
        try
        {
            var lang = _state.Language;
            Title = Lang.T("Konto & KI-Meta-Agent", "Account & AI Meta Agent", lang);
            HeadingText.Text = Title;
            ProviderGroup.Header = Lang.T("KI-Subscription / Anbieter verbinden", "Connect AI Subscription / Provider", lang);
            MetaGroup.Header = Lang.T("KI-Meta-Research-Agent", "AI Meta Research Agent", lang);
            LoginBtn.Content = Lang.T("Abo verbinden (Login)", "Connect Subscription (Login)", lang);
            ClaudeModelLabel.Text = Lang.T("Claude-Modell:", "Claude model:", lang);
            MetaDesc.Text = Lang.T(
                "Der Agent lädt die aktuellen Top-Comps inkl. 4×7-Hex-Positionen von tft.build, baut frische Spielpläne & Pivot-Regeln mit deinem verbundenen KI-Abo und aktualisiert die App sofort live.",
                "The agent fetches current top comps including 4×7 hex layouts from tft.build, builds fresh phase plans & pivot rules with your connected AI subscription, and updates the app live.",
                lang);
            UpdateMetaBtn.Content = _state.MetaLaedt
                ? Lang.T("Agent recherchiert…", "Agent researching…", lang)
                : Lang.T("Meta jetzt per KI aktualisieren", "Update Meta with AI now", lang);
            RestoreMetaBtn.Content = Lang.T("Standard-Meta wiederherstellen", "Restore default meta", lang);

            ProviderCombo.SelectedIndex = _state.Provider switch
            {
                AboAnbieter.Codex => 1,
                AboAnbieter.Gemini => 2,
                AboAnbieter.Api => 3,
                _ => 0
            };
            ClaudeModelCombo.SelectedIndex = _state.Modell == CoachModell.Haiku ? 1 : 0;
            if (ApiKeyBox.Password != _state.ApiKey) ApiKeyBox.Password = _state.ApiKey;

            bool ready = _state.IsProviderReady(_state.Provider);
            StatusDot.Fill = ready ? Brushes.SeaGreen : Brushes.DarkOrange;
            ProviderStatusText.Text = ready
                ? Lang.T($"{_state.Provider.Title()} ist bereit.", $"{_state.Provider.Title()} is ready.", lang)
                : Lang.T($"{_state.Provider.Title()} nicht gefunden — CLI installieren & einloggen.", $"{_state.Provider.Title()} not found — install CLI & sign in.", lang);

            LoginBtn.Visibility = _state.Provider == AboAnbieter.Api ? Visibility.Collapsed : Visibility.Visible;
            ClaudeModelRow.Visibility = _state.ClaudeAktiv ? Visibility.Visible : Visibility.Collapsed;
            MetaModelRow.Visibility = ClaudeModelRow.Visibility;
            MetaModelLabel.Text = Lang.T("Modell für den Meta-Check:", "Meta check model:", lang);
            MetaModelCombo.SelectedIndex = _state.MetaModell == CoachModell.Sonnet ? 1 : 0;
            MetaModelCombo.IsEnabled = !_state.MetaLaedt;
            ApiKeyRow.Visibility = _state.Provider == AboAnbieter.Api ? Visibility.Visible : Visibility.Collapsed;

            UpdateMetaBtn.IsEnabled = !_state.MetaLaedt && ready;
            RestoreMetaBtn.IsEnabled = !_state.MetaLaedt;
            MetaStatusText.Text = _state.MetaStatus;
        }
        finally { _syncing = false; }
    }

    private void ProviderCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _state.Provider = ProviderCombo.SelectedIndex switch
        {
            1 => AboAnbieter.Codex,
            2 => AboAnbieter.Gemini,
            3 => AboAnbieter.Api,
            _ => AboAnbieter.Claude
        };
    }

    private void ClaudeModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _state.Modell = ClaudeModelCombo.SelectedIndex == 1 ? CoachModell.Haiku : CoachModell.Sonnet;
    }

    private void MetaModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing) _state.MetaModell = MetaModelCombo.SelectedIndex == 1 ? CoachModell.Sonnet : CoachModell.Opus;
    }

    private void ApiKeyBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (!_syncing) _state.ApiKey = ApiKeyBox.Password;
    }

    private void LoginBtn_Click(object sender, RoutedEventArgs e) => CliHelper.OpenLoginInTerminal(_state.Provider);
    private void UpdateMetaBtn_Click(object sender, RoutedEventArgs e) => _state.RunMetaResearchAgent();
    private void RestoreMetaBtn_Click(object sender, RoutedEventArgs e) => _state.RestoreDefaultMeta();
}
