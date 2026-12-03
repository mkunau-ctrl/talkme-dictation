using TalkMe.Core;
using TalkMe.Core.Prompt;
using Xunit;

namespace TalkMe.Tests;

/// <summary>
/// Testfaelle fuer den Prompt-Modus. Die Ausloeser-Saetze stammen aus Flow (leonschmidt020-bot/flow, MIT, windows/src/agentPrompt/testSet.ts,
/// erfundene Saetze ohne private Daten); erwartet wird der Anfang des Rests nach dem Ausloeser (null = kein Ausloeser).
/// </summary>
public class PromptModeTests
{
    public static IEnumerable<object?[]> Triggers() => new[]
    {
        new object?[] { "Prompt: Bau mir eine Funktion, die CSV-Dateien einliest.", "Bau mir eine Funktion" },
        new object?[] { "Promt, bitte prüf die Tests im Ordner tests und mach sie grün.", "Bitte prüf die Tests" },
        new object?[] { "Brompt: fix den Bug im Login-Formular.", "Fix den Bug" },
        new object?[] { "Prompt. Recherchier, welche Vektor-Datenbanken es gibt.", "Recherchier, welche" },
        new object?[] { "Agent-Prompt: Refactor die Settings-Seite in drei Komponenten.", "Refactor die Settings-Seite" },
        new object?[] { "Agenten Prompt, schreib Tests für den Parser und lass sie laufen.", "Schreib Tests für den Parser" },
        new object?[] { "Prompt für den Agent: implementier den Export als PDF.", "Implementier den Export" },
        new object?[] { "Prompt für Claude Code: lösch nichts, aber räum den Ordner scripts auf.", "Lösch nichts" },
        new object?[] { "Prompt an den Agenten, check die Logs vom Server und fass die Fehler zusammen.", "Check die Logs" },
        new object?[] { "Ich mache jetzt einen Prompt. Es geht um die Upload-Seite, die bricht bei großen Dateien ab.", "Es geht um die Upload-Seite" },
        new object?[] { "Okay, ich mach jetzt mal einen Prompt für den Agenten: die App soll beim Start schneller laden.", "Die App soll beim Start" },
        new object?[] { "Also ich mache jetzt einen neuen Promt, bitte bau einen Dark Mode in die Einstellungen.", "Bitte bau einen Dark Mode" },
        new object?[] { "Ich diktier dir jetzt einen Prompt: prüf alle Links auf der Webseite.", "Prüf alle Links" },
        new object?[] { "Mach daraus einen Prompt: die Suche soll auch Tippfehler finden und Umlaute ignorieren.", "Die Suche soll auch" },
        new object?[] { "Die Suche soll auch Tippfehler finden und Umlaute ignorieren, mach daraus einen Prompt.", "Die Suche soll auch" },
        new object?[] { "Bau die Anmeldung mit Magic Link um und entfern das Passwortfeld. Mach mir bitte daraus einen Agent-Prompt.", "Bau die Anmeldung" },
        new object?[] { "Neuer Prompt: erstelle eine README mit Installationsanleitung.", "Erstelle eine README" },
        new object?[] { "Jetzt kommt ein Prompt: migrier die Datenbank auf Postgres 17.", "Migrier die Datenbank" },
        new object?[] { "Prompt fix den Crash beim Öffnen von leeren Dateien und schreib einen Test dazu.", "Fix den Crash" },
        new object?[] { "Prompt: Build a small CLI that renames photos by date.", "Build a small CLI" },
        new object?[] { "Agent prompt: add retry logic to the upload client with three attempts.", "Add retry logic" },
        new object?[] { "I'm going to make a prompt. Refactor the payment module and keep the public API.", "Refactor the payment module" },
        new object?[] { "Let me write a prompt for Claude: investigate why the build takes ten minutes.", "Investigate why the build" },
        new object?[] { "Please add dark mode to the settings page and make it follow the system. Turn this into a prompt.", "Please add dark mode" },
        new object?[] { "Here's a prompt: write unit tests for the date parser.", "Write unit tests" },
        new object?[] { "Prompt Mode: prüf, ob die Push-Benachrichtigungen auf dem iPhone ankommen.", "Prüf, ob die Push" },
        // kein Ausloeser: Saetze UEBER Prompts
        new object?[] { "Prompt Engineering ist ein spannendes Thema für unseren Workshop.", null },
        new object?[] { "Der Prompt war viel zu lang, deshalb hat es nicht geklappt.", null },
        new object?[] { "Prompt ist ein englisches Wort.", null },
        new object?[] { "Kannst du mir den Prompt von gestern nochmal schicken?", null },
        new object?[] { "Prompt.", null },
        new object?[] { "Ich finde, der Agent hat das gut gemacht.", null },
        new object?[] { "Wir haben über Prompt Injection gesprochen und das war interessant.", null },
        new object?[] { "Mach bitte Pizza zum Abendessen.", null },
        new object?[] { "Prompt caching spart bei langen Anfragen viel Geld.", null },
        new object?[] { "The prompt was too long for the model.", null },
        new object?[] { "Prompts sind wie Rezepte, finde ich.", null },
    };

    [Theory]
    [MemberData(nameof(Triggers))]
    public void Trigger_is_recognised_or_ignored(string dictation, string? expectedStart)
    {
        var m = PromptTrigger.Match(dictation);
        if (expectedStart == null) Assert.Null(m);
        else
        {
            Assert.NotNull(m);
            Assert.StartsWith(expectedStart, m!.Body);
        }
    }

    [Fact]
    public void Trigger_at_end_adds_final_period()
    {
        var m = PromptTrigger.Match("Die Suche soll auch Tippfehler finden und Umlaute ignorieren, mach daraus einen Prompt");
        Assert.NotNull(m);
        Assert.True(m!.AtEnd);
        Assert.EndsWith(".", m.Body);
    }

    private const string Long1 =
        "Okay also es geht um die Settings Page im Dashboard, die ist gerade echt langsam, wenn man die öffnet dauert das so drei Sekunden. " +
        "Bau das bitte so um, dass nur die ersten fünfzig geladen werden und dann Infinite Scroll. " +
        "Und prüf, ob der Endpoint slash api slash users einen limit Parameter hat, sonst ergänz den im Backend. " +
        "Keine neuen Dependencies und die Tests müssen danach grün sein.";

    [Fact]
    public void Structure_sorts_a_dictation_into_sections()
    {
        string s = PromptStructurer.Structure(Long1);
        Assert.StartsWith("**Ziel:**", s);
        Assert.Contains("## Kontext", s);
        Assert.Contains("## Aufgabe", s);
        Assert.Contains("1. ", s);
        // Mischsatz "Keine neuen Dependencies und die Tests müssen grün sein" zählt als Akzeptanzkriterium
        Assert.Contains("## Akzeptanzkriterien", s);
        Assert.True(s.IndexOf("Keine neuen Dependencies", StringComparison.Ordinal) > s.IndexOf("## Akzeptanzkriterien", StringComparison.Ordinal));
    }

    [Fact]
    public void Structure_puts_prohibitions_under_rules()
    {
        string s = PromptStructurer.Structure("Bau mir bitte eine Suche für die Liste. Fass die Datenbank nicht an.");
        int rules = s.IndexOf("## Regeln", StringComparison.Ordinal);
        Assert.True(rules >= 0);
        Assert.True(s.IndexOf("nicht an", StringComparison.Ordinal) > rules);
    }

    [Fact]
    public void Structure_never_loses_numbers()
    {
        string s = PromptStructurer.Structure("Bau das bitte so um, dass nur die ersten 50 Einträge geladen werden und prüf die Datei SettingsPanel.tsx. Maximal 12 Sekunden.");
        Assert.Contains("50", s);
        Assert.Contains("12", s);
        Assert.Contains("SettingsPanel.tsx", s);
    }

    [Fact]
    public void Structure_puts_questions_under_open_points()
    {
        string s = PromptStructurer.Structure("Bau mir bitte eine Suche für die Liste. Ich weiß nicht genau, ob die Suche auch Umlaute ignorieren soll.");
        Assert.Contains("## Offene Punkte", s);
    }

    [Fact]
    public void Structure_uses_english_headings_for_english_dictation()
    {
        string s = PromptStructurer.Structure("Please add a dark mode to the settings page and make sure that it follows the system. The tests should pass afterwards and do not touch the database.");
        Assert.StartsWith("**Goal:**", s);
        Assert.Contains("## Task", s);
    }

    [Fact]
    public void DictationText_turns_a_prompt_dictation_into_a_structured_prompt()
    {
        var settings = new Settings();
        string r = DictationText.Finish("Prompt: Bau mir eine Funktion, die CSV-Dateien einliest. Keine neuen Dependencies.", settings);
        Assert.StartsWith("**Ziel:**", r);
        Assert.Contains("CSV-Dateien", r);
    }

    [Fact]
    public void DictationText_ignores_prompt_mode_when_switched_off()
    {
        var settings = new Settings { PromptModeEnabled = false };
        string r = DictationText.Finish("Prompt: Bau mir eine Funktion, die CSV-Dateien einliest.", settings);
        Assert.DoesNotContain("**Ziel:**", r);
    }

    [Fact]
    public void DictationText_leaves_normal_sentences_alone()
    {
        string r = DictationText.Finish("Der Prompt war viel zu lang, deshalb hat es nicht geklappt.", new Settings());
        Assert.DoesNotContain("**Ziel:**", r);
    }
}
