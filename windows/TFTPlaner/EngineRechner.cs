using System.Text.Json;

namespace TFTPlaner;

public sealed record EngineAnfrage(EngineLage Lage, IReadOnlyDictionary<string, double> Bonus, string? Fest, int? Hp, string? Anfang = null);

public sealed record EngineErgebnis(EngineAnfrage Anfrage, VerlaufRat Rat, int Stand);

public sealed class EngineRechner(Engine engine, Action<EngineErgebnis> fertig, Action<Exception>? fehler = null, TimeSpan? sammeln = null)
{
    private readonly EngineVerlauf _verlauf = new(engine, nurStark: true);
    private readonly object _tor = new();
    private readonly object _seriell = new();
    private readonly TimeSpan _sammeln = sammeln ?? TimeSpan.FromMilliseconds(80);
    private string? _schluessel;
    private Task _lauf = Task.CompletedTask;
    private int _stand;
    private bool _begonnen;

    private const int AnfangAbStage = 3;

    public bool Aktuell(int stand) => stand == Volatile.Read(ref _stand);

    public Task Rechne(EngineAnfrage anfrage)
    {
        var schluessel = JsonSerializer.Serialize(anfrage);
        lock (_tor)
        {
            if (schluessel == _schluessel) return _lauf;
            _schluessel = schluessel;
            int stand = Interlocked.Increment(ref _stand);
            return _lauf = Task.Run(async () =>
            {
                await Task.Delay(_sammeln);
                try
                {
                    VerlaufRat rat;
                    lock (_seriell)
                    {
                        if (!Aktuell(stand)) return;
                        if (!_begonnen) _verlauf.Beginne(anfrage.Lage.Runde.Stage >= AnfangAbStage ? anfrage.Anfang : null);
                        _begonnen = true;
                        rat = _verlauf.Neu(anfrage.Lage, anfrage.Bonus, anfrage.Fest);
                    }
                    if (Aktuell(stand)) fertig(new EngineErgebnis(anfrage, rat, stand));
                }
                catch (Exception e) { fehler?.Invoke(e); }
            });
        }
    }

    public async Task RuheAsync()
    {
        while (true)
        {
            Task lauf;
            lock (_tor) lauf = _lauf;
            await lauf;
            lock (_tor)
                if (ReferenceEquals(lauf, _lauf)) return;
        }
    }

    public void Vergiss()
    {
        lock (_tor)
        {
            _schluessel = null;
            Interlocked.Increment(ref _stand);
        }
        lock (_seriell)
        {
            _verlauf.Vergiss();
            _begonnen = false;
        }
    }
}
