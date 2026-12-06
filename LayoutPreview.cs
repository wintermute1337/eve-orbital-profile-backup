using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

// Read only primitive geometry from EVE's blue.Marshal stream. No object deserialization.
internal sealed class SavedWindow
{
    internal string Name;
    internal Rectangle Bounds;
    internal Size Canvas;
    internal string Label;
    internal bool IsChat;
    public override string ToString() { return Label; }

    internal static string WindowLabel(string name)
    {
        switch (name.ToLowerInvariant()) {
            case "overview": return "Overview";
            case "selecteditemview": return "Selected Item";
            case "droneview": return "Drones";
            case "fleetwindow": return "Fleet";
            case "watchlistpanel": return "Watch List";
            case "directionalscannerwindow": return "Directional Scanner";
            case "chatwindowstack": return "Chat stack";
            case "addressbook": return "Address Book";
            case "assets": return "Assets";
            case "charactersheet": return "Character Sheet";
            case "applyskillpointswindow": return "Apply Skill Points";
        }
        if (Regex.IsMatch(name, @"^overview_[0-9]+$", RegexOptions.IgnoreCase))
            return "Overview " + name.Substring("overview_".Length);
        if (Regex.IsMatch(name, @"^[0-9]+$")) return "Window ID " + name;
        string words = Regex.Replace(name.Replace('_', ' '), @"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
        return words.Length == 0 ? "Unnamed window" : Char.ToUpperInvariant(words[0]) + words.Substring(1);
    }
}

internal sealed class LayoutReader
{
    internal const int MaxBytes = 8 * 1024 * 1024;
    readonly byte[] data;
    readonly Dictionary<int,int> shared = new Dictionary<int,int>();
    int pos, end, nextShared, shareCount, target = -1, stacks = -1, budget = 1000000;

    readonly bool narrowStrings;
    LayoutReader(byte[] data, bool narrowStrings)
    {
        this.data = data;
        this.narrowStrings = narrowStrings;
        end = data.Length;
    }
    int Take(int n)
    {
        if (n < 0 || n > end - pos) throw new InvalidDataException();
        int start = pos;
        pos += n;
        return start;
    }
    int Byte() { return data[Take(1)]; }
    int Count()
    {
        int n = Byte();
        if (n == 255) n = BitConverter.ToInt32(data, Take(4));
        if (n < 0 || n > MaxBytes) throw new InvalidDataException();
        return n;
    }
    int Resolve(int offset)
    {
        if ((data[offset] & 63) != 27) return offset;
        int saved = pos;
        pos = offset + 1;
        int index = Count();
        pos = saved;
        int value;
        return shared.TryGetValue(index, out value) ? value : -1;
    }
    string TextAt(int offset)
    {
        offset = Resolve(offset);
        if (offset < 0) return null;
        int tag = data[offset] & 63;
        if (tag != 19 && tag != 46 && tag != 13 && tag != 18) return null;
        int saved = pos;
        pos = offset + 1;
        int n = Count() * (tag == 18 && !narrowStrings ? 2 : 1), start = Take(n);
        pos = saved;
        return n <= 256 ? (tag == 18 && !narrowStrings ? Encoding.Unicode : Encoding.UTF8).GetString(data, start, n) : null;
    }

    // Index shared values by offset, walking bounded data without following object references.
    void Walk(int depth)
    {
        if (depth > 64 || --budget < 0) throw new InvalidDataException();
        int start = pos, tag = Byte();
        if ((tag & 64) != 0) {
            if (nextShared >= shareCount) throw new InvalidDataException();
            int index = BitConverter.ToInt32(data, end + 4 * nextShared++);
            if (index < 1 || index > shareCount || shared.ContainsKey(index)) throw new InvalidDataException();
            shared.Add(index, start);
            tag ^= 64;
        }
        int n;
        switch (tag) {
            case 1: case 7: case 8: case 9: case 11: case 14: case 31: case 32:
            case 36: case 38: case 40: return;
            case 6: case 15: Take(1); return;
            case 5: case 41: Take(2); return;
            case 4: Take(4); return;
            case 3: case 10: Take(8); return;
            case 17: case 27: Count(); return;
            case 16: Take(Byte()); return;
            case 18: Take((narrowStrings ? 1 : 2) * Count()); return;
            case 2: case 13: case 19: case 43: case 46: case 47: Take(Count()); return;
            case 34: case 35:
                // Treat the construction descriptor and its two terminated sequences as inert data.
                Walk(depth + 1);
                for (int seq = 0; seq < 2; seq++) {
                    while (pos < end && data[pos] != 45) Walk(depth + 1);
                    Take(1);
                }
                return;
            case 37: case 39: n = 1; break;
            case 23: case 44: n = 2; break;
            case 20: case 21: n = Count(); break;
            case 22:
                n = Count();
                for (int i = 0; i < n; i++) {
                    int value = pos;
                    Walk(depth + 1);
                    int key = pos;
                    Walk(depth + 1);
                    string setting = TextAt(key);
                    if (setting == "windowSizesAndPositions_1") target = value;
                    if (setting == "stacksWindows") stacks = value;
                }
                return;
            default: throw new InvalidDataException();
        }
        for (int i = 0; i < n; i++) Walk(depth + 1);
    }

    int Integer()
    {
        switch (Byte() & 63) {
            case 4: return BitConverter.ToInt32(data, Take(4));
            case 5: return BitConverter.ToInt16(data, Take(2));
            case 6: return (sbyte)Byte();
            case 7: return -1;
            case 8: return 0;
            case 9: return 1;
            default: throw new InvalidDataException();
        }
    }

    // EVE maps each tab's key to its stack ID. Only publish counts, never channel keys.
    Dictionary<string,string> StackLabels(HashSet<string> chatStacks)
    {
        var labels = new Dictionary<string,string>(StringComparer.Ordinal);
        if (stacks < 0) return labels;
        pos = stacks;
        try {
            if ((Byte() & 63) != 44 || (Byte() & 63) != 47) return labels;
            Take(Count());
            if ((Byte() & 63) != 22) return labels;
            int count = Count();
            if (count > 10000) return labels;
            var counts = new Dictionary<string,int>();
            var other = new HashSet<string>();
            for (int i = 0; i < count; i++) {
                string id = TextAt(pos);
                SkipIndexed();
                string member = TextAt(pos);
                SkipIndexed();
                if (id == null || !Regex.IsMatch(id, @"^[0-9]+$")) continue;
                int tabs;
                counts.TryGetValue(id, out tabs);
                counts[id] = tabs + 1;
                if (member == null || !member.StartsWith("chatchannel_", StringComparison.OrdinalIgnoreCase))
                    other.Add(id);
            }
            foreach (var item in counts) {
                if (!other.Contains(item.Key)) chatStacks.Add(item.Key);
                labels[item.Key] = (other.Contains(item.Key) ? "Window stack " : "Chat stack ") + item.Key
                    + " (" + item.Value + (item.Value == 1 ? " tab)" : " tabs)");
            }
        } catch (InvalidDataException) { /* Geometry is still usable without stack metadata. */ }
        return labels;
    }

    List<SavedWindow> Windows()
    {
        var windows = new List<SavedWindow>();
        if (Byte() != 126) return windows;
        shareCount = BitConverter.ToInt32(data, Take(4));
        if (shareCount < 0 || shareCount > 100000 || shareCount > (end-pos)/4) return windows;
        end -= shareCount * 4;
        Walk(0);
        if (target < 0 || pos != end) return windows;
        var chatStacks = new HashSet<string>(StringComparer.Ordinal);
        var stackLabels = StackLabels(chatStacks);
        pos = target;
        if ((Byte() & 63) != 44 || (Byte() & 63) != 47) return windows;
        Take(Count()); // timestamp preceding the settings dictionary
        if ((Byte() & 63) != 22) return windows;
        int count = Count();
        if (count > 10000) return windows;
        for (int i = 0; i < count; i++) {
            int value = pos;
            SkipIndexed();
            int key = pos;
            SkipIndexed();
            int next = pos;
            pos = Resolve(value);
            if (pos >= 0 && (Byte() & 63) == 20 && Count() == 6) {
                int x = Integer(), y = Integer(), w = Integer(), h = Integer();
                int sw = Integer(), sh = Integer();
                if (sw > 0 && sw <= 32768 && sh > 0 && sh <= 32768 && w > 0 && h > 0 && w <= 32768 && h <= 32768
                    && x < sw && y < sh && x > -w && y > -h) {
                    string name = TextAt(key);
                    if (name == null) name = "Window " + (i+1);
                    if (name.StartsWith("chatchannel_", StringComparison.OrdinalIgnoreCase)) name = "Chat channel";
                    string label;
                    if (!stackLabels.TryGetValue(name, out label)) label = SavedWindow.WindowLabel(name);
                    windows.Add(new SavedWindow { Name = name, Label = label, IsChat = name == "Chat channel" || chatStacks.Contains(name)
                        || name.Equals("ChatWindowStack", StringComparison.OrdinalIgnoreCase), Bounds = new Rectangle(x,y,w,h), Canvas = new Size(sw,sh) });
                }
            }
            pos = next;
        }
        return windows;
    }
    // Geometry entries use primitive tuples, string keys and shared references.
    void SkipIndexed()
    {
        int start = pos;
        int tag = Byte() & 63;
        switch (tag) {
            case 1: return; // A tab can have no assigned stack.
            case 27: Count(); return;
            case 18: Take((narrowStrings ? 1 : 2) * Count()); return;
            case 13: case 19: case 46: Take(Count()); return;
            case 20:
                int n = Count();
                if (n > 16) throw new InvalidDataException();
                for (int i = 0; i < n; i++) Integer();
                return;
            default: pos = start; Integer(); return;
        }
    }
    internal static List<SavedWindow> Read(Stream stream)
    {
        using (var buffer = new MemoryStream()) {
            byte[] chunk = new byte[16384];
            int n;
            while ((n = stream.Read(chunk, 0, chunk.Length)) != 0) {
                if (buffer.Length + n > MaxBytes) return new List<SavedWindow>();
                buffer.Write(chunk, 0, n);
            }
            byte[] data = buffer.ToArray();
            try { return new LayoutReader(data, false).Windows(); }
            catch (InvalidDataException) { /* Some EVE profiles use byte-counted UTF-8 for tag 18. */ }
            try { return new LayoutReader(data, true).Windows(); }
            catch (InvalidDataException) { return new List<SavedWindow>(); }
        }
    }
}


internal sealed class SavedDisplay
{
    internal Size Pixels;
    internal double Scale;
    internal string Mode;

    internal static bool IsSettingsFile(string name)
    {
        return String.Equals(name, "core_public__.yaml", StringComparison.OrdinalIgnoreCase)
            || String.Equals(name, "core_public_.yaml", StringComparison.OrdinalIgnoreCase);
    }

    // Read the timestamp/value pairs and flow mappings written by EVE under "device".
    internal static List<SavedDisplay> Read(Stream stream)
    {
        var modes = new List<SavedDisplay>();
        const int limit = 65536;
        var chars = new char[limit + 1];
        int length;
        using (var reader = new StreamReader(stream)) length = reader.ReadBlock(chars, 0, chars.Length);
        if (length > limit) return modes;
        string yaml = new string(chars, 0, length).Replace("\r\n", "\n");
        var device = Regex.Match(yaml, @"(?m)^device:[ \t]*\n(?:^[ \t]+[^\n]*\n?|^\n)*");
        if (!device.Success) return modes;
        foreach (var mode in new[] { "FullScreen", "Windowed", "FixedWindow" }) {
            var settings = Regex.Match(device.Value, @"(?m)^  " + mode
                + @"Settings:[ \t]*\n  - [0-9]+[ \t]*\n  - \{([^{}]*)\}");
            var scale = Regex.Match(device.Value, @"(?m)^  UIScale" + (mode == "FullScreen" ? "Fullscreen" : "Windowed")
                + @":[ \t]*\[[0-9]+,[ \t]*([0-9]+(?:\.[0-9]+)?)\]");
            int w, h;
            double factor;
            string map = settings.Groups[1].Value;
            if (Int32.TryParse(Regex.Match(map, @"(?:^|,)\s*width:\s*([0-9]+)\s*(?=,|$)").Groups[1].Value, out w)
                && Int32.TryParse(Regex.Match(map, @"(?:^|,)\s*height:\s*([0-9]+)\s*(?=,|$)").Groups[1].Value, out h)
                && w > 0 && w <= 32768 && h > 0 && h <= 32768
                && Double.TryParse(scale.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out factor)
                && factor >= 0.5 && factor <= 4)
                modes.Add(new SavedDisplay { Pixels = new Size(w,h), Scale = factor,
                    Mode = mode == "FullScreen" ? "fullscreen" : mode == "Windowed" ? "windowed" : "fixed window" });
        }
        return modes;
    }

    internal static string Label(Size canvas, List<SavedDisplay> modes)
    {
        string units = canvas.Width + " × " + canvas.Height + " UI units";
        var matches = modes.Where(m => Math.Abs(m.Pixels.Width / m.Scale - canvas.Width) < 1
            && Math.Abs(m.Pixels.Height / m.Scale - canvas.Height) < 1).ToArray();
        if (matches.Length == 0) return units + " (pixel size unknown)";
        var first = matches[0];
        if (matches.Any(m => m.Pixels != first.Pixels || m.Scale != first.Scale)) return units + " (multiple pixel sizes match)";
        return first.Pixels.Width + " × " + first.Pixels.Height + " px  ·  " + (first.Scale * 100).ToString("0.##")
            + "% UI  ·  " + units + "  (" + String.Join("/", matches.Select(m => m.Mode).Distinct()) + ")";
    }
}
// Preview dialog reads only the selected character. Switching characters or canvases resets the map.
internal sealed class LayoutPreview : Form
{
    sealed class Map : Panel
    {
        public Map() { DoubleBuffered = true; ResizeRedraw = true; }
    }

    readonly ComboBox character = Picker(), canvas = Picker();
    readonly ListBox windows = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly ComboBox sidebar = Picker();
    readonly CheckBox showChat = new CheckBox {
        Text = "Show &chat windows", AccessibleName = "Show chat windows", Checked = true,
        AutoSize = true, MinimumSize = new Size(156,36), Padding = new Padding(8,3,8,3),
        BackColor = Color.FromArgb(43,57,60), UseVisualStyleBackColor = false
    };
    readonly Map map = new Map { Dock = DockStyle.Fill };
    readonly Label message = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    readonly Func<string,Stream> open;
    List<SavedWindow> records = new List<SavedWindow>();
    static ComboBox Picker() { return new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList }; }
    static bool Recognizable(string name)
    {
        return name.StartsWith("overview", StringComparison.OrdinalIgnoreCase) && (name == "overview" || name.StartsWith("overview_"))
            || new[] {"selecteditemview","droneview","fleetwindow","watchlistpanel","ChatWindowStack","directionalScannerWindow"}.Contains(name, StringComparer.OrdinalIgnoreCase);
    }
    internal static bool IsCharacter(string name)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(name, @"^core_char_[0-9]+\.dat$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    internal LayoutPreview(string source, string[] names, Func<string,Stream> open, bool allowRestore = false)
    {
        this.open = open;
        var modes = new List<SavedDisplay>();
        foreach (var name in names.Where(SavedDisplay.IsSettingsFile)) {
            try { using (var stream = open(name)) modes.AddRange(SavedDisplay.Read(stream)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        Text = "Layout preview — " + source;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(840, 470);
        MinimumSize = new Size(600,380);
        BackColor = Color.FromArgb(20,23,26);
        ForeColor = Color.WhiteSmoke;
        Font = new Font("Segoe UI",10);
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 4 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,200));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in new[]{24,36}) grid.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
        Controls.Add(grid);
        grid.Controls.Add(new Label { Text = "Character settings", AutoSize = true },0,0);
        grid.Controls.Add(new Label { Text = "Saved layout size", AutoSize = true },1,0);
        grid.Controls.Add(character,0,1); grid.Controls.Add(canvas,1,1);
        grid.Controls.Add(windows,0,2);
        var mapArea = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 2 };
        mapArea.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        mapArea.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(mapArea,1,2);
        mapArea.Controls.Add(map,0,0);
        var guideBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        mapArea.Controls.Add(guideBar,0,1);
        guideBar.Controls.Add(showChat);
        showChat.CheckedChanged += delegate { ListWindows(); };
        guideBar.Controls.Add(new Label { Text = "Neocom guide", AutoSize = true, Anchor = AnchorStyles.Left });
        sidebar.AccessibleName = "Neocom guide position";
        sidebar.Width = 78;
        sidebar.Dock = DockStyle.None;
        sidebar.Items.AddRange(new[] { "Left", "Right", "Off" });
        sidebar.SelectedIndex = 0;
        sidebar.SelectedIndexChanged += delegate { map.Invalidate(); };
        guideBar.Controls.Add(sidebar);
        var footer = new Panel { Dock = DockStyle.Fill };
        footer.Controls.Add(message);
        if (allowRestore) {
            var restore = new Button { Text = "Continue to restore...", Width = 160, Dock = DockStyle.Right,
                DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat };
            footer.Controls.Add(restore);
        }
        grid.Controls.Add(footer,0,3); grid.SetColumnSpan(footer,2);
        character.AccessibleName = "Character settings";
        character.FormattingEnabled = true;
        character.Format += delegate(object sender, ListControlConvertEventArgs e) {
            string file = e.ListItem as string;
            if (file != null && IsCharacter(file))
                e.Value = "Character " + Path.GetFileNameWithoutExtension(file).Substring("core_char_".Length);
        };
        canvas.AccessibleName = "Saved layout size";
        windows.AccessibleName = "Saved windows and tab groups";
        windows.HorizontalScrollbar = true;
        foreach (Control c in new Control[] {character,canvas,windows,map,sidebar}) {
            c.BackColor = Color.FromArgb(32,36,40); c.ForeColor = ForeColor;
        }
        canvas.Format += delegate(object sender, ListControlConvertEventArgs e) {
            if (e.ListItem is Size) e.Value = SavedDisplay.Label((Size)e.ListItem, modes);
        };
        canvas.FormattingEnabled = true;
        character.SelectedIndexChanged += delegate { LoadCharacter(); };
        canvas.SelectedIndexChanged += delegate { ListWindows(); };
        windows.SelectedIndexChanged += delegate { map.Invalidate(); };
        map.Paint += delegate(object sender, PaintEventArgs e) { DrawMap(e.Graphics); };
        character.Items.AddRange(names.Where(IsCharacter).ToArray());
        if (character.Items.Count != 0) character.SelectedIndex = 0;
        else message.Text = "No character layout files in this selection. Overview exports alone contain no window positions.";
    }
    void LoadCharacter()
    {
        records.Clear(); canvas.Items.Clear(); windows.Items.Clear(); map.Invalidate();
        try {
            using (var stream = open((string)character.SelectedItem)) records = LayoutReader.Read(stream);
            foreach (var group in records.GroupBy(w => w.Canvas).OrderByDescending(g => g.Count( w => Recognizable(w.Name))).ThenByDescending(g => g.Count()))
                canvas.Items.Add(group.Key);
            if (canvas.Items.Count > 0) canvas.SelectedIndex = 0;
            else message.Text = "No supported window positions found in this character file.";
        } catch (IOException) { message.Text = "Could not read the selected character settings."; }
          catch (UnauthorizedAccessException) { message.Text = "Access to this character file was denied."; }
    }
    void ListWindows()
    {
        if (!(canvas.SelectedItem is Size)) return;
        var previous = windows.SelectedItem as SavedWindow;
        windows.BeginUpdate();
        windows.Items.Clear(); map.Invalidate();
        var items = records.Where(w => w.Canvas == (Size)canvas.SelectedItem && (showChat.Checked || !w.IsChat))
            .OrderByDescending(w => Recognizable(w.Name)).ThenBy(w => w.Label, StringComparer.OrdinalIgnoreCase).ToArray();
        windows.Items.AddRange(items);
        if (items.Length > 0) windows.SelectedIndex = Math.Max(0, Array.IndexOf(items,previous));
        windows.EndUpdate();
        if (items.Length == 0) {
            message.Text = "Only chat positions were saved at this size. Check Show chat windows to see them.";
            return;
        }
        message.Text = items.Length + " positions shown. Select a window to highlight it. A stack groups tabs in one window. Closed windows can also appear.";
    }
    // An orientation guide only. Draw inside the existing map without shifting saved coordinates.
    static void DrawNeocom(Graphics g, RectangleF screen, float factor, bool right)
    {
        float width = Math.Min(screen.Width / 8, Math.Min(44, Math.Max(14, 48 * factor)));
        if (width < 6 || screen.Height < 24) return;
        float left = right ? screen.Right - width : screen.Left;
        float cx = left + width / 2, unit = width / 5;
        using (var rail = new SolidBrush(Color.FromArgb(35,48,56)))
        using (var icon = new Pen(Color.FromArgb(150,177,187), Math.Max(1, width / 16)))
        using (var active = new SolidBrush(Color.FromArgb(154,205,194))) {
            g.FillRectangle(rail,left,screen.Top,width,screen.Height);
            float edge = right ? left : left + width;
            g.DrawLine(icon, edge,screen.Top,edge,screen.Bottom);
            float y = screen.Top + width / 2;
            for (int i = -1; i <= 1; i++)
                g.DrawLine(icon,cx-unit,y+i*unit/1.5f,cx+unit,y+i*unit/1.5f);
            y += width;
            g.FillEllipse(active,cx-unit*.65f,y-unit*1.6f,unit*1.3f,unit*1.3f);
            g.FillPie(active,cx-unit*1.45f,y,unit*2.9f,unit*2.7f,180,180);
            y += width;
            g.DrawPolygon(icon,new[] { new PointF(cx,y-unit*1.3f),new PointF(cx+unit*1.3f,y),
                new PointF(cx,y+unit*1.3f),new PointF(cx-unit*1.3f,y) });
            y += width;
            g.DrawRectangle(icon,cx-unit*1.4f,y-unit,unit*2.8f,unit*2);
            g.DrawLines(icon,new[] {new PointF(cx-unit*1.4f,y-unit),new PointF(cx,y),new PointF(cx+unit*1.4f,y-unit)});
        }
    }

    void DrawMap(Graphics g)
    {
        if (!(canvas.SelectedItem is Size)) return;
        Size s = (Size)canvas.SelectedItem;
        float factor = Math.Min((map.Width-20f)/s.Width,(map.Height-20f)/s.Height);
        if (factor <= 0) return;
        float w = factor*s.Width, h = factor*s.Height;
        float x = (map.Width-w)/2, y = (map.Height-h)/2;
        g.FillRectangle(Brushes.Black,x,y,w,h);
        g.DrawRectangle(Pens.SlateGray,x,y,w,h);
        var screen = new RectangleF(x,y,w,h);
        g.SetClip(screen);
        if (sidebar.SelectedIndex != 2) DrawNeocom(g,screen,factor,sidebar.SelectedIndex == 1);
        var selected = windows.SelectedItem as SavedWindow;
        using (var pen = new Pen(Color.FromArgb(123,160,156)))
        using (var chatPen = new Pen(Color.FromArgb(108,163,207)))
        using (var active = new Pen(Color.FromArgb(174,239,207),2))
        using (var fill = new SolidBrush(Color.FromArgb(64,125,210,180))) {
            var visible = windows.Items.Cast<SavedWindow>().Where(v => v != selected);
            var chat = visible.Where(v => v.IsChat).GroupBy(v => v.Bounds)
                .Select(group => group.FirstOrDefault(v => v.Name != "Chat channel") ?? group.First());
            var flight = visible.Where(v => !v.IsChat && Recognizable(v.Name));
            foreach (var item in chat.Concat(flight).Concat(new[]{selected})) {
                if (item == null) continue;
                var b = item.Bounds;
                var r = new RectangleF(x+b.X*factor,y+b.Y*factor,b.Width*factor,b.Height*factor);
                if (item == selected) g.FillRectangle(fill,r);
                g.DrawRectangle(item == selected ? active : item.IsChat ? chatPen : pen,r.X,r.Y,r.Width,r.Height);
                if ((item == selected || item.Name != "Chat channel") && r.Width > 35 && r.Height >= Font.Height) g.DrawString(item.Label,Font,Brushes.WhiteSmoke,r);
            }
        }
    }
}
