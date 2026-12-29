using System;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI;
using VoxelEngine.UI.Look;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The main page at <see cref="MainPageLayout"/>: the game's name cast in its frame, the stem with a branch and a plate for
/// each entry, and the metal that runs down it to the entry under the pointer, whose plate lights up. Owns the name's
/// pictures, one for each look. Built by <see cref="MenuRenderer"/>; render thread only.
/// </summary>
internal sealed class MainPageRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly UIRenderer _ui;
    // By age
    private readonly (uint Texture, Vector2 Size)[] _titles;

    internal MainPageRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _titles = [.. UiLooks.All.Select(look =>
        {
            var texture = TextureLoader.LoadFromFile(gl, look.Title, out var width, out var height);
            return (texture, new Vector2(width, height) * Bevel.PixelSize);
        })];
    }

    internal void Draw()
    {
        var screen = _ui.ScreenSize;
        DrawStem(screen);
        DrawMetal(screen);

        // Over the stem, whose top end it hides
        var title = MainPageLayout.Title(screen);
        _ui.Bevel.Panel(title);
        var (name, size) = _titles[(int)Look.Age];
        _ui.DrawTexture(title.Center, size, name);

        for (var i = 0; i < MainPageLayout.Count; i++)
            DrawEntry(i, MainPageLayout.Plate(screen, i));
    }

    private void DrawStem(Vector2 screen)
    {
        var skin = _ui.Bevel.Skin;
        for (var i = 0; i < MainPageLayout.Count; i++)
            skin.Draw(MainPageLayout.Branch(screen, i), SkinSheet.Branch);
        skin.Draw(MainPageLayout.Stem(screen), SkinSheet.Stem);
        for (var i = 0; i < MainPageLayout.Count; i++)
            skin.Draw(MainPageLayout.Joint(screen, i), SkinSheet.Joint);
    }

    // Every entry eases on its own, so the metal draws back from one while it runs to the next
    private void DrawMetal(Vector2 screen)
    {
        var skin = _ui.Bevel.Skin;
        var longest = default(UiRect);
        for (var i = 0; i < MainPageLayout.Count; i++)
        {
            var plate = MainPageLayout.Plate(screen, i);
            var share = _ui.Bevel.HoverEase(MainPageLayout.Branch(screen, i), _ui.IsHovered(plate.Center, plate.Size),
                UiConfig.MenuPourSeconds);
            var (stem, branch) = MainPageLayout.Pour(screen, i, share);
            if (stem.Size.Y > longest.Size.Y) longest = stem;
            skin.Draw(branch, SkinSheet.BranchMetal);
        }
        skin.Draw(longest, SkinSheet.StemMetal);
    }

    private void DrawEntry(int entry, UiRect plate)
    {
        var (face, lit) = _ui.Bevel.EntryPlate(plate);
        var icon = HeaderIcons.IdOf(HeaderIcons.Entries[entry]);
        if (icon != 0)
            _ui.DrawIdIcon(new Vector2(face.Left + MainPageLayout.IconInset, face.Center.Y), MainPageLayout.IconSize(entry),
                icon, 0f, 0f);

        using var _ = _ui.UseFont(UiFont.Display);
        // Ink on the lit plate throws no shadow
        _ui.TextShadowed = lit < 0.5f;
        _ui.DrawTextCenteredY(MainMenuLayout.Labels.Main[entry], face.Left + MainPageLayout.LabelInset, face.Center.Y,
            _ui.CapHeightScale(MainPageLayout.LabelHeight(entry)), Rgba.Lerp(Paint, PlateInk, lit));
        _ui.TextShadowed = true;
    }

    public void Dispose()
    {
        foreach (var (texture, _) in _titles) _gl.DeleteTexture(texture);
    }
}
