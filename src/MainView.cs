using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DeskRestore
{
    internal sealed class MainView : Shell
    {
        readonly LayoutStore store = new LayoutStore();
        List<Layout> layouts = new List<Layout>();
        Layout selected, latest, undo;
        readonly HashSet<WindowInfo> skipped = new HashSet<WindowInfo>();
        readonly Dictionary<WindowInfo, Border> checks = new Dictionary<WindowInfo, Border>();
        bool reopen, busy, loadError;
        DesktopPreview preview;
        Button primary, selectAll;
        TextBlock selectedCount;
        Layout Current { get { return selected ?? latest; } }
        bool Live { get { return selected == null; } }
        protected override bool CloseToTrayDefault { get { return false; } }
        protected override bool CanClose { get { return !busy; } }
        protected override bool CanGoToSettings { get { return !busy; } }
        protected override string Footer
        {
            get
            {
                return T("Layouts are kept on this PC, protected with your Windows account. They contain app paths, window titles and positions. Documents, browser tabs and screenshots are not saved.",
                    "تُحفظ الترتيبات على جهازك بحماية حساب ويندوز. كل ترتيب يحتوي على مسارات البرامج وعناوين النوافذ ومواقعها. ما نحفظ ملفات أو تبويبات أو صور للشاشة.");
            }
        }
        protected override void SizeWindow()
        {
            Win.Width = 1016; Win.Height = 700; Win.MinWidth = 820; Win.MinHeight = 554;
        }
        protected override void InitializeData()
        {
            try { layouts = store.Load(); } catch (Exception) { loadError = true; }
            if (layouts.Count > 0 && !Flag("ShowCurrent", false)) selected = layouts[0];
            else Capture();
        }
        protected override void Commands(KeyEventArgs e)
        {
            if (busy) return;
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            { filter.Focus(); filter.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Escape && filter.IsKeyboardFocused && filter.Text.Length > 0)
            { filter.Clear(); e.Handled = true; }
            else if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control)
            { CaptureNew(); e.Handled = true; }
            else if (Live && e.Key == Key.F5) { CaptureNew(); e.Handled = true; }
            else if (Live && e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && primary.IsEnabled)
            { NameDialog(false); e.Handled = true; }
            else if (!Live && e.Key == Key.F2) { NameDialog(true); e.Handled = true; }
        }
        protected override void TrayItems(Forms.ContextMenuStrip menu)
        {
            menu.Items.Add(T("New layout", "ترتيب جديد"), null, delegate
            {
                BringBack();
                if (busy || Overlay.IsVisible) return;
                CaptureNew();
            });
        }
        protected override void ExtraSettings(StackPanel card)
        {
            var title = T("Start on current desktop", "عرض سطح المكتب الحالي عند البدء");
            card.Children.Add(Setting(title, T("Show the capture view instead of your latest saved layout.", "يعرض النوافذ المفتوحة حالياً عند فتح البرنامج."),
                Toggle(title, Flag("ShowCurrent", false), value => SaveOption("ShowCurrent", value))));
            card.Children.Add(Rule());
        }
        void Capture()
        {
            try { latest = Desktop.Capture(); }
            catch (Exception) { latest = new Layout(); }
        }
        void CaptureNew()
        {
            Capture(); Pick(null);
        }
        void Pick(Layout value)
        {
            selected = value; skipped.Clear(); reopen = false;
            ChangeView(false);
        }
        readonly Dictionary<WindowInfo, Button> entries = new Dictionary<WindowInfo, Button>();
        TextBox filter;
        Border master;

        TextBlock emptyRows;
        protected override bool SidebarSettings { get { return true; } }
        protected override void Home()
        {
            var page = Columns(218, -1);
            Put(page, Library());
            var main = Rows(73, -1.35, 48, 32, -1, 62);
            main.RowDefinitions[1].MinHeight = 132;
            main.RowDefinitions[1].MaxHeight = 450;
            Put(main, Heading());
            preview = new DesktopPreview(Current, skipped, Light);
            preview.Pick = delegate(WindowInfo w)
            {
                if (!entries.ContainsKey(w)) return;
                filter.Clear();
                var row = entries[w];
                row.UpdateLayout(); row.BringIntoView(); row.Focus();
            };
            AutomationProperties.SetName(preview,T("Desktop preview", "معاينة سطح المكتب"));
            Put(main, Space(preview, 0, 0, 0, 4), 1);
            selectedCount = Text("", 13, Quiet);
            var tableHeading = Row(Text(T("Windows", "النوافذ"), 18, Bright, true), Space(selectedCount, 10, 2));
            filter = new TextBox { FontSize = 13, Padding = new Thickness(0,0,6,0) };
            string hint = T("Filter windows", "تصفية النوافذ");
            AutomationProperties.SetName(filter, hint);
            var place = Text(hint, 13, Quiet); place.IsHitTestVisible = false;
            var field = new Grid(); Put(field,filter); Put(field,Space(place,2));
            var search = Columns(33,-1,26);
            Put(search,Icon("search",13)); Put(search,field,0,1);
            var clearFilter = Tool("close", T("Clear filter", "مسح التصفية"), delegate { filter.Clear(); filter.Focus(); },24);
            clearFilter.Visibility = Visibility.Collapsed;
            Put(search,clearFilter,0,2);
            var find = Box(search, Paper, 4, Outline); find.Width = 200; find.Height = 30;
            find.VerticalAlignment = VerticalAlignment.Center;
            filter.IsKeyboardFocusedChanged += delegate { find.BorderBrush = B(filter.IsKeyboardFocused ? Accent : Outline); };
            filter.TextChanged += delegate
            {
                place.Visibility = filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                clearFilter.Visibility = filter.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                ApplyFilter();
            };
            Put(main, Pair(tableHeading,find), 2);
            var headers = ListColumns();
            master = CheckBoxFace();
            selectAll = Click(master, T("Select all", "تحديد الكل"), delegate
            {
                var visible = Current.Windows.Where(w => entries[w].Visibility == Visibility.Visible).ToList();
                bool add = visible.Any(w=> skipped.Contains(w));
                foreach (var w in visible) if (add) skipped.Remove(w); else skipped.Add(w);
                UpdateSelection();
            },30);
            selectAll.Width=34; selectAll.HorizontalAlignment = HorizontalAlignment.Left;
            Put(headers,selectAll);
            Put(headers,Text(T("Application", "التطبيق"), 12, Secondary),0,1);
            Put(headers,Text(T("Window title", "عنوان النافذة"), 12, Secondary),0,2);
            Put(headers,Text(T("Size or state", "الحجم أو الحالة"), 12, Secondary),0,3);
            if (Current.Displays.Count > 1) Put(headers,Text(T("Display", "الشاشة"), 12, Secondary),0,4);
            var head = Box(headers,"Transparent",0,Line); head.BorderThickness=new Thickness(0,0,0,1);
            Put(main,head,3);
            var rows = Col(); checks.Clear(); entries.Clear();
            foreach (var item in Current.Windows)
            {
                var row = WindowRow(item);
                entries[item] = row; rows.Children.Add(row);
            }
            emptyRows = Space(Text(T("No matching windows", "ما فيه نوافذ مطابقة"), 14, Quiet, false, true), 8, 20, 8, 12);
            emptyRows.Visibility = Visibility.Collapsed;
            if (Current.Windows.Count == 0)
            {
                emptyRows.Visibility = Visibility.Visible;
                emptyRows.Text = Current.Displays.Count == 0 ? T("Couldn't read this desktop. Refresh to retry.", "تعذّرت قراءة سطح المكتب. اضغط تحديث للمحاولة.")
                    : T("Open a window, then refresh to capture it.", "افتح نافذة ثم اضغط تحديث لعرضها هنا.");
            }
            rows.Children.Add(emptyRows);
            var list = Scroll(rows);
            // Follow the actual viewport when Windows reserves space for a scrollbar.
            list.ScrollChanged += delegate
            {
                if (list.ViewportWidth > 0)
                    head.Padding = new Thickness(0,0,Math.Max(0,list.ActualWidth-list.ViewportWidth),0);
            };
            Put(main, list, 4);
            var bottom = Box(Actions(),"Transparent",0,Line); bottom.BorderThickness = new Thickness(0,1,0,0);
            Put(main,bottom,5);
            var panel = Box(Space(main,24,0,24),Light ? "#FBFBFB" : "#272727",0,Light ? "#DDDDDD" : "#171717");
            panel.BorderThickness = new Thickness(1,1,0,0); panel.CornerRadius = new CornerRadius(8,0,0,0);
            Put(page, panel, 0, 1); Put(Body, page);
            UpdateSelection();
        }
        void ApplyFilter()
        {
            string term = filter.Text.Trim();
            bool any = false;
            foreach (var entry in entries)
            {
                bool visible = (entry.Key.AppName+" "+entry.Key.Title).IndexOf(term, StringComparison.CurrentCultureIgnoreCase)>=0;
                entry.Value.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                any |= visible;
            }
            if (entries.Count>0) emptyRows.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            UpdateSelection();
        }
        Grid ListColumns()
        {
            return Columns(42,-1,-1.35,106, Current.Displays.Count > 1 ? 64 : 12);
        }
        Border Library()
        {
            var side = Rows(0,0,-1,0);
            var add = ActionButton(Live ? T("Current desktop","سطح المكتب الحالي") : T("New layout", "ترتيب جديد"),
                Live ? "display" : "add", CaptureNew, false, 34);
            if (Live)
            {
                add.Background=B(Shade); add.BorderBrush=B("Transparent");
                add.HorizontalContentAlignment=HorizontalAlignment.Left; add.Padding=new Thickness(10,0,2,0);
            }
            add.ToolTip = "Ctrl + N";
            Put(side, Space(add, 15, 14, 15, 26));
            Put(side, Space(Text(T("Saved layouts", "الترتيبات المحفوظة"), 13, Secondary, true),18,0,14,7),1);
            var items = Col();
            if (layouts.Count == 0)
            {
                items.Children.Add(Space(Text(T("Save the current desktop to add your first layout.",
                    "احفظ ترتيب سطح المكتب الحالي عشان تلقاه هنا."), 13, Quiet,false,true),10,4,11));
            }
            foreach (var layout in layouts)
            {
                bool active = layout == selected;
                var thumbnail = new DesktopPreview(layout, null, Light, true) { Width = 40, Height = 28, VerticalAlignment = VerticalAlignment.Center };
                var labels = Col(Text(layout.Name,14,Bright,active),Space(Text(Summary(layout),12,Quiet),0,3));
                labels.VerticalAlignment = VerticalAlignment.Center;
                var item = Columns(11,42,-1);
                if (active)
                {
                    var marker = Box(null,Accent,2); marker.Width=3;marker.Height=22;marker.HorizontalAlignment=HorizontalAlignment.Left;
                    Put(item,marker);
                }
                Put(item,thumbnail,0,1); Put(item,Space(labels,10,0,4),0,2);
                var button = Click(item,layout.Name,delegate { Pick(layout); },57,active ? Shade : "Transparent");
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.ToolTip = layout.Name;
                items.Children.Add(Space(button,0,0,0,3));
            }
            if (loadError || store.UnreadableCount > 0)
                items.Children.Add(Space(Text(T("Some layouts could not be read.", "تعذّرت قراءة بعض الترتيبات."),13,Bad,false,true),8,15,8));
            Put(side,Space(Scroll(items),7,0,7,12),2);
            SettingsButton.Content = Row(Icon("settings",16,Bright),Space(Text(T("Settings","الإعدادات"),14),11));
            SettingsButton.HorizontalContentAlignment = HorizontalAlignment.Left;
            SettingsButton.Width = double.NaN; SettingsButton.Height=36;
            SettingsButton.Padding=new Thickness(10,0,5,0);
            Put(side,Space(Pair(SettingsButton, LanguageButton()),7,4,7,10),3);
            return Box(side,Root,0);
        }
        string Summary(Layout layout)
        {
            int n = layout.Windows.Count, m = layout.Displays.Count;
            return T(n + (n == 1 ? " window" : " windows") + " · " + m + (m == 1 ? " display" : " displays"),
                "النوافذ " + n + "  ·  الشاشات " + m);
        }
        Grid Heading()
        {
            var date = Current.SavedUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm",Arabic ? new CultureInfo("ar-EG") : CultureInfo.InvariantCulture);
            var title = Text(Live ? T("Current desktop","سطح المكتب الحالي") : selected.Name, 25, Bright,true);
            title.ToolTip=title.Text;
            var labels = Col(title,Space(Text(Live ? Summary(Current) : T("Saved ","آخر حفظ ") + date,12,Quiet),0,2));
            labels.VerticalAlignment = VerticalAlignment.Center;
            var actions = Row();
            if (Live) actions.Children.Add(ActionButton(T("Refresh", "تحديث"), "refresh", CaptureNew,false,32));
            else
            {
                actions.Children.Add(Tool("edit", T("Rename layout", "تغيير الاسم"), delegate { NameDialog(true); }, 34,Bright));
                actions.Children.Add(Space(Tool("delete", T("Delete layout", "حذف الترتيب"), DeleteDialog,34,Bright),4));
            }
            return Pair(Space(labels,0,0,8),actions);
        }
        static Border CheckBoxFace()
        {
            var check = Box(null, "Transparent", 3, Quiet);
            check.Width = check.Height = 18;
            return check;
        }
        static void Mark(Border box, bool on, bool partial)
        {
            box.Background = B(on || partial ? Accent : "Transparent");
            box.BorderBrush = B(on || partial ? Accent : Quiet);
            box.Child = on || partial ? Icon(partial ? "minus" : "check", 11, Ink) : null;
        }
        Button WindowRow(WindowInfo item)
        {
            var row = ListColumns();
            var check = CheckBoxFace();
            check.HorizontalAlignment = HorizontalAlignment.Left;
            checks.Add(item,check);
            Put(row,Space(check,8));
            var src = AppIcons.Get(item);
            FrameworkElement image;
            if (src == null) image = Icon("window",19,Secondary);
            else
            {
                image = new Image { Width = 21, Height = 21, Source = src, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            }
            var app = Columns(22,-1);
            Put(app,image);
            Put(app,Space(Text(item.AppName,14,Bright),10,0,8),0,1);
            Put(row,app,0,1);
            Put(row,Space(Text(item.Title,13,Secondary),0,0,12),0,2);
            string state = item.State == "Minimized" ? T("Minimized","مصغّرة") :
                item.State == "Maximized" ? T("Maximized", "مكبّرة") : item.Width + " × " + item.Height;
            var size=Text(state,13,Secondary);
            if (item.State=="Normal") size.FlowDirection = FlowDirection.LeftToRight;
            size.HorizontalAlignment=HorizontalAlignment.Left;
            Put(row,size,0,3);
            if (Current.Displays.Count>1)
            {
                int display = 1 + Current.Displays.FindIndex(d=>d.Device==item.Device);
                Put(row,Row(Icon("display",13),Space(Text(display.ToString(),13),7)),0,4);
            }
            var button=Click(row,item.AppName+" "+item.Title,delegate
            {
                if (!skipped.Add(item)) skipped.Remove(item);
                UpdateSelection();
            },42);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.ToolTip = item.Title + (item.CanReopen ? T("\nCan reopen if missing", "\nيدعم إعادة الفتح") : "");
            button.MouseEnter += delegate { preview.Highlight=item;preview.InvalidateVisual(); };
            button.MouseLeave += delegate { preview.Highlight=null;preview.InvalidateVisual(); };
            button.GotKeyboardFocus += delegate { preview.Highlight=item;preview.InvalidateVisual(); };
            button.LostKeyboardFocus += delegate { preview.Highlight=null;preview.InvalidateVisual(); };
            return button;
        }
        void UpdateSelection()
        {
            foreach (var entry in checks)
            {
                bool on = !skipped.Contains(entry.Key);
                Mark(entry.Value,on,false);
                AutomationProperties.SetItemStatus(entries[entry.Key],on?T("Selected","محددة"):T("Unselected","غير محددة"));
            }
            preview.InvalidateVisual();
            int total = Current.Windows.Count, count = total - skipped.Count;
            var visible = entries.Where(e=>e.Value.Visibility==Visibility.Visible).ToList();
            int included = visible.Count(e=>!skipped.Contains(e.Key));
            Mark(master, visible.Count>0 && included==visible.Count, included>0 && included<visible.Count);
            selectedCount.Text = T(count+" of "+total+" selected","المحدد "+count+" من "+total);
            selectAll.IsEnabled = visible.Count > 0;
            selectAll.ToolTip = T("Select or clear visible windows","تحديد النوافذ الظاهرة أو إلغاء تحديدها");
            primary.IsEnabled = count > 0;
        }
        Grid Actions()
        {
            var actions=Row();
            if (undo != null)
            {
                var undoButton=ActionButton(T("Undo","تراجع"),"undo",delegate { Apply(true); },false,34);
                actions.Children.Add(Space(undoButton,0,0,8));
            }
            string text = Live ? T("Save layout","حفظ الترتيب") : T("Restore layout","استعادة الترتيب");
            primary = ActionButton(text,Live?"save":"restore",delegate { if (Live) NameDialog(false); else Apply(false); },true,34);
            if (Live) primary.ToolTip = "Ctrl + S";
            actions.Children.Add(primary);
            if (Live) return Pair(Text(T("Only selected windows will be saved.","بيتم حفظ النوافذ المحددة فقط."),13,Quiet),actions);
            var label = T("Reopen missing apps","إعادة فتح البرامج المقفلة");
            bool canOpen = Current.Windows.Any(w=>w.CanReopen);
            var check = CheckBoxFace(); Mark(check,reopen,false);
            var open = Click(Row(check,Space(Text(label,14,Bright),9)),label,
                delegate { reopen = !reopen; Mark(check,reopen,false); },32);
            open.Padding = new Thickness(4,0,6,0); open.IsEnabled=canOpen;
            string why=canOpen ? T("Opens supported apps without files or tabs.","يفتح البرامج المدعومة بدون ملفات أو تبويبات.") :
                T("This layout has no apps that support reopening.","ما فيه برامج تدعم إعادة الفتح في هذا الترتيب.");
            var help = Tool("info",why,delegate { Notice(why); },26,Quiet);
            return Pair(Row(open,help),actions);
        }
        Layout Subset(Layout from, IEnumerable<WindowInfo> windows)
        {
            return new Layout { Windows = windows.ToList(), Displays = from.Displays, SavedUtc = from.SavedUtc };
        }
        void NameDialog(bool rename)
        {
            var field = new TextBox { Text = rename ? selected.Name : T("Layout ", "ترتيب ") + (layouts.Count + 1),
                MaxLength = 120, Height = 44, Padding = new Thickness(11, 0, 11, 0), FontSize = 16 };
            AutomationProperties.SetName(field, T("Layout name", "اسم الترتيب"));
            var error = Text("", 13, Bad, false, true);
            var save = ActionButton(T("Save", "حفظ"), "check", delegate
            {
                string value = field.Text.Trim();
                if (value.Length == 0 || value.Any(char.IsControl)) { error.Text = T("Enter a name.", "اكتب اسم للترتيب."); return; }
                if (layouts.Any(l => (!rename || l != selected) && string.Equals(value, l.Name, StringComparison.OrdinalIgnoreCase)))
                { error.Text = T("Choose a different name.", "الاسم مستخدم. اختر اسم ثاني."); return; }
                Layout chosen = selected;
                try
                {
                    if (rename) store.Rename(chosen, value);
                    else
                    {
                        chosen = Subset(Current, Current.Windows.Where(w => !skipped.Contains(w)));
                        chosen.Name = value; store.Save(chosen); layouts.Insert(0, chosen);
                    }
                }
                catch (Exception) { error.Text = T("Could not save this layout.", "تعذّر حفظ الترتيب."); return; }
                Dismiss(); Pick(chosen); Notice(T("Layout saved", "تم حفظ الترتيب"));
            }, true);
            save.IsDefault = true;
            var form = Col(Text(rename ? T("Rename layout", "تغيير اسم الترتيب") : T("Save layout", "حفظ الترتيب"), 22, Bright, true),
                Space(Text(rename ? T("Layout name", "اسم الترتيب") : T("Give this group of windows a name.", "اختر اسم لمجموعة النوافذ."), 14, Secondary), 0, 9, 0, 12),
                Box(field, Paper, 4, Accent), Space(error, 0, 6, 0, 10), DialogButtons(save));
            Dialog(form); field.Focus(); field.SelectAll();
        }
        StackPanel DialogButtons(Button confirm)
        {
            var row = Row(ActionButton(T("Cancel", "إلغاء"), null, Dismiss), Space(confirm, 10));
            row.HorizontalAlignment = HorizontalAlignment.Right; return row;
        }
        void DeleteDialog()
        {
            var remove = ActionButton(T("Delete", "حذف"), "delete", delegate
            {
                try { store.Delete(selected); }
                catch (Exception) { Notice(T("Could not delete this layout.", "تعذّر حذف الترتيب."), true); return; }
                layouts.Remove(selected);
                Dismiss();
                if (layouts.Count == 0) CaptureNew(); else Pick(layouts[0]);
            }, true);
            remove.Background = B(Bad);
            Dialog(Col(Text(T("Delete layout?", "حذف الترتيب؟"), 22, Bright, true),
                Space(Text(T("Delete “" + selected.Name + "” from this PC? Open windows will stay where they are.",
                    "تبي تحذف «" + selected.Name + "» من جهازك؟ النوافذ المفتوحة بتبقى بمكانها."), 14, Secondary, false, true), 0, 12, 0, 24), DialogButtons(remove)));
        }
        async void Apply(bool reverting)
        {
            if (busy) return;
            var target = reverting ? undo : Subset(Current, Current.Windows.Where(w => !skipped.Contains(w)));
            if (target == null || target.Windows.Count == 0) return;
            bool startApps = !reverting && reopen;
            busy = true; Body.IsEnabled = false; SettingsButton.IsEnabled = false;
            object old = primary.Content;
            primary.Content = Text(T("Restoring…", "جاري الاستعادة…"), 14, Ink, true);
            try
            {
                Layout previous = null;
                var report = await Task.Run(delegate
                {
                    if (!reverting)
                    {
                        var current = Desktop.Capture();
                        var matches = Desktop.Match(target.Windows, current.Windows);
                        if (matches.Count != 0) previous = Subset(current, matches.Values);
                    }
                    return Desktop.Restore(target, startApps);
                });
                if (reverting || report.Restored > 0) undo = previous;
                if (Live) { Capture(); skipped.Clear(); }
                ChangeView(false);
                string summary = T("Restored " + report.Restored + " of " + target.Windows.Count + " windows",
                    "تمت استعادة " + report.Restored + " من " + target.Windows.Count + " نافذة");
                if (report.Reopened > 0) summary += T("  ·  Reopened " + report.Reopened, "  ·  فُتح من جديد " + report.Reopened);
                if (report.Issues.Count == 0) Notice(summary);
                else
                {
                    var issues = Col();
                    foreach (var item in report.Issues)
                        issues.Children.Add(Space(Text(Arabic ? TranslateIssue(item) : item, 14, Secondary, false, true), 0, 5));
                    var list = Scroll(issues); list.MaxHeight = 210;
                    Dialog(Col(Text(summary, 19, Bright, true, true), Space(list, 0, 10, 0, 22), ActionButton(T("Done", "تم"), "check", Dismiss, true)), 480);
                }
            }
            catch (Exception) { primary.Content = old; Notice(T("Could not restore this layout.", "تعذّرت استعادة الترتيب."), true); }
            finally
            {
                busy = false;
                Body.IsEnabled = Overlay.Visibility != Visibility.Visible;
                SettingsButton.IsEnabled = true;
            }
        }
        static string TranslateIssue(string s)
        {
            return s.Replace("could not open", "تعذّر الفتح").Replace("window did not appear", "ما ظهرت النافذة")
                .Replace("open this app manually", "افتح البرنامج يدوياً").Replace("window not found", "النافذة غير موجودة")
                .Replace("window unavailable or access denied", "النافذة غير متاحة أو الوصول مرفوض")
                .Replace("could not verify placement", "تعذّر التحقق من الموقع");
        }
    }
}
