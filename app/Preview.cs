// Pictures of the files: card thumbnails and the full-size viewer. C# 5, see build.ps1.
// PDF pages are drawn by the renderer built into Windows 10/11.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage.Streams;

static class Preview
{
    // The file that shows what a card holds. Resume and portfolio show the PDF; a DOCX alone has no picture.
    public static string Source(string slot, List<string> files)
    {
        if (slot == "photo") return files.FirstOrDefault();
        return files.FirstOrDefault(f => Is(f, ".pdf")) ?? files.FirstOrDefault(f => Is(f, ".html") || Is(f, ".htm"));
    }

    static bool Is(string path, string extension) { return path.EndsWith(extension, StringComparison.OrdinalIgnoreCase); }

    static void Wait(IAsyncInfo work)
    {
        while (work.Status == AsyncStatus.Started) System.Threading.Thread.Sleep(5);
        if (work.Status != AsyncStatus.Completed) throw work.ErrorCode ?? new Exception("Could not read the PDF.");
    }

    // Up to `most` pages, each `width` pixels wide at most. Works on bytes so no file stays locked.
    public static List<Bitmap> Pages(string path, int width, int most, string work)
    {
        if (Is(path, ".html") || Is(path, ".htm"))
        {
            string dir = Directory.CreateDirectory(Path.Combine(work, Guid.NewGuid().ToString("N"))).FullName;
            path = Pack.Print(path, Path.Combine(dir, "page.pdf"), dir);
        }
        byte[] bytes = File.ReadAllBytes(path);
        var pages = new List<Bitmap>();
        if (!Is(path, ".pdf"))
        {
            using (var image = Image.FromStream(new MemoryStream(bytes)))
            {
                Pack.Upright(image);
                int w = Math.Min(width, image.Width);
                pages.Add(new Bitmap(image, w, Math.Max(1, image.Height * w / image.Width)));
            }
            return pages;
        }
        // No helper assembly from the Windows SDK needed: copy the bytes in and out by hand.
        using (var input = new InMemoryRandomAccessStream())
        using (var writer = new DataWriter(input.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            Wait(writer.StoreAsync());
            var load = PdfDocument.LoadFromStreamAsync(input);
            Wait(load);
            var document = load.GetResults();
            for (uint i = 0; i < document.PageCount && i < most; i++)
            {
                using (var page = document.GetPage(i))
                using (var drawn = new InMemoryRandomAccessStream())
                {
                    Wait(page.RenderToStreamAsync(drawn, new PdfPageRenderOptions { DestinationWidth = (uint)width }));
                    var data = new byte[drawn.Size];
                    using (var reader = new DataReader(drawn.GetInputStreamAt(0)))
                    {
                        Wait(reader.LoadAsync((uint)data.Length));
                        reader.ReadBytes(data);
                    }
                    using (var image = Image.FromStream(new MemoryStream(data))) pages.Add(new Bitmap(image));
                }
            }
        }
        return pages;
    }
}

// The small picture on a card. A Button, so it can be reached and opened from the keyboard.
class Thumb : Button
{
    Bitmap picture;
    string word;
    public Thumb(string word)
    {
        this.word = word;
        FlatStyle = FlatStyle.Flat;
    }
    public void Show(Bitmap bitmap, string fallback)
    {
        picture = bitmap;
        word = fallback;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent.BackColor);
        Theme.Fill(g, Theme.Chip, ClientRectangle, Theme.Px(8));
        if (picture != null)
        {
            var inner = Rectangle.Inflate(ClientRectangle, -Theme.Px(4), -Theme.Px(4));
            double k = Math.Min((double)inner.Width / picture.Width, (double)inner.Height / picture.Height);
            int w = (int)(picture.Width * k), h = (int)(picture.Height * k);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(picture, inner.X + (inner.Width - w) / 2, inner.Y + (inner.Height - h) / 2, w, h);
        }
        else TextRenderer.DrawText(g, word, Font, ClientRectangle, Theme.Soft, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
}

// The whole file, page under page. Esc closes it.
class Viewer : Form
{
    readonly List<Bitmap> pages;

    public Viewer(string title, List<Bitmap> pages)
    {
        this.pages = pages;
        Text = title;
        Icon = Icon.ExtractAssociatedIcon(typeof(Viewer).Assembly.Location);
        BackColor = Theme.Back;
        KeyPreview = true;
        KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(Theme.Px(720), screen.Width * 9 / 10), screen.Height * 85 / 100);
        StartPosition = FormStartPosition.CenterScreen;
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        Controls.Add(scroll);
        int gap = Theme.Px(16), width = ClientSize.Width - 2 * gap - SystemInformation.VerticalScrollBarWidth, y = gap;
        foreach (var page in pages)
        {
            int w = Math.Min(width, page.Width), h = page.Height * w / page.Width;
            scroll.Controls.Add(new PictureBox { Image = page, SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(gap + (width - w) / 2, y, w, h), AccessibleName = title });
            y += h + gap;
        }
        Shown += (o, e) => scroll.Focus(); // arrows and the mouse wheel scroll at once
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) foreach (var page in pages) page.Dispose();
    }
}
