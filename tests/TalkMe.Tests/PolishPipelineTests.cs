using TalkMe.Core;
using TalkMe.Core.Rules;

namespace TalkMe.Tests;

public class PolishPipelineTests
{
    // wie in der App: erst TextCleaner (Fuellwoerter, Sprachbefehle), dann die Regel-Glaettung
    private static string Run(string s, PolishStyle st = PolishStyle.Behutsam) => PolishPipeline.Run(TextCleaner.Clean(s, new TextCleaner.Options()), st);

    // Diktate aus tests/fixtures/polish-de.txt (so, wie sie die Erkennung liefert)
    [Fact]
    public void Selbstkorrektur_ohne_Kommas_und_Fuellwoerter()
        => Assert.Equal("Also ich wollte fragen, ob wir uns am Freitag treffen können so gegen 3 Uhr oder so.",
            Run("Ähm also ich wollte fragen ob wir uns am Dienstag nein warte am Freitag treffen können so gegen drei Uhr oder so."));

    [Fact]
    public void Akku_Satz_mit_falschem_Punkt_und_Zahlen()
        => Assert.Equal("Der Akku hat 48 Volt und 20 Amperestunden also das sind ja dann ungefähr 960 Wattstunden, wenn ich mich nicht verrechne.",
            Run("Der Akku hat. Achtundvierzig Volt und zwanzig Ampere Stunden also das sind ja dann ungefähr neunhundertsechzig Watt Stunden wenn ich mich nicht verrechne."));

    [Fact]
    public void Kaeltemittel_Code_und_Frage()
        => Assert.Equal("Kannst du mal gucken, wie viel Kältemittel R290 in der Anlage drin ist? Und ob der Verdichter Öl verliert?",
            Run("Kannst du mal gucken wie viel Kältemittel R zwei neun null in der Anlage drin ist? Und ob der Verdichter Öl verliert?"));

    [Fact]
    public void Falsches_Fragezeichen_und_Fehlercode()
        => Assert.Equal("Ich habe den Kunden angerufen und der meint, dass die Anlage seit gestern nicht mehr richtig kühlt. Und das Display zeigt irgendwie einen Fehler E12 an.",
            Run("Ich hab den den Kunden angerufen und der meint dass die Anlage seit gestern nicht mehr richtig kühlt? Und das Display zeigt irgendwie einen Fehler E zwölf an."));

    // Etappe 4 (Glaettung auf den Nutzer trimmen): erfundene Saetze nach dem Muster der echten Fehlfaelle
    [Fact]
    public void Satz_mit_Verb_am_Ende_wird_nicht_mit_dem_naechsten_verklebt()
        => Assert.Equal("Dann sollen die Kinder ihre Zettel suchen müssen. Das nächste Spiel ist Topfschlagen.",
            Run("Dann sollen die Kinder ihre Zettel suchen müssen. Das nächste Spiel ist Topfschlagen."));

    [Fact]
    public void Satz_mit_Partikel_am_Ende_bleibt_getrennt()
        => Assert.Equal("Ich habe das tatsächlich alles schon. Der Rest kommt morgen.",
            Run("Ich habe das tatsächlich alles schon. Der Rest kommt morgen."));

    [Fact]
    public void Verb_vor_Zahl_ist_weiterhin_ein_falscher_Punkt()
        => Assert.Equal("Die Anlage hat 12 Volt.", Run("Die Anlage hat. Zwölf Volt."));

    [Fact]
    public void Frage_mit_Verb_am_Anfang_behaelt_das_Fragezeichen()
        => Assert.Equal("War es nicht der Verdichter, der ausgefallen ist?", Run("War es nicht der Verdichter, der ausgefallen ist?"));

    [Fact]
    public void Unbearbeiteter_Text_bleibt_gleich()
        => Assert.Equal("Das ist ein ganz normaler Satz.", Run("Das ist ein ganz normaler Satz."));

    [Fact]
    public void Leer_bleibt_leer() => Assert.Equal("", Run("  "));

    [Fact]
    public void Stark_entfernt_Fuellphrasen()
        => Assert.Equal("Das ist wichtig.", Run("Das ist halt irgendwie wichtig.", PolishStyle.Stark));

    [Fact]
    public void Behutsam_laesst_Fuellphrasen_stehen()
        => Assert.Equal("Das ist halt irgendwie wichtig.", Run("Das ist halt irgendwie wichtig.", PolishStyle.Behutsam));

    [Theory]
    [InlineData("Ich schick dir ne E Mail.", "Ich schick dir ne E-Mail.")]
    [InlineData("Er hat sich einen E Schoter gekauft.", "Er hat sich einen E-Scooter gekauft.")]
    [InlineData("Ich habe nich gesehen dass Es regnet.", "Ich habe nicht gesehen, dass es regnet.")]
    public void Kleine_Umgangssprache_und_Komposita(string input, string expected) => Assert.Equal(expected, Run(input));

    [Fact]
    public void Dauert_bei_langem_Diktat_unter_einer_Sekunde()
    {
        // ~230 Woerter; Schutz gegen quadratisches Wachstum (gemessen auf dem gedrosselten Laptop: 50-150 ms)
        string[] parts =
        {
            "Der Akku hat. Achtundvierzig Volt und zwanzig Ampere Stunden also das sind ja dann ungefähr neunhundertsechzig Watt Stunden wenn ich mich nicht verrechne.",
            "Kannst du mal gucken wie viel Kältemittel R zwei neun null in der Anlage drin ist? Und ob der Verdichter Öl verliert?",
            "Wir treffen uns am Dienstag nein warte am Freitag um zehn Uhr und besprechen erstens das Budget zweitens den Umzug und drittens die neuen Mitarbeiter.",
            "Ich hab den den Kunden angerufen und der meint dass die Anlage seit gestern nicht mehr richtig kühlt? Und das Display zeigt irgendwie einen Fehler E zwölf an.",
            "Das Meeting war eigentlich ganz gut wir haben über das Budget gesprochen über die neuen Mitarbeiter und ähm über den Umzug im März.",
            "Ich finde das Programm voll gut aber es soll noch schneller werden und weniger Ram brauchen und die Sätze sollen ordentlich sein.",
            "Schreib mir eine kurze Mail an Tom dass ich morgen später komme weil ich noch zum Arzt muss und danach direkt zum Kunden fahre.",
            "Also die Sache ist ja die dass wir eigentlich ich meine wir hätten das schon letzte Woche machen müssen aber jetzt ist es halt so.",
        };
        string text = string.Join(" ", parts.Concat(parts.Select(p => p.Replace("Tom", "Anna"))));
        PolishPipeline.WarmUp();
        Run(text);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 10; i++) Run(text);
        Assert.True(sw.ElapsedMilliseconds / 10 < 1000, $"{sw.ElapsedMilliseconds / 10} ms pro Durchlauf");
    }
}

public class PolishPipelineExtraTests
{
    private static string Run(string s, PolishStyle st = PolishStyle.Behutsam) => PolishPipeline.Run(TextCleaner.Clean(s, new TextCleaner.Options()), st);

    [Fact]
    public void Aufzaehlung_erstens_zweitens_ohne_Satzzeichen()
        => Assert.Equal("1. Die Anlage abschalten\n2. Das Kältemittel absaugen\n3. Den Verdichter ausbauen",
            Run("Erstens die Anlage abschalten zweitens das Kältemittel absaugen und drittens den Verdichter ausbauen"));

    [Theory]
    [InlineData("Das ist doch nicht dein Ernst oder?", "Das ist doch nicht dein Ernst, oder?")]
    [InlineData("Wir machen das morgen ne?", "Wir machen das morgen, ne?")]
    public void Frage_Anhaengsel_behaelt_Fragezeichen(string input, string expected)
        => Assert.EndsWith("?", Run(input));

    [Theory]
    [InlineData("Der Termin ist um vierzehn Uhr dreißig.", "Der Termin ist um 14:30 Uhr.")]
    [InlineData("Wir treffen uns um drei Uhr.", "Wir treffen uns um 3 Uhr.")]
    [InlineData("Ich brauche noch ne Rechnung für das Material.", "Ich brauche noch eine Rechnung für das Material.")]
    [InlineData("Hallo Peter ich wollte dir kurz sagen dass es klappt.", "Hallo Peter, ich wollte dir kurz sagen, dass es klappt.")]
    public void Weitere_Regeln(string input, string expected) => Assert.Equal(expected, Run(input));
}
