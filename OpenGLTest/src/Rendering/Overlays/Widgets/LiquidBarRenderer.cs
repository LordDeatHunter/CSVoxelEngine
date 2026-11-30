using System.Numerics;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Rendering.Overlays.Widgets;

/// <summary>
/// Draws a HUD liquid bar (<see cref="LiquidBar"/>, mana and stamina), track and fill in one quad of the ui
/// program with <c>uLiquid</c> on (its uniforms packed by <see cref="LiquidBar.For"/>), which it then turns back
/// off so no later rect, icon or text sees it. Built by <see cref="UIRenderer"/>. Render thread only.
/// </summary>
internal sealed class LiquidBarRenderer
{
    private readonly UIRenderer _ui;
    private readonly int _locLiquid;
    private readonly int _locBox;
    private readonly int _locDeep;
    private readonly int _locBright;
    private readonly int _locTrack;
    private readonly int _locFlow;
    private readonly int _locShape;
    private readonly int _locMotes;

    internal LiquidBarRenderer(UIRenderer ui)
    {
        _ui = ui;
        var shader = ui.UiShader;
        _locLiquid = shader.GetUniformLocation("uLiquid");
        _locBox = shader.GetUniformLocation("uLiquidBox");
        _locDeep = shader.GetUniformLocation("uLiquidDeep");
        _locBright = shader.GetUniformLocation("uLiquidBright");
        _locTrack = shader.GetUniformLocation("uLiquidTrack");
        _locFlow = shader.GetUniformLocation("uLiquidFlow");
        _locShape = shader.GetUniformLocation("uLiquidShape");
        _locMotes = shader.GetUniformLocation("uLiquidMotes");
    }

    /// <summary>The bar of the size in <paramref name="inputs"/>, centered on <paramref name="center"/>.</summary>
    internal void Draw(Vector2 center, in LiquidBar.Inputs inputs)
    {
        var shader = _ui.UiShader;
        shader.Use();
        shader.SetUniform(_locLiquid, 1);
        shader.SetUniform(_locBox, inputs.Box);
        shader.SetUniform(_locDeep, inputs.Deep);
        shader.SetUniform(_locBright, inputs.Bright);
        shader.SetUniform(_locTrack, inputs.Track);
        shader.SetUniform(_locFlow, inputs.Flow);
        shader.SetUniform(_locShape, inputs.Shape);
        shader.SetUniform(_locMotes, inputs.Motes);
        _ui.DrawMesh(_ui.UnitSquare, UIRenderer.RectTransform(center, new Vector2(inputs.Box.X, inputs.Box.Y)));
        // Every other ui draw (rects, icons, text, the chrome, the DevStudio) must see the plain path.
        shader.SetUniform(_locLiquid, 0);
    }
}
