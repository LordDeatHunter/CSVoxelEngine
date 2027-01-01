namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// Staff component: the spell slot one staff instance has selected, the one a cast uses. The default is slot 0.
/// The circles bound in the slots are the <see cref="Magic.Arcana.StaffCirclesComponent"/> beside it.
/// </summary>
/// <param name="Selected">The selected slot.</param>
public readonly record struct StaffComponent(int Selected);
