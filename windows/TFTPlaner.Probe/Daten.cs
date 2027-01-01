using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Windows;

namespace TFTPlaner.Probe;

public static partial class Program
{
    private sealed class Empfang : IDisposable
    {
        private readonly HttpListener _netz = new();
        public string Adresse { get; }
        public List<(string Art, string Pfad, string Text)> Anfragen { get; } = [];
        public List<string> Fertig { get; } = [];
        public TimeSpan Warten { get; set; }

        public Empfang()
        {
            var frei = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            frei.Start();
            Adresse = $"http://127.0.0.1:{((IPEndPoint)frei.LocalEndpoint).Port}";
            frei.Stop();
            _netz.Prefixes.Add(Adresse + "/");
            _netz.Start();
            _ = Task.Run(async () =>
            {
                while (_netz.IsListening)
                {
                    HttpListenerContext k;
                    try { k = await _netz.GetContextAsync(); } catch (Exception) { return; }
                    var text = "";
                    if (k.Request.HasEntityBody)
                    {
                        using var gzip = new GZipStream(k.Request.InputStream, CompressionMode.Decompress);
                        using var leser = new StreamReader(gzip);
                        text = await leser.ReadToEndAsync();
                    }
                    lock (Anfragen) Anfragen.Add((k.Request.HttpMethod, k.Request.Url!.AbsolutePath, text));
                    _ = Task.Run(async () =>
                    {
                        if (k.Request.HttpMethod == "POST") await Task.Delay(Warten);
                        lock (Fertig) Fertig.Add(k.Request.HttpMethod);
                        k.Response.StatusCode = 204;
                        k.Response.Close();
                    });
                }
            });
        }

        public void Dispose() => _netz.Close();
    }

    private static async Task SendeprobeAsync(AppState state, string ziel)
    {
        using var empfang = new Empfang();
        var id = state.Partien.Aktive?.Id;
        state.BeendePartie();
        _ = state.BewacheVersandAsync(TimeSpan.FromMilliseconds(200));
        state.Versand = new DatenVersand(state.Partien.Ordner, empfang.Adresse);
        state.Partien.SetzePlatz(3, id ?? "");
        await Task.Delay(1500);
        Soll(id is not null && state.TeilenFragen && empfang.Anfragen.Count == 0, "Ohne Zustimmung wird nichts gesendet");
        state.Teilen = true;
        state.Settings.TeilenAb = DateTime.Now.AddHours(-1);
        Soll(await WarteAsync(() => empfang.Anfragen.Count > 0, 10), "Nach der Zustimmung kommt die Partie an");
        await Task.Delay(1000);
        if (empfang.Anfragen.Count == 0) return;
        var (art, pfad, text) = empfang.Anfragen[0];
        File.WriteAllText(Path.Combine(ziel, "spieldaten.json"), text);
        var d = JsonSerializer.Deserialize<DatenPartie>(text)!;
        var r = d.Runden.FirstOrDefault(x => x.Raete.Count > 0);
        Soll(art == "POST" && pfad == "/v1/matches" && empfang.Anfragen.Count == 1 && d.Platz == 3 && d.Coaches.Contains("engine"), $"Die Partie geht einmal hinaus: {empfang.Anfragen.Count}, Platz {d.Platz}, {string.Join(",", d.Coaches)}");
        Soll(r is { Brett.Count: >= 5, Raete.Count: >= 1, Shops.Count: >= 1, Hp: not null, Comp: not null }, $"Runde mit Brett, Rat und Shop: {r?.Runde} Brett {r?.Brett.Count} Räte {r?.Raete.Count} Shops {r?.Shops.Count} HP {r?.Hp} XP {r?.Xp} KI {r?.Ki?.Item}");
        await state.LoescheGesendetesAsync();
        Soll(empfang.Anfragen[^1].Art == "DELETE" && !state.Teilen && state.Settings.Installation is null, $"Löschen meldet sich ab: {empfang.Anfragen[^1].Pfad.Length} Zeichen, {state.TeilenMeldung}");
        await Task.Delay(1000);
        Soll(empfang.Anfragen.Count == 2, "Nach dem Löschen wird nichts mehr gesendet");
        empfang.Warten = TimeSpan.FromSeconds(1.5);
        state.Teilen = true;
        state.Settings.TeilenAb = DateTime.Now.AddHours(-1);
        Soll(await WarteAsync(() => empfang.Anfragen.Count > 2, 10), "Nach neuer Zustimmung wird wieder gesendet");
        await state.LoescheGesendetesAsync();
        Soll(empfang.Fertig.SequenceEqual(["POST", "DELETE", "POST", "DELETE"]) && state.Settings.Installation is null, $"Löschen wartet auf eine laufende Sendung: {string.Join(", ", empfang.Fertig)}");
    }

    private static async Task TeilenbilderAsync(AppState schau, MainWindow haupt, string ziel)
    {
        schau.Settings.Teilen = null;
        schau.Versand = new DatenVersand(schau.Partien.Ordner, "http://127.0.0.1:9");
        foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
        {
            var kurz = sprache == AppLanguage.De ? "de" : "en";
            schau.Settings.Teilen = null;
            schau.Seite = Seite.Comps;
            schau.Language = sprache == AppLanguage.De ? AppLanguage.En : AppLanguage.De;
            schau.Language = sprache;
            await RuheAsync();
            Soll(((FrameworkElement)haupt.FindName("TeilenFrage")).Visibility == Visibility.Visible, $"Die Frage steht im Fenster {kurz}");
            Schreibe(Render(haupt, 1), Path.Combine(ziel, $"fenster-teilen-frage-{kurz}.png"));
            ((System.Windows.Controls.Button)haupt.FindName("TeilenJaBtn")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            schau.Seite = Seite.Einstellungen;
            await RuheAsync();
            var panel = (FrameworkElement)haupt.FindName("TeilenPanel");
            panel.BringIntoView();
            ((System.Windows.Controls.ScrollViewer)haupt.FindName("EinstellungenHost")).ScrollToBottom();
            await RuheAsync();
            Soll(schau.Teilen && schau.Settings.Installation is not null && ((FrameworkElement)haupt.FindName("TeilenFrage")).Visibility == Visibility.Collapsed
                && ((System.Windows.Controls.CheckBox)haupt.FindName("TeilenCheckBox")).IsChecked == true, $"Ja schaltet das Teilen ein und die Frage verschwindet {kurz}");
            Schreibe(Render(haupt, 1), Path.Combine(ziel, $"fenster-teilen-{kurz}.png"));
        }
        ((System.Windows.Controls.ScrollViewer)haupt.FindName("EinstellungenHost")).ScrollToTop();
        schau.Teilen = false;
        await RuheAsync();
    }
}
