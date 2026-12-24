using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>One poster in the space, as the graphics card gets it. The same layout as Card in space.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SpaceCard
{
    /// <summary>The middle, and the height.</summary>
    public Vector4 Place;
    /// <summary>Around y, x and z in radians, and how solid it is.</summary>
    public Vector4 Turn;
    /// <summary>The slot of the small picture and of the large one, and how much of each shows.</summary>
    public Vector4 Look;
    /// <summary>The colour while there is no picture, and how dark it is.</summary>
    public Vector4 Tint;
    /// <summary>Glow, sheen from 0 to 1, how grey, and one that is free.</summary>
    public Vector4 More;
}

/// <summary>The space at one moment. The same layout as Room in space.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SpaceRoom
{
    public Matrix4x4 See;
    public Vector4 Colour1, Colour2, Colour3, Room1, Room2, Room3;
}

/// <summary>
/// Draws thousands of posters with Direct3D 11. Small pictures of up to <see cref="SmallSlots"/> titles stay on the graphics card, packed to an eighth, and
/// large ones of the few that are near. The cards come sorted from far to near, so soft edges need nothing else. One thread uses it.
/// </summary>
internal sealed unsafe class SpacePainter : IDisposable
{
    public const int Most = 17408, SmallSlots = 2048, LargeSlots = 32;
    public const int SmallWide = 160, SmallHigh = 240, LargeWide = 480, LargeHigh = 720;
    private const int SmallMips = 5, LargeMips = 3;
    private const uint Bgra = 87, Bc1 = 71;

    private readonly ThemePainter _base = new();
    private nint _corner, _backdrop, _cardCorner, _cardColour, _room, _cards, _cardsView, _small, _smallView, _large, _largeView, _blend, _clear;
    private readonly nint _device, _context;

    public (int Width, int Height) Size => _base.Size;
    public nint Shared => _base.Shared;

    public SpacePainter()
    {
        (_device, _context) = (_base.Device, _base.Context);
        try { Open(); } catch { Dispose(); throw; }
    }

    private static nint At(nint p, int slot) => ThemePainter.At(p, slot);
    private static void Check(int hr) => ThemePainter.Check(hr);

    private void Open()
    {
        nint p;
        _corner = Program("themes.hlsli", "Corner", true);
        _backdrop = Program("space.hlsl", "Backdrop", false);
        _cardCorner = Program("space.hlsl", "CardCorner", true);
        _cardColour = Program("space.hlsl", "CardColour", false);
        var room = new ThemePainter.BufferDesc { Size = (uint)sizeof(SpaceRoom), Bind = 4 };
        Check(((delegate* unmanaged<nint, ThemePainter.BufferDesc*, nint, nint*, int>)At(_device, 3))(_device, &room, 0, &p)); _room = p;
        // Written anew for each picture: dynamic, for shaders to read, in pieces of one card.
        var cards = new ThemePainter.BufferDesc { Size = (uint)(sizeof(SpaceCard) * Most), Usage = 2, Bind = 8, Cpu = 0x10000, Misc = 0x40, Stride = (uint)sizeof(SpaceCard) };
        Check(((delegate* unmanaged<nint, ThemePainter.BufferDesc*, nint, nint*, int>)At(_device, 3))(_device, &cards, 0, &p)); _cards = p;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, _cards, 0, &p)); _cardsView = p;
        (_small, _smallView) = Shelf(SmallWide, SmallHigh, SmallMips, SmallSlots, Bc1);
        (_large, _largeView) = Shelf(LargeWide, LargeHigh, LargeMips, LargeSlots, Bgra);
        var b = new ThemePainter.BlendDesc { Enable = 1, From = 2, To = 6, How = 1, FromAlpha = 2, ToAlpha = 6, HowAlpha = 1, Mask = 15 };
        Check(((delegate* unmanaged<nint, ThemePainter.BlendDesc*, nint*, int>)At(_device, 20))(_device, &b, &p)); _blend = p;
        // Along both directions of a card that is seen from the side.
        var s = new ThemePainter.SamplerDesc { Filter = 0x55, U = 3, V = 3, W = 3, Anisotropy = 8, Compare = 1, Max = float.MaxValue, Bias = -0.35f };
        Check(((delegate* unmanaged<nint, ThemePainter.SamplerDesc*, nint*, int>)At(_device, 23))(_device, &s, &p)); _clear = p;
    }

    private nint Program(string file, string entry, bool vertex)
    {
        nint p;
        var made = ThemePainter.Code(file, entry, vertex ? "vs_5_0" : "ps_5_0");
        fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, vertex ? 12 : 15))(_device, code, (nuint)made.Length, 0, &p));
        return p;
    }

    private (nint Texture, nint View) Shelf(int wide, int high, int mips, int slots, uint format)
    {
        nint t, v;
        var d = new ThemePainter.TextureDesc { Width = (uint)wide, Height = (uint)high, Mips = (uint)mips, Array = (uint)slots, Format = format, Samples = 1, Bind = 8 };
        Check(((delegate* unmanaged<nint, ThemePainter.TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &t));
        var hr = ((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, t, 0, &v);
        if (hr < 0) { Marshal.Release(t); Check(hr); }
        return (t, v);
    }

    /// <summary>Puts a picture into its slot, with its smaller versions.</summary>
    public void Put(PosterPixels picture, int slot)
    {
        var (texture, mips) = picture.Large ? (_large, LargeMips) : (_small, SmallMips);
        for (var m = 0; m < mips; m++)
            fixed (byte* data = picture.Levels[m])
                ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, texture, (uint)(slot * mips + m), 0, data, (uint)picture.Lines[m], 0);
    }

    public void Fit(int width, int height) => _base.Fit(width, height);
    public void Rest(double ms) => _base.Rest(ms);
    public byte[] Read() => _base.Read();

    /// <summary>Draws the picture, and comes back when the graphics card has finished it.</summary>
    public void Draw(SpaceRoom room, ReadOnlySpan<SpaceCard> cards)
    {
        var c = _context;
        var count = Math.Min(cards.Length, Most);
        _base.Begin(new ThemeMoment());
        room.Room3.W = 0;
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _room, 0, 0, &room, 0, 0);
        if (count > 0)
        {
            ThemePainter.Mapped map;
            Check(((delegate* unmanaged<nint, nint, uint, uint, uint, ThemePainter.Mapped*, int>)At(c, 14))(c, _cards, 0, 4, 0, &map));
            cards[..count].CopyTo(new Span<SpaceCard>((void*)map.Data, Most));
            ((delegate* unmanaged<nint, nint, uint, void>)At(c, 15))(c, _cards, 0);
        }
        nint number = _room, view = _cardsView, clear = _clear;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 7))(c, 2, 1, &number);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 2, 1, &number);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _corner, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _backdrop, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, void>)At(c, 13))(c, 3, 0);
        if (count > 0)
        {
            var views = stackalloc nint[] { _cardsView, _smallView, _largeView };
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 25))(c, 2, 1, &view);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 2, 3, views);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 10))(c, 1, 1, &clear);
            ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, _blend, null, uint.MaxValue);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _cardCorner, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _cardColour, 0, 0);
            if (room.Room1.Z > 0.01f)
            {
                room.Room3.W = 1;
                ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _room, 0, 0, &room, 0, 0);
                ((delegate* unmanaged<nint, uint, uint, uint, uint, void>)At(c, 21))(c, 6, (uint)count, 0, 0);
                room.Room3.W = 0;
                ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _room, 0, 0, &room, 0, 0);
            }
            ((delegate* unmanaged<nint, uint, uint, uint, uint, void>)At(c, 21))(c, 6, (uint)count, 0, 0);
        }
        _base.Finish();
    }

    public void Dispose()
    {
        foreach (var p in new[] { _corner, _backdrop, _cardCorner, _cardColour, _room, _cardsView, _cards, _smallView, _small, _largeView, _large, _blend, _clear }) if (p != 0) Marshal.Release(p);
        _corner = _backdrop = _cardCorner = _cardColour = _room = _cardsView = _cards = _smallView = _small = _largeView = _large = _blend = _clear = 0;
        _base.Dispose();
    }
}
