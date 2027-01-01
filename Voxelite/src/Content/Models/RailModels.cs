using System;
using System.IO;
using VoxelEngine.Player;
using VoxelEngine.Railway;

namespace VoxelEngine.Content.Models;

/// <summary>
/// The railway's two models (<c>models/railway/</c>, built by <c>tools/generate-railway-art.py</c>): the track piece,
/// half a block of track along +X with its bed at the origin (one sleeper and two rails, <see cref="PiecePart"/>), laid
/// end to end along every span; and the minecart, its bed between the rails at the origin and its front toward +X, whose
/// <see cref="ChestPart"/> only a chest cart shows. Their skins are separate files (<see cref="SkinPath"/>), so the old
/// track wears the same piece in rust. Loaded with the content; GL-free.
/// </summary>
public static class RailModels
{
    /// <summary>The track piece's one group.</summary>
    public const string PiecePart = "Piece";

    /// <summary>The minecart's tub.</summary>
    public const string BodyPart = "Body";

    /// <summary>The minecart's wheels.</summary>
    public const string WheelsPart = "Wheels";

    /// <summary>The chest a chest cart carries.</summary>
    public const string ChestPart = "Chest";

    /// <summary>How long one track piece is, in blocks: a span is drawn as pieces of about this length.</summary>
    public const float PieceLength = 0.5f;

    private static PlayerRig? _track;
    private static PlayerRig? _cart;

    /// <summary>Whether the models are loaded (a headless test may load content without them).</summary>
    public static bool IsLoaded => _track != null && _cart != null;

    /// <summary>The track piece's rig.</summary>
    public static PlayerRig Track => _track ?? throw NotLoaded();

    /// <summary>The minecart's rig.</summary>
    public static PlayerRig Cart => _cart ?? throw NotLoaded();

    /// <summary>A railway skin's file.</summary>
    public static string SkinPath(string assetsRoot, string skin) => Path.Combine(assetsRoot, "textures", "railway", skin + ".png");

    /// <summary>The skin a span of <paramref name="look"/> wears.</summary>
    public static string TrackSkin(TrackLook look) => look == TrackLook.Old ? "track_old" : "track_new";

    /// <summary>The minecart's skin.</summary>
    public const string CartSkin = "minecart";

    internal static void Load(string assetsRoot)
    {
        var folder = Path.Combine(assetsRoot, "models", "railway");
        _track = PlayerRig.FromBbmodel(BbmodelLoader.Load(Path.Combine(folder, "track_piece.bbmodel"), [PiecePart]));
        _cart = PlayerRig.FromBbmodel(BbmodelLoader.Load(Path.Combine(folder, "minecart.bbmodel"),
            [BodyPart, WheelsPart, ChestPart]));
    }

    internal static void Reset()
    {
        _track = null;
        _cart = null;
    }

    private static InvalidOperationException NotLoaded() => new("The railway models are not loaded.");
}
