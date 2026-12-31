namespace TFTPlaner;

public sealed partial class AppState
{
    private static readonly TimeSpan MitRuhe = TimeSpan.FromSeconds(1.2);
    private readonly ClaudeCoach _mitCoach = new();
    private MitZug? _mitZug;
    private string? _mitRichtung, _mitWunsch, _mitSchluessel;
    private CancellationTokenSource? _mitCts;
    private (Runde? Runde, int Zahl) _mitFragen;

    public MitZug? MitZug => _mitZug is { } m && Runde is { } r && Engine.Zeit(r) - Engine.Zeit(m.Runde) is >= 0 and <= 1 ? m : null;
    public bool MitspielerDenkt => _mitCts is not null;

    private string MitSystem() => Mitspieler.System(Store, CoachWissen, Language);

    private void VergissMitspieler()
    {
        _mitCts?.Cancel();
        _mitCts = null;
        (_mitZug, _mitRichtung, _mitWunsch, _mitSchluessel) = (null, null, null, null);
        _mitCoach.CancelRunning();
        _mitCoach.MitspielerEnde();
    }

    private void FrageMitspieler()
    {
        if (!MitEngine || !Laeuft || !LiveAktiv || VonHand || _mitCts is not null || !IsProviderReady(Provider) || _engineKern is not { } kern) return;
        if (Zugfrage() is not { Stand: { } vorab } erste || !Bestand.Verlaesslich(vorab) || Mitspieler.Schluessel(erste) == _mitSchluessel) return;
        if (_mitFragen.Runde == erste.Lage.Runde && _mitFragen.Zahl >= Mitspieler.JeRunde) return;
        var cts = _mitCts = new CancellationTokenSource();
        var (anbieter, modell, schluessel, system) = (Provider, Modell, ApiKey, MitSystem());
        _ = Task.Run(async () =>
        {
            bool weiter = false;
            try
            {
                await Task.Delay(MitRuhe, cts.Token);
                var auftrag = await _dispatcher.InvokeAsync(() =>
                {
                    if (cts.IsCancellationRequested || Zugfrage() is not { Stand: { } stand } frage || !Bestand.Verlaesslich(stand)) return ((string Text, Runde Runde, IReadOnlyList<string> Lager)?)null;
                    _mitSchluessel = Mitspieler.Schluessel(frage);
                    _mitFragen = (frage.Lage.Runde, _mitFragen.Runde == frage.Lage.Runde ? _mitFragen.Zahl + 1 : 1);
                    Status = Lang.T("KI spielt mit…", "AI is playing along…", Language);
                    return (Mitspieler.Lage(frage, ZugPlaner.Baue(frage with { Mit = null }, Store), kern, Store, MitZusatz(), _mitZug), frage.Lage.Runde, (frage.Items?.Lager ?? []).ToList());
                });
                if (auftrag is not { } a) return;
                var antwort = await _mitCoach.FrageMitspielerAsync(anbieter, modell, schluessel, system, a.Text, cts.Token);
                weiter = true;
                await _dispatcher.InvokeAsync(() =>
                {
                    if (cts.IsCancellationRequested || Mitspieler.Lies(antwort, a.Runde, a.Lager, Store) is not { } zug) return;
                    _mitZug = zug;
                    Status = Lang.T("KI hat den nächsten Zug geplant", "AI planned the next move", Language);
                    if (zug.Quelle is not null) (_mitRichtung, _mitWunsch) = (zug.Quelle == _mitWunsch ? zug.Quelle : _mitRichtung, zug.Quelle);
                    OnPropertyChanged(nameof(MitZug));
                    EngineAnstossen();
                    RefreshOverlays();
                    if (_boardOverlay is not null && Laeuft) UpdateBoardVisibility();
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is CoachException or InvalidOperationException or System.IO.IOException)
            {
                await _dispatcher.InvokeAsync(() => { if (!cts.IsCancellationRequested) _engineStand.Gescheitert(CoachException.Describe(e, Language)); });
            }
            finally
            {
                await _dispatcher.InvokeAsync(() =>
                {
                    if (!ReferenceEquals(_mitCts, cts)) return;
                    _mitCts = null;
                    if (weiter) FrageMitspieler();
                });
            }
        });
    }

    private IEnumerable<string> MitZusatz()
    {
        if (_augments.Genommen.Count > 0) yield return "AUGMENTS: " + string.Join(", ", _augments.Genommen.Select(a => a.Info.Name));
        if (Gewinnchance?.Top4 is double top4) yield return $"CHANCE AUF TOP 4: {Math.Round(100 * top4)}%";
        if (RivalenWarnung is { } rivale) yield return "RIVALEN: " + rivale.Titel(AppLanguage.De);
        foreach (var tipp in Freischaltungen.Take(2)) yield return $"NOCH GESPERRT: {tipp.Unit.Name}, {tipp.Text(AppLanguage.De, Store)}";
    }
}
