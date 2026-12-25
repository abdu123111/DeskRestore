using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace DeskRestore
{
    // The preview uses geometry and application icons. No window contents
    // or personal wallpaper are requested from the desktop.
    internal sealed class DesktopPreview : FrameworkElement
    {
        readonly Layout layout;
        readonly HashSet<WindowInfo> skipped;
        readonly bool compact, light;
        readonly List<KeyValuePair<Rect, WindowInfo>> targets = new List<KeyValuePair<Rect, WindowInfo>>();
        internal Action<WindowInfo> Pick;
        internal WindowInfo Highlight;
        static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        internal DesktopPreview(Layout current, HashSet<WindowInfo> excluded, bool isLight, bool miniature = false)
        {
            layout = current; skipped = excluded; compact = miniature; light = isLight;
            FlowDirection = FlowDirection.LeftToRight; UseLayoutRounding = false; SnapsToDevicePixels = false;
            ClipToBounds = true;
            IsHitTestVisible = !compact;
            if (!compact)
            {
                MouseMove += delegate(object s, MouseEventArgs e)
                {
                    var target = Find(e.GetPosition(this));
                    Cursor = target == null ? Cursors.Arrow : Cursors.Hand;
                    if (Highlight != target) { Highlight = target; InvalidateVisual(); }
                };
                MouseLeave += delegate { Highlight = null; InvalidateVisual(); };
                MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    var target = Find(e.GetPosition(this));
                    if (target != null && Pick != null) Pick(target);
                };
            }
        }
        WindowInfo Find(Point p)
        {
            for (int n = targets.Count-1; n >= 0; --n)
                if (targets[n].Key.Contains(p)) return targets[n].Value;
            return null;
        }

        static readonly Lazy<ImageBrush> DesktopBackdrop = new Lazy<ImageBrush>(delegate
        {
            // Only the built-in Windows image. A flat background works on
            // machines where the default wallpaper package is unavailable.
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper\Windows\img19.jpg");
                var bmp = new BitmapImage();
                using (var stream = File.OpenRead(path))
                {
                    bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = stream; bmp.DecodePixelWidth = 850; bmp.EndInit(); bmp.Freeze();
                }
                var result = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                result.Freeze(); return result;
            }
            catch (Exception) { return null; }
        });
        static readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
        static Brush ColorBrush(string value)
        {
            Brush b;
            if (brushes.TryGetValue(value,out b)) return b;
            b = (Brush)new BrushConverter().ConvertFromString(value);
            b.Freeze(); brushes[value] = b;
            return b;
        }
        Brush Tone(string dark, string white) { return ColorBrush(light ? white : dark); }

        void DrawIcon(DrawingContext ctx, WindowInfo win, Point center, double side)
        {
            var img = AppIcons.Get(win);
            var rect = new Rect(Math.Round(center.X - side / 2), Math.Round(center.Y - side / 2), side, side);
            if (img != null) { ctx.DrawImage(img, rect); return; }
            var first = string.IsNullOrWhiteSpace(win.AppName) ? "?" : StringInfo.GetNextTextElement(win.AppName).ToUpperInvariant();
            ctx.DrawRoundedRectangle(Tone("#4C5058","#D3D9E2"),null,rect,side/6,side/6);
            var letter = new FormattedText(first,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                Face, Math.Max(7, side*.56),light ? Brushes.Black : Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            ctx.DrawText(letter,new Point(center.X-letter.Width/2,center.Y-letter.Height/2));
        }
        protected override void OnRender(DrawingContext ctx)
        {
            targets.Clear();
            if (layout == null || layout.Displays.Count == 0 || ActualWidth < 12 || ActualHeight < 12) return;
            double width = ActualWidth, height = ActualHeight;
            var all = layout.Displays;
            int left = all.Min(d => d.X), top = all.Min(d => d.Y);
            double extentX = all.Max(d => d.X + d.Width) - left;
            double extentY = all.Max(d => d.Y + d.Height) - top;
            double scale = Math.Min((width - (compact ? 2 : 12)) / extentX, (height - (compact ? 2 : 10)) / extentY);
            double ox = (width - extentX * scale) / 2, oy = (height - extentY * scale) / 2;
            foreach (var display in all)
            {
                double edge = compact ? 0 : 3;
                var rect = new Rect(Math.Round(ox + (display.X-left)*scale + edge), Math.Round(oy+(display.Y-top)*scale + edge),
                    Math.Max(1, Math.Round(display.Width*scale-edge*2)), Math.Max(1, Math.Round(display.Height*scale-edge*2)));
                var items = layout.Windows.Where(w => w.Device == display.Device && (skipped == null || !skipped.Contains(w))).ToList();
                if (compact)
                {
                    ctx.DrawRoundedRectangle(Tone("#1F2022","#E5E7EB"), new Pen(Tone("#A2A3A5","#72757C"), 1), rect, 2,2);
                }
                else
                {
                    ctx.DrawRoundedRectangle(ColorBrush("#34000000"), null, new Rect(rect.X-3,rect.Y-2,rect.Width+6,rect.Height+7),7,7);
                    Brush wallpaper = DesktopBackdrop.Value ?? ColorBrush("#284370");
                    ctx.DrawRoundedRectangle(wallpaper, new Pen(ColorBrush("#101010"),4),rect,4,4);
                }
                double gap = compact ? 1 : 5;
                double bar = compact ? 0 : Math.Min(22, Math.Floor(rect.Height*.13));
                var area = new Rect(rect.X+gap,rect.Y+gap,Math.Max(1,rect.Width-2*gap),Math.Max(1,rect.Height-2*gap-bar));
                ctx.PushClip(new RectangleGeometry(area));
                foreach (var win in items.AsEnumerable().Reverse().OrderBy(w=>w==Highlight ? 1:0))
                {
                    bool focus = win == Highlight;
                    if (win.State == "Minimized" && !focus) continue;
                    double sx = area.Width / display.Width, sy = area.Height / display.Height;
                    double x = (win.X-display.X)*sx, y = (win.Y-display.Y)*sy;
                    double w = win.Width*sx, h = win.Height*sy;
                    if (win.State == "Maximized") { x=0; y=0; w=area.Width; h=area.Height; }
                    double margin = compact ? .8 : 2;
                    var tile = new Rect(area.X+Math.Round(x)+margin, area.Y+Math.Round(y)+margin,
                        Math.Max(1,Math.Round(w)-2*margin), Math.Max(1,Math.Round(h)-2*margin));
                    if (compact)
                    {
                        ctx.DrawRoundedRectangle(Tone("#A7B2C3","#768399"),new Pen(Tone("#232323","#FFFFFF"),.6),tile,1,1);
                        continue;
                    }
                    var line = focus ? Tone("#60CDFF","#0067C0") : Tone("#80777C83","#7AF8F8F8");
                    var bg = Tone("#D821252C","#E8FBFCFE");
                    ctx.DrawRoundedRectangle(bg, new Pen(line,focus ? 2.2 : .8),tile,4,4);
                    if (tile.Width > 46 && tile.Height > 38)
                    {
                        var topbar = new Rect(tile.X+.8,tile.Y+.8,tile.Width-1.6,11);
                        ctx.DrawRoundedRectangle(Tone("#603C434A","#98747D90"),null,topbar,2,2);
                        var ink = new Pen(Tone("#B8C1CB","#E6ECF3"),.78);
                        double right=tile.Right-7, cy=tile.Top+6.5;
                        ctx.DrawLine(ink,new Point(right-1.5,cy-1.5),new Point(right+1.5,cy+1.5));
                        ctx.DrawLine(ink,new Point(right-1.5,cy+1.5),new Point(right+1.5,cy-1.5));
                        ctx.DrawRectangle(null,ink,new Rect(right-12,cy-1.5,3,3));
                        ctx.DrawLine(ink,new Point(right-23,cy),new Point(right-19,cy));
                    }
                    if (Math.Min(tile.Width,tile.Height)>19)
                    {
                        var center = new Point(tile.X+tile.Width/2,tile.Y+tile.Height/2+(tile.Height>38 ? 5 : 0));
                        DrawIcon(ctx,win,center,Math.Min(tile.Width,tile.Height)>65 ? 32 : 16);
                    }
                    targets.Add(new KeyValuePair<Rect,WindowInfo>(Rect.Intersect(tile,area),win));
                }
                ctx.Pop();
                if (compact || bar < 7) continue;
                var strip = new Rect(rect.Left, rect.Bottom-bar,rect.Width,bar);
                ctx.DrawRoundedRectangle(Tone("#F1282B31","#F0E4EAF1"),null,strip,2,2);
                double step = Math.Min(24,bar*1.12);
                int gutter = 0;
                if (all.Count > 1 && rect.Width > 68 && bar > 12)
                {
                    gutter = 20;
                    string number = (all.IndexOf(display)+1).ToString(CultureInfo.InvariantCulture);
                    var text = new FormattedText(number, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        Face, 11, light ? Brushes.Black : Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    ctx.DrawText(text, new Point(strip.X+6,strip.Y+(bar-text.Height)/2));
                }
                int visible = Math.Min(items.Count, (int)Math.Floor((rect.Width-2*gutter)/step));
                for (int n = 0; n < visible; ++n)
                {
                    double cx = rect.X+rect.Width/2 + (n-(visible-1)*.5)*step;
                    var item = items[n];
                    var areaIcon = new Rect(cx-step/2,strip.Y,step,bar);
                    if (item==Highlight) ctx.DrawRoundedRectangle(Tone("#40FFFFFF","#29000000"),null,areaIcon,3,3);
                    DrawIcon(ctx,item,new Point(cx,strip.Y+bar/2-1),Math.Min(15,bar-5));
                    ctx.DrawRoundedRectangle(item==Highlight ? Tone("#60CDFF","#0067C0") : Tone("#ABAEB4","#666B71"),null,
                        new Rect(cx-2.5,strip.Bottom-2.25,5,1.5),1,1);
                    targets.Add(new KeyValuePair<Rect,WindowInfo>(areaIcon,item));
                }
            }
        }
    }
}
