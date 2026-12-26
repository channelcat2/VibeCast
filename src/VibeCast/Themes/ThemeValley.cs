namespace VibeCast;

// Paper valley: its land is one program that fills the picture. Then come all the pieces of paper that stand on it, see ValleyScene.cs, and at last what is in the air.
internal sealed unsafe partial class ThemePainter
{
    private ValleyScene? _valley;
    private nint _pieces, _air;

    private void TakeValley(string name)
    {
        FreeValley();
        if (name != "valley") return;
        nint vertex, piece, air;
        { var made = Code("valley.hlsl", "Air", "ps_5_0"); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)made.Length, 0, &air)); _air = air; }
        { var made = Code("valley.hlsl", "Place", "vs_5_0"); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 12))(_device, code, (nuint)made.Length, 0, &vertex)); _thingVertex = vertex; }
        { var made = Code("valley.hlsl", "Thing", "ps_5_0"); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)made.Length, 0, &piece)); _thingPixel = piece; }
        _pieces = Buffer(ValleyScene.Most * sizeof(PaperPiece));
        _valley = new();
    }

    private void DrawValley(in ThemeMoment now)
    {
        if (_valley is null) return;
        var c = _context; var all = _valley.At(now.Time.X, now.Size.X * now.Size.W * 0.5f, now.Sun.W, now.Time.Z); nint pieces = _pieces;
        // A buffer of this kind is always written whole, and the scene has room for that many.
        fixed (PaperPiece* p = all) ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _pieces, 0, 0, p, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 7))(c, 2, 1, &pieces);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 2, 1, &pieces);
        DrawThings(all.Length);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _vertex, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _air, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, void>)At(c, 13))(c, 3, 0);
    }

    private void FreeValley() { nint none = 0; Release(ref _pieces, ref _air, ref none); _valley = null; }

    /// <summary>The programs of Paper valley beside Show, to make them ahead.</summary>
    private static readonly (string Entry, string Profile)[] ValleyParts = [("Air", "ps_5_0"), ("Place", "vs_5_0"), ("Thing", "ps_5_0")];
}
