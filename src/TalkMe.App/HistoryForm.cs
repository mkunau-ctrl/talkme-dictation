using System.Diagnostics;
using TalkMe.Core;

namespace TalkMe.App;

/// <summary>
/// Verlaufsfenster: letzte Diktate, Kopieren per Doppelklick oder Knopf, "Neu erkennen" fuer gesicherte Aufnahmen
/// (z. B. wenn die Erkennung fehlgeschlagen ist), Aufnahme im Explorer zeigen, alles loeschen.
/// </summary>
internal sealed class HistoryForm : Form
{
    private const string NotRecognizedLabel = "[nicht erkannt – Aufnahme gesichert, „Neu erkennen“ drücken]";
    private readonly History _history;
    private readonly Func<string, string>? _rerecognize;
    private readonly ListView _list = new()
    {
        View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, MultiSelect = false, HideSelection = false,
    };
    private readonly TextBox _preview = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Bottom, Height = 110, ScrollBars = ScrollBars.Vertical };
    private readonly Button _again = new() { Text = "Neu erkennen", AutoSize = true };
    private readonly Button _show = new() { Text = "Aufnahme zeigen", AutoSize = true };

    public HistoryForm(History history, Func<string, string>? rerecognize = null)
    {
        _history = history;
        _rerecognize = rerecognize;
        Text = "TalkMe – Verlauf";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(760, 520);
        StartPosition = FormStartPosition.CenterScreen;

        _list.Columns.Add("Zeit", 110);
        _list.Columns.Add("", 26);
        _list.Columns.Add("Text", 590);
        _list.SelectedIndexChanged += (_, _) => UpdateSelection();
        _list.DoubleClick += (_, _) => Copy();

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(6) };
        var copy = new Button { Text = "Kopieren", AutoSize = true };
        var clear = new Button { Text = "Verlauf löschen", AutoSize = true };
        copy.Click += (_, _) => Copy();
        _again.Click += async (_, _) => await Rerecognize();
        _show.Click += (_, _) =>
        {
            var a = Selected()?.Audio;
            if (a != null && File.Exists(a)) Process.Start("explorer.exe", $"/select,\"{a}\"");
        };
        clear.Click += (_, _) =>
        {
            if (MessageBox.Show("Ganzen Verlauf löschen? (Gesicherte Aufnahmen bleiben bis zum automatischen Aufräumen erhalten.)",
                    "TalkMe", MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                _history.Clear();
                Reload();
            }
        };
        bar.Controls.AddRange(new Control[] { copy, _again, _show, clear });

        Controls.Add(_list);
        Controls.Add(_preview);
        Controls.Add(bar);
        Reload();
    }

    private HistoryEntry? Selected() => _list.SelectedItems.Count == 0 ? null : (HistoryEntry)_list.SelectedItems[0].Tag!;

    private void UpdateSelection()
    {
        var e = Selected();
        _preview.Text = e == null ? "" : e.NotRecognized ? NotRecognizedLabel : e.Text;
        bool hasAudio = e?.Audio != null && File.Exists(e.Audio);
        _again.Enabled = hasAudio && _rerecognize != null;
        _show.Enabled = hasAudio;
    }

    private void Copy()
    {
        var e = Selected();
        if (e != null && !e.NotRecognized && e.Text.Length > 0) Clipboard.SetText(e.Text);
    }

    private async Task Rerecognize()
    {
        var e = Selected();
        if (e?.Audio == null || _rerecognize == null) return;
        _again.Enabled = false;
        _again.Text = "Erkenne …";
        try
        {
            string audio = e.Audio;
            string text = await Task.Run(() => _rerecognize(audio));
            _history.UpdateText(e, text);
            if (text.Length == 0) MessageBox.Show("Auch beim zweiten Versuch wurde nichts erkannt.", "TalkMe");
        }
        catch (Exception ex)
        {
            MessageBox.Show("Neu erkennen fehlgeschlagen:\n" + ex.Message, "TalkMe");
        }
        finally
        {
            _again.Text = "Neu erkennen";
            Reload();
        }
    }

    private void Reload()
    {
        var selectedTime = Selected()?.Time;
        _list.Items.Clear();
        foreach (var e in _history.Entries)
        {
            var item = new ListViewItem(e.Time.ToString("dd.MM. HH:mm")) { Tag = e };
            item.SubItems.Add(e.Audio != null && File.Exists(e.Audio) ? "🎤" : "");
            item.SubItems.Add(e.NotRecognized ? NotRecognizedLabel : e.Text.Replace("\n", " ⏎ "));
            if (e.NotRecognized) item.ForeColor = Color.Firebrick;
            _list.Items.Add(item);
            if (e.Time == selectedTime) item.Selected = true;
        }
        if (_list.SelectedItems.Count == 0 && _list.Items.Count > 0) _list.Items[0].Selected = true;
        UpdateSelection();
    }
}
