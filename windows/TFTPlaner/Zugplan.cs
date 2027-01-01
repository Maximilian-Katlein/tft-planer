namespace TFTPlaner;

public sealed record BankFigur(string? Unit, int Sterne, IReadOnlyList<string> Items, int Platz, double Sicher, IReadOnlyList<UnitWert>? Moeglich = null);

public sealed record EigenerStand(Runde Runde, IReadOnlyList<LeserFigur> Brett, IReadOnlyList<BankFigur> Bank, bool? Frei = null);

public sealed record ZugKauf(UnitInfo Unit, IReadOnlyList<int> Plaetze, int Sterne, bool AufsFeld);

public sealed record ZugStellen(UnitInfo Unit, int Row, int Col, int? VonBank, bool AusShop, UnitInfo? Statt, (int Row, int Col)? VonFeld = null);

public sealed record ZugVerkauf(UnitInfo Unit, int? Platz, int Gold = 0);

public sealed record ZugBau(ItemInfo Item, IReadOnlyList<string> Teile, UnitInfo Traeger, int? Row, int? Col);

public sealed record ZugHalten(ItemInfo Item, string Habe, string Fehlt, UnitInfo Traeger);

public enum GoldArt { Sparen, Xp, Level, Rollen, LevelRollen }

public sealed record ZugGold(GoldArt Art, int Zahl, int? Level = null, UnitInfo? Bis = null, int BisSterne = 0, (int Level, Runde Bei)? Dann = null);

public sealed record ZugWarten(string Titel, string Text);

public enum WegStand { Fertig, Jetzt, Kommt }

public sealed record WegUnit(UnitInfo Unit, int Sterne, bool Da);

public sealed record WegSchritt(string Runde, int Level, GoldArt Art, IReadOnlyList<WegUnit> Units, WegStand Stand);

public sealed record GoldenerWeg(int CompIndex, string Comp, UnitInfo? Carry, IReadOnlyList<WegSchritt> Schritte, int Da, int Von, bool Offen);

public sealed record Zugplan(Runde Runde, IReadOnlyList<ZugKauf> Kaeufe, IReadOnlyList<ZugStellen> Stellen, IReadOnlyList<ZugVerkauf> Verkaeufe,
    ZugBau? Bau, ZugGold Gold, GoldenerWeg Weg, string? Hinweis = null, ZugWarten? Warten = null, int? NachVerkauf = null, ZugHalten? Halten = null, string? Naechste = null);
