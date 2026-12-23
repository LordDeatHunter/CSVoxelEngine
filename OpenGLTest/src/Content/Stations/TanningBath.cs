namespace VoxelEngine.Content.Stations;

/// <summary>
/// One kind of batch a tanning vat tans (<see cref="TanningProfile.Baths"/>): what goes in, what comes out, how much
/// tannin each input spends and how long the bath takes. A vat holds one kind of batch at a time.
/// </summary>
/// <param name="InputId">The item it tans (<c>input</c>: a salted hide).</param>
/// <param name="ResultId">What a tanned input becomes (<c>result</c>: leather).</param>
/// <param name="ResultPerInput">How many of the result one input makes (<c>count</c>).</param>
/// <param name="TanninPerInput">Tannin units one input needs and spends (<c>tannin</c> in a bath, 1 for the vat's own
/// input): a tougher hide soaks up more bark.</param>
/// <param name="Seconds">Seconds a batch takes while it has water and tannin enough (<c>seconds</c>).</param>
public sealed record TanningBath(ushort InputId, ushort ResultId, int ResultPerInput, int TanninPerInput, float Seconds);
