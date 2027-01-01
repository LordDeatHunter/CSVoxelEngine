namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// Where an abandoned outpost leads, rolled from its hash (<see cref="OutpostSite.Lead"/>): a gallery opening into a
/// railway station, an underground waystone in its hall, or nothing more. What it really holds is
/// <see cref="RailTunnels.RailNodes.LeadOf"/>: a station roll whose station can reach no neighbor holds a waystone.
/// </summary>
public enum OutpostLead : byte
{
    /// <summary>Nothing past its galleries.</summary>
    None = 0,

    /// <summary>A gallery opening into a railway station.</summary>
    Station = 1,

    /// <summary>An underground waystone in its hall.</summary>
    Waystone = 2,
}
