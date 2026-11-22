namespace VoxelEngine.UI.Codex;

/// <summary>One held item the codex can study: what it is, how many are held and how many a study spends.</summary>
/// <param name="Id">The item or block id.</param>
/// <param name="Have">How many the inventory holds.</param>
/// <param name="Need">How many one study spends (<see cref="Magic.CodexStudy.CountNeeded"/>).</param>
public readonly record struct CodexRow(ushort Id, int Have, int Need)
{
    /// <summary>Whether enough is held to study it now.</summary>
    public bool Ready => Have >= Need;
}
