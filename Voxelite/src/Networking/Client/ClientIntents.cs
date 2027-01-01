using System;

namespace VoxelEngine.Networking.Client;

/// <summary>
/// What a multiplayer client's world reports to whoever sends it on: the cells its own actions predicted and the actions the
/// server has to replay. Nothing listens in singleplayer or on a server. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class ClientIntents
{
    /// <summary>
    /// Raised on a multiplayer client for every cell its own action just changed locally (id 0 for
    /// a removal), with the id and state the cell now holds: the prediction the intent raised right
    /// after it (<see cref="IntentRaised"/>) will be judged on, so the client can tell the server's
    /// answer to it from an older message (<see cref="ClientPrediction"/>). Null in singleplayer
    /// and on the server.
    /// </summary>
    public Action<int, int, int, ushort, byte>? BlockEdited { get; set; }

    /// <summary>
    /// Raised on a multiplayer client for every action the server has to replay: a mining start or
    /// completion, a placement, a claimed right-click, a throw, a landed attack. The client applied
    /// the action locally as a prediction first (its changed cells were reported through
    /// <see cref="BlockEdited"/> just before); the server answers with what really happened. Null
    /// in singleplayer and on the server.
    /// </summary>
    public Action<WorldIntent>? IntentRaised { get; set; }

    /// <summary>Hands an intent to a connected client's sender; nothing in singleplayer or on a server.</summary>
    internal void RaiseIntent(in WorldIntent intent) => IntentRaised?.Invoke(intent);
}
