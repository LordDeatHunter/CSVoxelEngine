using System;
using System.Globalization;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.DevStudio;

/// <summary>One editable number: a labeled track the studio draws and hit-tests (<see cref="StudioWidgets.Slider"/>).</summary>
public sealed class DebugSlider
{
    public DebugSlider(string label, float min, float max, int decimals, Func<float> get, Action<float> set)
    {
        Label = label;
        Min = min;
        Max = max;
        Decimals = decimals;
        Get = get;
        Set = set;
    }

    public string Label { get; }
    public float Min { get; }
    public float Max { get; }
    public int Decimals { get; }
    public Func<float> Get { get; }
    public Action<float> Set { get; }

    /// <summary>The whole row: the label and value line and the track under it.</summary>
    public UiRect Row { get; set; }
    public Vector2 TrackCenter { get; set; }
    public Vector2 TrackSize { get; set; }
    public float Value => Get();
    public string Formatted => Value.ToString("F" + Decimals, CultureInfo.InvariantCulture);
}
