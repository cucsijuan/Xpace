using System;
using Godot;
using Xpace.Computer;
using Xpace.Native;

namespace Xpace.Ship;

/// <summary>A key of the screens' bezels: the program that owns the screen decides what it does.</summary>
public enum DisplayKey
{
    None,
    /// <summary>A shorter range: see closer.</summary>
    ZoomIn,
    /// <summary>A longer range.</summary>
    ZoomOut,
    /// <summary>The screen's system's sound, off or on.</summary>
    Sound,
    /// <summary>A list's cursor up, down; choose what it is on; back out.</summary>
    Up,
    Down,
    Select,
    Back,
}

/// <summary>
/// The ship's display card: the screens listed in <see cref="Screens"/>,
/// memory-mapped in segment D000. Bus slot 5 (150h):
///
///   +0 type 6  +1 version 4 (5: it draws lists)  +2 segment  +4 screen table (offset)  +6 screens
///   +7 the screen of interest (the one the pilot picked; FFh none)
///   +8 keys pressed so far  +9 the last key (<see cref="DisplayKey"/>: 1 zoom
///   in, 2 zoom out, 3 sound, 4 up, 5 down, 6 select, 7 back)
///   +10 the screen it was for
///
/// A program looks at +8 now and then: when it has moved on and +10 is its
/// own screen, the key in +9 is for it.
///
/// The screen table has 16 bytes a screen:
///
///   +0 name (6 characters, space-padded)  +6 mode (the program writes it:
///   0 text, 1 graphics, 2 a drawing list)  +7 columns  +8 rows  +9 lent (version 4: the
///   programs' own; 0 the screen's usual program draws on it, else another
///   program has taken it for a while and its mark is here)  +10 width
///   +12 height  +14 memory (offset, a multiple of 16)
///
/// Text: character and attribute pairs, as on a CGA. Graphics: 2 bits a
/// pixel (off, dim, half, bright, or a tube's own three colours), four to a
/// byte with the leftmost in the top bits, width/4 bytes a row.
///
/// Lists (a card with a drawing processor, version 5: <see cref="DisplayCardSpec.Lists"/>):
/// the screen's memory, 4096 bytes at least, starts with a word that says
/// where in it the list to show starts (0: a dark screen), and the card
/// draws that list, in sixteen colours, whenever the word or the list
/// changes. A program makes the next picture's list beside the one shown
/// and then changes the word, so no half made picture is ever seen. The
/// commands are in native/xbus.c (xbus_render_list) and in the manual.
/// </summary>
public partial class DisplayDevice : Node, IShipDevice
{
    public const int Slot = 5;
    public const byte Type = 6, Version = 4, ListVersion = 5;
    public const byte NoScreen = 0xFF;
    public const int EntrySize = 16, MaxScreens = 16;
    public const ushort FirstBuffer = 0x2000;

    [Export] public Godot.Collections.Array<DisplayScreen> Screens = new();

    /// <summary>The card's model; none, the plain one every ship comes with.</summary>
    [Export] public DisplayCardSpec Spec;

    private ShipBody _ship;
    private Output[] _outputs = Array.Empty<Output>();
    private byte _keys, _lastKey, _keyScreen = NoScreen;

    /// <summary>The screen of interest's index, or -1.</summary>
    public int Selected { get; private set; } = -1;
    /// <summary>Its name, or "".</summary>
    public string SelectedName => Selected >= 0 ? _outputs[Selected].Spec.Name : "";

    private sealed class Output
    {
        public DisplayScreen Spec;
        public ushort Memory;
        public ImageTexture Texture;
        public Image Image;
        public byte[] Pixels = Array.Empty<byte>();
        public float[] Glow = Array.Empty<float>();
        public int Mode = -1;
        public byte[] List = Array.Empty<byte>();     // as last drawn
        public byte[] Colours, Dots;
    }

    public override void _Ready()
    {
        if (Screens.Count > MaxScreens)
            GD.PushError($"{Name}: at most {MaxScreens} screens");
        _outputs = new Output[Math.Min(Screens.Count, MaxScreens)];
        int memory = FirstBuffer;
        for (int i = 0; i < _outputs.Length; i++)
        {
            var o = new Output { Spec = Screens[i], Memory = (ushort)memory };
            memory += (o.Spec.MemorySize + 15) & ~15;
            if (o.Spec.ListsOnly && Spec?.Lists != true)
                GD.PushError($"{Name}: the screen {o.Spec.Name} needs a card that draws lists");
            o.Image = Image.CreateEmpty(o.Spec.Columns * 8, o.Spec.Rows * 16, false, Image.Format.Rgb8);
            o.Texture = ImageTexture.CreateFromImage(o.Image);
            _outputs[i] = o;
        }
        if (memory > ShipMemory.Fleet)
            GD.PushError($"{Name}: the screens need more than their part of segment D000 holds");
    }

    /// <summary>The picture of the screen with that name, or null.</summary>
    public ImageTexture Screen(string name) => Find(name)?.Texture;

    /// <summary>The characters on a text screen, one line per row.</summary>
    public unsafe string Text(string name)
    {
        Output o = Find(name);
        if (_ship == null || o == null)
            return "";
        byte* cells = _ship.Computer.Memory + ShipMemory.Base + o.Memory;
        var sb = new System.Text.StringBuilder();
        int cols = o.Spec.Columns;
        for (int i = 0; i < cols * o.Spec.Rows; i++)
        {
            byte c = cells[i * 2];
            sb.Append(c >= 32 && c < 127 ? (char)c : ' ');
            if (i % cols == cols - 1)
                sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>The value of a pixel of a graphics screen, as its memory has it (0-3).</summary>
    public unsafe int Pixel(string name, int x, int y)
    {
        Output o = Find(name);
        if (_ship == null || o == null)
            return 0;
        byte* pixels = _ship.Computer.Memory + ShipMemory.Base + o.Memory;
        return pixels[y * (o.Spec.Width / 4) + x / 4] >> ((3 - (x & 3)) * 2) & 3;
    }

    /// <summary>The mark of the program that has the screen lent to it (0: none).</summary>
    public unsafe byte Lent(string name)
    {
        if (_ship == null)
            return 0;
        byte* table = _ship.Computer.Memory + ShipMemory.Base + ShipMemory.Screens;
        string padded = name.PadRight(6);
        for (int i = 0; i < MaxScreens; i++)
        {
            byte* e = table + i * EntrySize;
            bool same = true;
            for (int c = 0; c < 6 && same; c++)
                same = e[c] == padded[c];
            if (same)
                return e[9];
        }
        return 0;
    }

    /// <summary>The screen's picture as it was last drawn, or null.</summary>
    public Image Picture(string name) => Find(name)?.Image;

    private Output Find(string name)
    {
        int i = IndexOf(name);
        return i < 0 ? null : _outputs[i];
    }

    public int IndexOf(string name)
    {
        for (int i = 0; i < _outputs.Length; i++)
            if (string.Equals(_outputs[i].Spec.Name, name, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    /// <summary>Makes the screen with that name the screen of interest ("" or an unknown name: none).</summary>
    public void Select(string name) => Selected = IndexOf(name ?? "");

    /// <summary>A bezel key for the screen of interest.</summary>
    public void PressKey(DisplayKey key)
    {
        if (Selected >= 0)
            PressKeyOn(Selected, key);
    }

    /// <summary>A bezel key for the screen with that name (a cockpit button wired to it).</summary>
    public void PressKeyOn(string screen, DisplayKey key)
    {
        int i = IndexOf(screen);
        if (i >= 0)
            PressKeyOn(i, key);
    }

    /// <summary>A bezel key for a screen by its place on the card. On a ship another machine moves, that machine gets it.</summary>
    public void PressKeyOn(int screen, DisplayKey key)
    {
        if (screen < 0 || screen >= _outputs.Length)
            return;
        if (Net.NetBody.IsPuppet(this))
            Net.SessionNode.Instance?.Session?.Work(Net.SessionNode.Instance.IdOf(ShipBody.Of(this)) ?? 0, Net.ShipWork.Key, (byte)screen, (byte)key);
        else
            Queue(screen, key);
    }

    private void Queue(int screen, DisplayKey key)
    {
        _keys++;
        _lastKey = (byte)key;
        _keyScreen = (byte)screen;
    }

    public unsafe void BeforeStep(ShipBody ship, double delta)
    {
        ShipBus bus = ship.Computer.Bus;
        if (_ship == null)
        {
            _ship = ship;
            bus[Slot, 0] = Type;
            bus.SetWord(Slot, 2, unchecked((short)ShipMemory.Segment));
            bus.SetWord(Slot, 4, ShipMemory.Screens);
            bus[Slot, 6] = (byte)_outputs.Length;
        }
        bus[Slot, 1] = Spec?.Lists == true ? ListVersion : Version;
        bus[Slot, 7] = Selected < 0 ? NoScreen : (byte)Selected;
        bus[Slot, 8] = _keys;
        bus[Slot, 9] = _lastKey;
        bus[Slot, 10] = _keyScreen;

        // The table is in the computer's memory, which a power cycle (a reset, the insurer's new ship) wipes: the
        // card keeps it written, all but the mode and the lending mark, which are the programs'
        byte* table = ship.Computer.Memory + ShipMemory.Base + ShipMemory.Screens;
        for (int i = 0; i < _outputs.Length; i++)
        {
            DisplayScreen s = _outputs[i].Spec;
            byte* e = table + i * EntrySize;
            string name = (s.Name ?? "").ToUpperInvariant().PadRight(6);
            for (int c = 0; c < 6; c++)
                e[c] = (byte)name[c];
            e[7] = (byte)s.Columns;
            e[8] = (byte)s.Rows;
            *(ushort*)(e + 10) = (ushort)s.Width;
            *(ushort*)(e + 12) = (ushort)s.Height;
            *(ushort*)(e + 14) = _outputs[i].Memory;
        }
    }

    public void AfterStep(ShipBody ship, double delta) { }

    public override unsafe void _Process(double delta)
    {
        if (_ship == null || !_ship.Computer.Watched)
            return;
        byte* memory = _ship.Computer.Memory + ShipMemory.Base;
        if (Net.NetBody.IsPuppet(this))
            return;                             // what its owner's machine sends is drawn as it comes
        for (int i = 0; i < _outputs.Length; i++)
        {
            Output o = _outputs[i];
            Draw(o, memory[ShipMemory.Screens + i * EntrySize + 6], memory + o.Memory, (float)delta);
        }
    }

    private unsafe void Draw(Output o, int mode, byte* memory, float delta)
    {
        if (mode == 2 && Spec?.Lists == true)
            DrawList(o, memory);
        else if (mode != 1 || o.Spec.ListsOnly)
            DrawText(o, memory);
        else
            DrawGraphics(o, memory, delta);
    }

    // ---------- seen on another machine ----------

    /// <summary>How many screens it has.</summary>
    public int Count => _outputs.Length;

    /// <summary>What a screen shows, as its program left it, to be shown on another machine: the mode, then what of its memory that mode uses.</summary>
    public unsafe byte[] Contents(int screen)
    {
        if (_ship == null)
            return Array.Empty<byte>();
        Output o = _outputs[screen];
        byte* memory = _ship.Computer.Memory + ShipMemory.Base;
        byte mode = memory[ShipMemory.Screens + screen * EntrySize + 6];
        memory += o.Memory;
        int from = 0, size = o.Spec.Columns * o.Spec.Rows * 2;
        if (mode == 2 && Spec?.Lists == true)
        {
            from = *(ushort*)memory;
            if (from < 2 || from >= o.Spec.MemorySize)
                from = size = 0;
            else
                size = ListLength(memory + from, o.Spec.MemorySize - from);
        }
        else if (mode == 1 && !o.Spec.ListsOnly)
            size = o.Spec.Width / 4 * o.Spec.Height;
        var bytes = new byte[size + 1];
        bytes[0] = mode;
        new ReadOnlySpan<byte>(memory + from, size).CopyTo(bytes.AsSpan(1));
        return bytes;
    }

    /// <summary>Shows what the ship's owner says a screen shows (<see cref="Contents"/>): on a ship another machine moves.</summary>
    public unsafe void Show(int screen, ReadOnlySpan<byte> contents)
    {
        if (screen < 0 || screen >= _outputs.Length || contents.Length == 0)
            return;
        Output o = _outputs[screen];
        int mode = contents[0];
        contents = contents[1..];
        int start = mode == 2 ? 2 : 0;
        var memory = new byte[Math.Max(o.Spec.MemorySize, o.Spec.Width / 4 * o.Spec.Height) + 2];
        if (contents.Length + start > memory.Length)
            return;
        memory[0] = (byte)(contents.Length > 0 ? start : 0);
        contents.CopyTo(memory.AsSpan(start));
        fixed (byte* m = memory)
            Draw(o, mode, m, 1);
        Shown++;
    }

    /// <summary>Pictures shown from another machine's ship (for tests).</summary>
    public int Shown { get; private set; }

    // How long a list is, its end and all
    private static unsafe int ListLength(byte* list, int most)
    {
        int at = 0;
        while (at < most && list[at] is > 0 and <= 12)
        {
            int op = list[at];
            at += 1 + ListArguments[op];
            if (op is 5 or 12)
                while (at < most && list[at++] != 0) { }
        }
        return Math.Min(at + 1, most);
    }

    // Bytes after each command of a list, its letters apart
    private static readonly byte[] ListArguments = { 0, 1, 8, 8, 8, 5, 6, 4, 6, 6, 6, 5, 6 };

    private unsafe void DrawText(Output o, byte* cells)
    {
        int w = o.Spec.Columns * 8, h = o.Spec.Rows * 16;
        Resize(o, 0, w, h);
        fixed (byte* p = o.Pixels)
            Pc86.xbus_render_text(cells, o.Spec.Columns, o.Spec.Rows, p);
        o.Image.SetData(w, h, false, Image.Format.Rgb8, o.Pixels);
        o.Texture.Update(o.Image);
    }

    private unsafe void DrawGraphics(Output o, byte* pixels, float delta)
    {
        int w = o.Spec.Width & ~3, h = o.Spec.Height;
        Resize(o, 1, w, h);
        float fade = Mathf.Pow(0.1f, delta / Mathf.Max(o.Spec.Persistence, 0.001f));
        float* palette = stackalloc float[12];
        Palette(o.Spec, palette);
        fixed (byte* p = o.Pixels)
        fixed (float* glow = o.Glow)
            Pc86.xbus_render_graphics(pixels, w, h, glow, fade, palette, p);
        o.Image.SetData(w, h, false, Image.Format.Rgb8, o.Pixels);
        o.Texture.Update(o.Image);
    }

    // The list the program shows, drawn when it is another one
    private unsafe void DrawList(Output o, byte* memory)
    {
        int size = o.Spec.MemorySize, w = o.Spec.Width & ~3, h = o.Spec.Height, at = *(ushort*)memory;
        bool resized = o.Mode != 2;
        Resize(o, 2, w, h);
        var list = at < 2 || at >= size ? ReadOnlySpan<byte>.Empty : new ReadOnlySpan<byte>(memory + at, size - at);
        if (!resized && list.Length >= o.List.Length && (o.List.Length > 0 ? list[..o.List.Length].SequenceEqual(o.List) : list.IsEmpty || list[0] == 0))
            return;
        o.Dots ??= new byte[w * h];
        o.Colours ??= Colours(o.Spec);
        byte* nothing = stackalloc byte[1];
        int took;
        fixed (byte* l = list)
        fixed (byte* p = o.Pixels, dots = o.Dots, colours = o.Colours)
            took = Pc86.xbus_render_list(l == null ? nothing : l, list.Length, w, h, colours, dots, p);
        o.List = list[..Math.Min(took + 1, list.Length)].ToArray();
        ListsDrawn++;
        o.Image.SetData(w, h, false, Image.Format.Rgb8, o.Pixels);
        o.Texture.Update(o.Image);
    }

    /// <summary>Pictures the drawing processor has made (for tests).</summary>
    public int ListsDrawn { get; private set; }

    private static byte[] Colours(DisplayScreen s)
    {
        var rgb = new byte[48];
        for (int i = 0; i < 16; i++)
        {
            Color c = i < s.Colours.Length ? s.Colours[i] : i == 0 ? Godot.Colors.Black : s.Phosphor;
            (rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]) = ((byte)c.R8, (byte)c.G8, (byte)c.B8);
        }
        return rgb;
    }

    /// <summary>The words on a screen shown by a list, in the order they are drawn, a line each.</summary>
    public unsafe string ListText(string name)
    {
        Output o = Find(name);
        if (_ship == null || o == null)
            return "";
        byte* memory = _ship.Computer.Memory + ShipMemory.Base + o.Memory;
        int at = *(ushort*)memory, size = o.Spec.MemorySize;
        var sb = new System.Text.StringBuilder();
        while (at >= 2 && at < size && memory[at] is > 0 and <= 12)
        {
            int op = memory[at];
            at += 1 + ListArguments[op];
            if (op is not (5 or 12))
                continue;
            for (; at < size && memory[at] != 0; at++)
                sb.Append((char)memory[at]);
            at++;
            sb.Append('\n');
        }
        return sb.ToString();
    }

    // The dark tube's faint glow, then the three colours its pixels light
    private static readonly float[] Levels = { 0.3f, 0.6f, 1f };

    private static unsafe void Palette(DisplayScreen s, float* palette)
    {
        Color tube = s.Phosphor;
        palette[0] = 0.03f * tube.R;
        palette[1] = 0.03f * tube.G;
        palette[2] = 0.03f * tube.B;
        for (int i = 0; i < 3; i++)
        {
            Color c = i < s.Palette.Length ? s.Palette[i] : tube * Levels[i];
            palette[3 + i * 3] = c.R;
            palette[4 + i * 3] = c.G;
            palette[5 + i * 3] = c.B;
        }
    }

    // A change of mode changes the picture's size: the texture takes the new image.
    private static void Resize(Output o, int mode, int w, int h)
    {
        if (o.Mode == mode)
            return;
        o.Mode = mode;
        o.Pixels = new byte[w * h * 3];
        o.Glow = mode == 1 ? new float[w * h * 3] : Array.Empty<float>();
        o.Image = Image.CreateEmpty(w, h, false, Image.Format.Rgb8);
        o.Texture.SetImage(o.Image);
    }
}
