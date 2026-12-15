// The window: three cards (photo, resume, portfolio), one Save button. C# 5, see build.ps1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Theme
{
    public static readonly Color Back = Color.FromArgb(28, 28, 30), Card = Color.FromArgb(44, 44, 46), Chip = Color.FromArgb(72, 72, 74),
        Text = Color.FromArgb(245, 245, 247), Soft = Color.FromArgb(174, 174, 178), Blue = Color.FromArgb(0, 113, 227);
    public static float Scale = 1;
    public static int Px(int value) { return (int)Math.Round(value * Scale); }
    public static Font Font(float size, bool bold) { return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size); }

    public static void Fill(Graphics g, Color colour, Rectangle r, int radius)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int d = radius * 2;
        using (var path = new GraphicsPath())
        using (var brush = new SolidBrush(colour))
        {
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d - 1, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d - 1, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(brush, path);
        }
    }
}

// A rounded button. Still a Button underneath, so Tab, Enter and screen readers work.
class Pill : Button
{
    readonly Color fill;
    public Pill(string text, Color fill)
    {
        this.fill = fill;
        Text = text;
        Font = Theme.Font(9.5f, true);
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var back = Parent.BackColor;
        e.Graphics.Clear(back);
        var colour = fill.A == 0 ? back : fill;
        if (ClientRectangle.Contains(PointToClient(MousePosition))) colour = ControlPaint.Light(colour, 0.15f);
        if (Focused && ShowFocusCues)
        {
            Theme.Fill(e.Graphics, Theme.Text, ClientRectangle, Height / 2);
            Theme.Fill(e.Graphics, colour, Rectangle.Inflate(ClientRectangle, -2, -2), Height / 2 - 2);
        }
        else Theme.Fill(e.Graphics, colour, ClientRectangle, Height / 2);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

class Card : Panel
{
    public string Title, Detail;
    public Card() { DoubleBuffered = true; AllowDrop = true; BackColor = Theme.Card; }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Back);
        Theme.Fill(g, Theme.Card, ClientRectangle, Theme.Px(12));
        using (var bold = Theme.Font(11, true))
        using (var small = Theme.Font(9, false))
        {
            int x = Theme.Px(96), width = Width - x - Theme.Px(64);
            TextRenderer.DrawText(g, Title, bold, new Point(x, Theme.Px(12)), Theme.Text, Theme.Card);
            TextRenderer.DrawText(g, Detail, small, new Rectangle(x, Theme.Px(34), width, Theme.Px(20)), Theme.Soft, Theme.Card, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

class Main_ : Form
{
    readonly Dictionary<string, List<string>> files = new Dictionary<string, List<string>>();
    readonly HashSet<string> fresh = new HashSet<string>(); // added by hand since the last open
    readonly Dictionary<string, Card> cards = new Dictionary<string, Card>();
    readonly Label name, ready;
    readonly ToolTip tips = new ToolTip();
    readonly string work = Path.Combine(Path.GetTempPath(), "aio-" + Guid.NewGuid().ToString("N"));
    readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>(); // by file and its time
    string current;

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    static Rectangle Box(int x, int y, int width, int height)
    {
        return new Rectangle(Theme.Px(x), Theme.Px(y), Theme.Px(width), Theme.Px(height));
    }

    public Main_(string open)
    {
        Directory.CreateDirectory(work);
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
        Text = "AIO";
        Icon = Icon.ExtractAssociatedIcon(typeof(Main_).Assembly.Location);
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = Box(0, 0, 400, 512).Size;

        name = new Label { Bounds = Box(16, 16, 248, 28), Font = Theme.Font(12, true), AutoEllipsis = true, UseMnemonic = false };
        ready = new Label { Bounds = Box(272, 20, 112, 24), Font = Theme.Font(9, false), ForeColor = Theme.Soft, TextAlign = ContentAlignment.TopRight };
        Controls.Add(name);
        Controls.Add(ready);

        for (int i = 0; i < 3; i++)
        {
            string s = Pack.Slots[i];
            var card = new Card { Title = char.ToUpper(s[0]) + s.Substring(1), Bounds = Box(16, 56 + i * 120, 368, 112), TabIndex = i };
            TakeDrops(card, s);
            Controls.Add(card);
            cards[s] = card;
            files[s] = new List<string>();
        }

        var save = new Pill("Save .aio", Theme.Blue) { Bounds = Box(16, 424, 368, 44), TabIndex = 3 };
        save.Click += (o, e) => Save();
        var openButton = new Pill("Open another .aio", Color.Transparent) { Bounds = Box(104, 472, 192, 32), ForeColor = Theme.Soft, TabIndex = 4 };
        openButton.Click += (o, e) =>
        {
            using (var d = new OpenFileDialog { Filter = "AIO files|*.aio" })
                if (d.ShowDialog(this) == DialogResult.OK) Open(d.FileName);
        };
        Controls.Add(save);
        Controls.Add(openButton);

        Redraw();
        if (open != null) Shown += (o, e) => Open(open);
        FormClosed += (o, e) => Remove(work);
        RemoveOld();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int on = 1;
        DwmSetWindowAttribute(Handle, 20, ref on, 4); // dark title bar; ignored on old Windows
    }

    void TakeDrops(Control control, string slot)
    {
        control.AllowDrop = true;
        control.DragEnter += (o, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        control.DragDrop += (o, e) => Add(slot, (string[])e.Data.GetData(DataFormats.FileDrop));
    }

    // Browsers read an attached file only when the form is sent, so dragged files must outlive this window.
    static readonly string Kept = Path.Combine(Path.GetTempPath(), "aio-files");

    static string KeptFor(string aioPath)
    {
        string key = Path.GetFullPath(aioPath).ToLowerInvariant() + File.GetLastWriteTimeUtc(aioPath).Ticks;
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            string dir = Path.Combine(Kept, BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key))).Replace("-", "").Substring(0, 16));
            Directory.CreateDirectory(dir);
            Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow);
            return dir;
        }
    }

    static void RemoveOld()
    {
        if (!Directory.Exists(Kept)) return;
        foreach (string dir in Directory.GetDirectories(Kept))
            if (Directory.GetLastWriteTimeUtc(dir) < DateTime.UtcNow.AddDays(-7)) Remove(dir);
    }

    static void Remove(string dir)
    {
        try { Directory.Delete(dir, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Try(Action action)
    {
        Cursor = Cursors.WaitCursor;
        try { action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "AIO", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { Cursor = Cursors.Default; }
    }

    void Open(string path)
    {
        Try(() =>
        {
            var loaded = Pack.Load(path, KeptFor(path));
            foreach (string slot in Pack.Slots) files[slot] = loaded.ContainsKey(slot) ? loaded[slot] : new List<string>();
            fresh.Clear();
            current = path;
            Redraw();
        });
    }

    void Add(string slot, string[] dropped)
    {
        Try(() =>
        {
            if (dropped.Length == 1 && dropped[0].EndsWith(".aio", StringComparison.OrdinalIgnoreCase)) { Open(dropped[0]); return; }
            // check them all first: one wrong file must not leave a half-changed box
            foreach (string f in dropped)
                if (!Pack.Fits(slot, f)) throw new Exception(Path.GetFileName(f) + " does not go in " + slot + ".");
            foreach (string f in dropped)
            {
                if (files.Values.Any(list => list.Contains(f))) continue; // a button dragged back onto a card
                if (slot == "portfolio" && !f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var loose = Pack.LooseAssets(f);
                    if (loose.Count > 0) MessageBox.Show(this, "This page uses files next to it, which will not be packed:\n" + string.Join("\n", loose.Take(5)) + "\n\nUse a page with everything inside it.", "AIO");
                }
                // A new file replaces everything that came from the saved .aio (its other format would
                // be out of date), and the same type added earlier. A photo box holds one picture.
                files[slot].RemoveAll(old => slot == "photo" || !fresh.Contains(old)
                    || string.Equals(Path.GetExtension(old), Path.GetExtension(f), StringComparison.OrdinalIgnoreCase));
                files[slot].Add(f);
                fresh.Add(f);
            }
            Redraw();
        });
    }

    void Pick(string slot)
    {
        string types = slot == "photo" ? "*.jpg;*.jpeg;*.png;*.bmp;*.gif" : slot == "resume" ? "*.pdf;*.docx" : "*.html;*.htm;*.pdf";
        using (var d = new OpenFileDialog { Title = "Add " + slot, Filter = slot + " files|" + types, Multiselect = true })
            if (d.ShowDialog(this) == DialogResult.OK) Add(slot, d.FileNames);
    }

    void Save()
    {
        Try(() =>
        {
            var done = Pack.Complete(files, Directory.CreateDirectory(Path.Combine(work, Guid.NewGuid().ToString("N"))).FullName);
            using (var d = new SaveFileDialog { Filter = "AIO files|*.aio", FileName = current == null ? "myfiles.aio" : Path.GetFileName(current) })
            {
                if (current != null) d.InitialDirectory = Path.GetDirectoryName(current);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Pack.Save(d.FileName, done);
                Open(d.FileName);
            }
        });
    }

    string Missing(string slot)
    {
        if (files[slot].Count == 0) return "Drop a file here, or press +";
        if (slot != "resume") return null;
        if (!files[slot].Any(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))) return "Also add the PDF";
        if (!files[slot].Any(f => f.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))) return "Also add the DOCX";
        return null;
    }

    void Redraw()
    {
        name.Text = current == null ? "New .aio" : Path.GetFileName(current);
        ready.Text = Pack.Slots.Count(s => Missing(s) == null) + " of 3 ready";
        foreach (string slot in Pack.Slots)
        {
            var card = cards[slot];
            foreach (Control old in card.Controls.Cast<Control>().ToList()) old.Dispose();
            card.Detail = Missing(slot) ?? Path.GetFileNameWithoutExtension(files[slot][0]);
            card.AccessibleName = card.Title + ": " + card.Detail;
            AddThumb(card, slot);
            int x = 96;
            foreach (string f in files[slot])
            {
                string path = f;
                var chip = new Pill(Path.GetExtension(path).TrimStart('.').ToUpperInvariant(), Theme.Chip) { Bounds = Box(x, 64, 72, 32), AccessibleName = slot + " " + Path.GetFileName(path) };
                x += 80;
                tips.SetToolTip(chip, Path.GetFileName(path) + " - drag me to a site, or press Enter to copy");
                chip.MouseDown += (o, e) => { if (e.Button == MouseButtons.Left) chip.DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy); };
                // keyboard: paste the file into a folder, or its path into a site's Browse window
                chip.Click += (o, e) =>
                {
                    var data = new DataObject(DataFormats.FileDrop, new[] { path });
                    data.SetText(path);
                    Clipboard.SetDataObject(data, true);
                };
                TakeDrops(chip, slot);
                card.Controls.Add(chip);
            }
            string target = slot;
            var add = new Pill("+", Theme.Chip) { Bounds = Box(320, 14, 36, 36), Font = Theme.Font(14, false), AccessibleName = "Add " + slot + " file" };
            add.Click += (o, e) => Pick(target);
            TakeDrops(add, slot);
            card.Controls.Add(add);
            card.Invalidate();
        }
    }

    void AddThumb(Card card, string slot)
    {
        string source = Preview.Source(slot, files[slot]);
        var thumb = new Thumb(files[slot].Count == 0 ? "" : source == null ? "DOCX" : "...") { Bounds = Box(12, 12, 72, 88), AccessibleName = "Show " + slot + " full size" };
        TakeDrops(thumb, slot);
        card.Controls.Add(thumb);
        if (source == null) { thumb.Enabled = false; return; }
        thumb.Cursor = Cursors.Hand;
        tips.SetToolTip(thumb, "Click to see it full size");
        thumb.Click += (o, e) => Try(() =>
        {
            var pages = System.Threading.Tasks.Task.Run(() => Preview.Pages(source, 1400, 20, work)).Result;
            using (var viewer = new Viewer(Path.GetFileName(source), pages)) viewer.ShowDialog(this);
        });
        string key = source + File.GetLastWriteTimeUtc(source).Ticks;
        Bitmap made;
        if (thumbs.TryGetValue(key, out made)) { thumb.Show(made, ""); return; }
        // off the window thread: a page from HTML takes a second or two
        System.Threading.Tasks.Task.Run(() => Preview.Pages(source, 240, 1, work)).ContinueWith(task =>
        {
            var failed = task.Exception; // reading it marks the error as handled
            if (thumb.IsDisposed) return;
            if (failed != null || task.Result.Count == 0) thumb.Show(null, "No preview");
            else thumb.Show(thumbs[key] = task.Result[0], "");
        }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
    }

    // Aio.exe --preview in.pdf out.png                     first page as a picture (used by the test)
    // Aio.exe [file.aio]                                   opens the window
    // Aio.exe --pack out.aio photo=a.png resume=b.pdf ...  packs without a window (used by the test)
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--pack")
        {
            string temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "aio-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var input = args.Skip(2).Select(a => a.Split(new[] { '=' }, 2)).GroupBy(p => p[0])
                    .ToDictionary(g => g.Key, g => g.Select(p => Path.GetFullPath(p[1])).ToList());
                Pack.Save(Path.GetFullPath(args[1]), Pack.Complete(input, temp));
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
            finally { Remove(temp); }
        }
        if (args.Length == 3 && args[0] == "--preview")
        {
            try { Preview.Pages(Path.GetFullPath(args[1]), 240, 1, Path.GetTempPath())[0].Save(args[2]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new Main_(args.Length > 0 ? args[0] : null));
        return 0;
    }
}
