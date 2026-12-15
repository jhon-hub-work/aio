// The window: a list of named files, "Add file", Save and Open. C# 5, see build.ps1.
// Words on screen follow Simplified Technical English (ASD-STE100): short, one meaning, active.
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
    public static readonly Color Back = Color.FromArgb(28, 28, 30), Chip = Color.FromArgb(58, 58, 60), Line = Color.FromArgb(58, 58, 60),
        Text = Color.FromArgb(245, 245, 247), Soft = Color.FromArgb(174, 174, 178), Blue = Color.FromArgb(0, 113, 227),
        Link = Color.FromArgb(77, 163, 255), Warn = Color.FromArgb(255, 190, 80);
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
class Flat : Button
{
    readonly Color fill;
    public bool Grip; // six dots: "you can drag me"
    public Flat(string text, Color fill)
    {
        this.fill = fill;
        Text = text;
        Font = Theme.Font(9.5f, true);
        ForeColor = Theme.Text;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        UseMnemonic = false;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var back = Parent.BackColor;
        g.Clear(back);
        var colour = fill.A == 0 ? back : fill;
        if (ClientRectangle.Contains(PointToClient(MousePosition))) colour = ControlPaint.Light(colour, 0.15f);
        int radius = Theme.Px(6);
        if (Focused && ShowFocusCues)
        {
            Theme.Fill(g, Theme.Text, ClientRectangle, radius);
            Theme.Fill(g, colour, Rectangle.Inflate(ClientRectangle, -2, -2), radius - 2);
        }
        else Theme.Fill(g, colour, ClientRectangle, radius);
        var area = ClientRectangle;
        if (Grip)
        {
            using (var dot = new SolidBrush(Theme.Soft))
                for (int i = 0; i < 6; i++)
                    g.FillEllipse(dot, Theme.Px(8) + i % 2 * Theme.Px(5), Height / 2 - Theme.Px(6) + i / 2 * Theme.Px(5), Theme.Px(3), Theme.Px(3));
            area = new Rectangle(Theme.Px(16), 0, Width - Theme.Px(16), Height);
        }
        TextRenderer.DrawText(g, Text, Font, area, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

class Row : Panel
{
    public Row() { DoubleBuffered = true; BackColor = Theme.Back; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

class Main_ : Form
{
    List<Item> items = Pack.Starters.Select(s => new Item(s)).ToList();
    readonly HashSet<string> fresh = new HashSet<string>(); // added by hand since the last open
    readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>(); // by file and its time
    readonly Panel list;
    readonly Label fileName;
    readonly ToolTip tips = new ToolTip();
    readonly string work = Path.Combine(Path.GetTempPath(), "aio-" + Guid.NewGuid().ToString("N"));
    string current;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string app, string ids);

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
        Font = Theme.Font(9, false);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = Box(0, 0, 416, 560).Size;

        Controls.Add(new Label { Bounds = Box(24, 16, 150, 32), Text = "My files", Font = Theme.Font(13, true) });
        fileName = new Label { Bounds = Box(176, 24, 216, 24), ForeColor = Theme.Soft, TextAlign = ContentAlignment.TopRight, AutoEllipsis = true, UseMnemonic = false };
        Controls.Add(fileName);

        list = new Panel { Bounds = Box(24, 56, 384, 392), AutoScroll = true, TabIndex = 0 };
        list.HandleCreated += (o, e) => SetWindowTheme(list.Handle, "DarkMode_Explorer", null);
        TakeDrops(list, null);
        Controls.Add(list);

        var add = new Flat("+ Add file", Color.Transparent) { Bounds = Box(16, 456, 104, 32), ForeColor = Theme.Link, TabIndex = 1 };
        add.Click += (o, e) => Pick(null);
        TakeDrops(add, null);
        var save = new Flat("Save", Theme.Blue) { Bounds = Box(24, 504, 264, 40), TabIndex = 2 };
        save.Click += (o, e) => Save();
        var openButton = new Flat("Open", Theme.Chip) { Bounds = Box(296, 504, 96, 40), TabIndex = 3 };
        openButton.Click += (o, e) =>
        {
            using (var d = new OpenFileDialog { Filter = "AIO files|*.aio" })
                if (d.ShowDialog(this) == DialogResult.OK) Open(d.FileName);
        };
        Controls.Add(add);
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

    // item = null: the files become new items.
    void TakeDrops(Control control, Item item)
    {
        control.AllowDrop = true;
        control.DragEnter += (o, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        control.DragDrop += (o, e) => Add(item, (string[])e.Data.GetData(DataFormats.FileDrop));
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

    public static void Remove(string dir)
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
            items = Pack.Load(path, KeptFor(path));
            fresh.Clear();
            current = path;
            Redraw();
        });
    }

    void Add(Item item, string[] dropped)
    {
        Try(() =>
        {
            if (dropped.Length == 1 && dropped[0].EndsWith(".aio", StringComparison.OrdinalIgnoreCase)) { Open(dropped[0]); return; }
            var mine = items.SelectMany(i => i.files).ToList();
            var added = dropped.Where(f => !mine.Contains(f)).ToList(); // a button dragged back onto the window
            // check them all first: one wrong file must not leave a half-changed list
            foreach (string f in added)
                if (!Pack.Fits(f)) throw new Exception("AIO cannot use this file: " + Path.GetFileName(f));
            if (item != null && added.GroupBy(Pack.Ext).Any(g => g.Count() > 1))
                throw new Exception("\"" + item.name + "\" can hold one file of each type.\nPress \"+ Add file\" for the other file.");
            if (item != null) foreach (string f in added) Put(item, f);
            else
                // files with the same name (cv.pdf, cv.docx) are one item
                foreach (var group in added.GroupBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase))
                {
                    var made = new Item(Pack.FreeName(items, group.Key));
                    items.Add(made);
                    foreach (string f in group) Put(made, f);
                }
            foreach (string f in added.Where(x => Pack.Ext(x) == ".html"))
            {
                var loose = Pack.LooseAssets(f);
                if (loose.Count > 0) MessageBox.Show(this, "This web page uses other files. AIO does not pack them:\n" + string.Join("\n", loose.Take(5)) + "\n\nUse a page that contains all its parts.", "AIO");
            }
            Redraw();
        });
    }

    void Put(Item item, string file)
    {
        // A new file replaces everything that came from the saved .aio (its other format would be old),
        // the same type added earlier, and, for a picture, any other picture.
        item.files.RemoveAll(old => !fresh.Contains(old) || Pack.Ext(old) == Pack.Ext(file) || (Pack.IsImage(file) && Pack.IsImage(old)));
        item.files.Add(file);
        fresh.Add(file);
    }

    void Pick(Item item)
    {
        using (var d = new OpenFileDialog { Title = item == null ? "Add file" : "Add a file to " + item.name, Filter = "All files|*.*", Multiselect = true })
            if (d.ShowDialog(this) == DialogResult.OK) Add(item, d.FileNames);
    }

    void Rename(Item item)
    {
        using (var box = new Form { Text = "Rename", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, ClientSize = Box(0, 0, 320, 128).Size, MaximizeBox = false, MinimizeBox = false })
        {
            var hint = new Label { Bounds = Box(16, 16, 288, 24), Text = "Name of this file (the upload box uses it):" };
            var text = new TextBox { Bounds = Box(16, 44, 288, 24), Text = item.name, MaxLength = 40 };
            var ok = new Button { Bounds = Box(136, 84, 80, 28), Text = "OK", DialogResult = DialogResult.OK };
            var cancel = new Button { Bounds = Box(224, 84, 80, 28), Text = "Cancel", DialogResult = DialogResult.Cancel };
            box.Controls.AddRange(new Control[] { hint, text, ok, cancel });
            box.AcceptButton = ok;
            box.CancelButton = cancel;
            if (box.ShowDialog(this) != DialogResult.OK || Pack.CleanName(text.Text).Length == 0) return;
            item.name = Pack.FreeName(items.Where(i => i != item), text.Text);
            Redraw();
        }
    }

    void Delete(Item item)
    {
        if (item.files.Count > 0 && MessageBox.Show(this, "Remove \"" + item.name + "\"?\nYour original files stay on the computer.", "AIO", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        items.Remove(item);
        Redraw();
    }

    void Save()
    {
        Try(() =>
        {
            var done = Pack.Complete(items, Directory.CreateDirectory(Path.Combine(work, Guid.NewGuid().ToString("N"))).FullName);
            using (var d = new SaveFileDialog { Filter = "AIO files|*.aio", FileName = current == null ? "myfiles.aio" : Path.GetFileName(current) })
            {
                if (current != null) d.InitialDirectory = Path.GetDirectoryName(current);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Pack.Save(d.FileName, done);
                Open(d.FileName);
            }
        });
    }

    void Redraw()
    {
        fileName.Text = current == null ? "Not saved" : Path.GetFileName(current);
        int scrolled = -list.AutoScrollPosition.Y;
        list.SuspendLayout();
        foreach (Control old in list.Controls.Cast<Control>().ToList()) old.Dispose();
        list.AutoScrollPosition = new Point(0, 0);
        int y = 0, tab = 0;
        foreach (var item in items)
        {
            var row = MakeRow(item);
            row.Location = new Point(0, y);
            row.TabIndex = tab++;
            list.Controls.Add(row);
            y += row.Height;
        }
        list.ResumeLayout();
        list.AutoScrollPosition = new Point(0, scrolled);
    }

    Row MakeRow(Item item)
    {
        // many formats wrap to a second line: four chips fit in one
        int lines = Math.Max(1, (item.files.Count + 3) / 4);
        bool warn = item.files.Any(f => Pack.Ext(f) == ".docx") && !item.files.Any(f => Pack.Ext(f) == ".pdf");
        int height = 56 + lines * 36 + (warn ? 24 : 0);
        var row = new Row { Size = Box(0, 0, 362, height).Size, AccessibleName = item.name };
        TakeDrops(row, item);
        AddThumb(row, item);

        var title = new Label { Bounds = Box(64, 14, 248, 24), Text = item.name, Font = Theme.Font(11, true), AutoEllipsis = true, UseMnemonic = false };
        title.DoubleClick += (o, e) => Rename(item);
        TakeDrops(title, item);
        row.Controls.Add(title);

        var more = new Flat("•••", Color.Transparent) { Bounds = Box(322, 10, 36, 28), ForeColor = Theme.Soft, AccessibleName = "More actions for " + item.name };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Add a file here", null, (o, e) => Pick(item));
        menu.Items.Add("Rename", null, (o, e) => Rename(item));
        menu.Items.Add("Remove", null, (o, e) => Delete(item));
        more.Click += (o, e) => menu.Show(more, new Point(0, more.Height));
        more.Disposed += (o, e) => menu.Dispose();
        row.Controls.Add(more);

        int n = 0;
        foreach (string f in item.files)
        {
            string path = f;
            var chip = new Flat(Pack.Ext(path).TrimStart('.').ToUpperInvariant(), Theme.Chip) { Grip = true, Bounds = Box(64 + n % 4 * 74, 46 + n / 4 * 36, 68, 28), AccessibleName = item.name + ", " + Path.GetFileName(path) };
            n++;
            tips.SetToolTip(chip, Path.GetFileName(path) + "\nDrag this to a website. Or press it to copy the file.");
            chip.MouseDown += (o, e) => { if (e.Button == MouseButtons.Left) chip.DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy); };
            // keyboard: paste the file into a folder, or its path into a site's Browse window
            chip.Click += (o, e) =>
            {
                var data = new DataObject(DataFormats.FileDrop, new[] { path });
                data.SetText(path);
                Clipboard.SetDataObject(data, true);
            };
            TakeDrops(chip, item);
            row.Controls.Add(chip);
        }
        if (item.files.Count == 0)
        {
            var empty = new Flat("Drop a file here, or press to add", Color.Transparent) { Bounds = Box(56, 46, 232, 28), ForeColor = Theme.Soft, AccessibleName = "Add a file to " + item.name };
            empty.Font = Theme.Font(9, false);
            empty.Click += (o, e) => Pick(item);
            TakeDrops(empty, item);
            row.Controls.Add(empty);
        }
        if (warn)
        {
            var note = new Label { Bounds = Box(64, height - 30, 296, 20), Text = "Add a PDF too. Many websites do not accept DOCX.", ForeColor = Theme.Warn };
            TakeDrops(note, item);
            row.Controls.Add(note);
        }
        return row;
    }

    void AddThumb(Row row, Item item)
    {
        string source = Preview.Source(item.files);
        string word = item.files.Count == 0 ? "" : source == null ? Pack.Ext(item.files[0]).TrimStart('.').ToUpperInvariant() : "...";
        var thumb = new Thumb(word) { Bounds = Box(0, 12, 48, 64), AccessibleName = "Show " + item.name + " large" };
        TakeDrops(thumb, item);
        row.Controls.Add(thumb);
        if (source == null) { thumb.Enabled = false; return; }
        thumb.Cursor = Cursors.Hand;
        tips.SetToolTip(thumb, "Press to see it large");
        thumb.Click += (o, e) => Try(() =>
        {
            var pages = System.Threading.Tasks.Task.Run(() => Preview.Pages(source, 1400, 20, work)).Result;
            using (var viewer = new Viewer(Path.GetFileName(source), pages)) viewer.ShowDialog(this);
        });
        string key = source + File.GetLastWriteTimeUtc(source).Ticks;
        Bitmap made;
        if (thumbs.TryGetValue(key, out made)) { thumb.Show(made, ""); return; }
        // off the window thread: a page from HTML takes a second or two
        System.Threading.Tasks.Task.Run(() => Preview.Pages(source, 160, 1, work)).ContinueWith(task =>
        {
            var failed = task.Exception; // reading it marks the error as handled
            if (thumb.IsDisposed) return;
            if (failed != null || task.Result.Count == 0) thumb.Show(null, "?");
            else thumb.Show(thumbs[key] = task.Result[0], "");
        }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
    }
}
