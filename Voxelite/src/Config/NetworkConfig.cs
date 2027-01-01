namespace VoxelEngine.Config;

/// <summary>
/// Multiplayer tuning: send cadences, the server's movement, edit and intent rules, socket
/// timeouts, far-LOD streaming and the creative default.
/// </summary>
public static class NetworkConfig
{
    // --- Multiplayer networking (NetProtocol, GameServer, NetworkClient) ---
    // The server broadcasts the player list on this cadence; clients send their own state at the
    // state cadence. The day clock syncs once a second, which is far below a visible sun step.
    public const double NetPlayerListSeconds = 0.1;
    public const double NetPlayerStateSeconds = 0.05;
    public const double NetTimeSyncSeconds = 1.0;
    // A client's clock works off this share of its error a second, and is set outright past this many seconds of it.
    public const double NetClockFollowRate = 1.0;
    public const double NetClockSetSeconds = 1.0;
    // How often the server broadcasts the live mobs and drops.
    public const double NetEntitySyncSeconds = 0.1;
    // A client's mob mirror between snapshots (Mob.SmoothMirror): the server's position is carried on along its
    // velocity for at most this long (a little past one snapshot gap, so a late one does not stop the mob dead)...
    public const float NetMirrorExtrapolateSeconds = 0.25f;
    // ...and the drawn position eases toward that point at this rate per second, the facing at the turn rate;
    // a mirror further off than the snap distance (a teleport) jumps there.
    public const float NetMirrorSmoothRate = 10f;
    public const float NetMirrorTurnRate = 10f;
    public const float NetMirrorSnapBlocks = 6f;
    // The most world sounds the server queues between two sound broadcasts (one per pump), and the
    // most one SoundEvents frame may carry; a louder burst drops the rest.
    public const int NetSoundEventsPerBroadcast = 128;
    // The most spell effects the server queues between two broadcasts (one per pump), and the most one
    // SpellFx frame may carry; a busier pump drops the rest.
    public const int NetSpellFxPerBroadcast = 256;
    // How near a player must be to where a spell effect starts (or a line ends) to be sent it, in blocks.
    public const float NetSpellFxRangeBlocks = 96f;
    // The most drop pickups the server queues between two broadcasts (one per pump), and the most one PickupFx
    // frame may carry; a busier pump drops the rest (they are only sparkles and sounds).
    public const int NetPickupFxPerBroadcast = 64;
    // The most blasts the server queues between two broadcasts (one per pump), and the most one Blasts frame may carry; the
    // rest are not seen or heard (what they did still is).
    public const int NetBlastsPerBroadcast = 32;
    // How near a player must be to a collected drop to be sent its sparkle, in blocks: past this it is a speck.
    public const float NetPickupFxRangeBlocks = 48f;
    // The largest speed the server accepts from a client (blocks/s) before clamping a state toward
    // it. Sprint flight moves PlayerPhysics.BaseSpeed * FlyBoostMultiplier = 8 * 10 = 80 b/s
    // horizontally and the same 80 b/s vertically (Space/Ctrl reuse the move speed), so the
    // flight diagonal is 80 * sqrt(2) ~ 113 b/s; 130 leaves slack for frame jitter.
    public const float NetMaxMoveBlocksPerSecond = 130f;
    // How far below a connected player's feet the server probes for ground (PlayerBodyProbe): a
    // body whose box lowered by this much collides is standing. It must exceed any clearance the
    // client's physics leaves under a landed body: BodyCollision moves in BoxSweep.StepSize (0.05)
    // steps and stops before the first colliding one, so a landing rests less than 0.05 above the
    // block top (StepClearance adds only 0.001 to a step-up), and gravity then settles it closer.
    public const float NetGroundProbeBlocks = 0.15f;
    // The movement rubberband (MovementRules), on top of the speed clamp above. The fastest a
    // state may climb without the flight flag, in blocks/s: a jump leaves the ground at
    // PlayerPhysics.JumpSpeed (11), and swimming up, the swim exit boost and a mob's knockback
    // lift are all slower, so only flight or a cheat climbs faster.
    public const float NetMaxRiseBlocksPerSecond = 16f;
    // Climb allowed in one state on top of that rate: a sprint auto-step of a whole block
    // (PlayerPhysics' SprintStepHeight) can land inside a single 50 ms state, plus jitter.
    public const float NetRiseSlackBlocks = 1.5f;
    // How long a player without the flight flag may stay airborne without sinking before the
    // server rubberbands it: longer than a full jump's climb and apex (about a third of a second
    // rising), so only a hover trips it.
    public const double NetHoverGraceSeconds = 1.0;
    // A client that has sent no accepted state for this long (it froze, stalled or stopped reporting) no longer holds its
    // body up: the server's own gravity drops it (StaleStateGravity) and corrects the client where it lands.
    public const double NetStaleStateFallSeconds = 0.5;
    // A platform mob (MobPlatforms.Supports) holds a reported body whose feet are within NetPlatformReachBlocks of
    // its top and whose footprint is over it with NetPlatformSlackBlocks to spare: the client stood on the mob
    // where its own mirror showed it, a snapshot or two behind the server's.
    public const float NetPlatformReachBlocks = 1.5f;
    public const float NetPlatformSlackBlocks = 1f;
    // Jitter allowed on top of the jump apexes one airtime may rise (MovementRules.AirRiseBudget):
    // the states around a landing and the client's frame-sized physics steps overshoot a little.
    public const float NetAirRiseSlackBlocks = 0.5f;
    // How long a queued knockback lift widens a player's airtime rise budget: long enough for the
    // status to reach the client and the lift to play out.
    public const double NetLiftCreditSeconds = 1.5;
    // A slowed player (a status effect's moveFactor below 1, MovementRules.SlowedWithinBudget) may cover, horizontally,
    // its fastest legal ground pace (a sprint, times its gear's and the effect's factors) plus, in water, a current's push
    // and this much slack a second, plus a burst it saves up to NetSlowedBurstBlocks for a dodge's slide (12 b/s falling to
    // 4 over 0.55 s, about 4.4 blocks) and the shove of a knockback (NetKnockbackBurstSeconds of its speed).
    public const float NetSlowedSlackBlocksPerSecond = 1f;
    public const float NetSlowedBurstBlocks = 6f;
    public const float NetKnockbackBurstSeconds = 0.5f;
    // A state arriving more than this long after the previous one (a lag spike) is judged only by
    // the speed clamp and the collision test: the rise and hover rules need a short, honest gap.
    public const double NetMaxJudgedStateGapSeconds = 0.5;
    // How far from the player's eye a client may edit a block: the client's own raycast reach,
    // one block of cell-center slack, and one state interval of movement, since the eye the server
    // judges from can lag the eye that aimed the edit by up to one PlayerState.
    public const float NetMaxEditReachBlocks =
        World.InteractionReach + 1f + (float)(NetMaxMoveBlocksPerSecond * NetPlayerStateSeconds);
    // How far the eye a world intent claims may sit from the player's last accepted position: the
    // eye that aimed the action can run ahead of the server's copy by one state interval of
    // movement, plus the same slack a clamped move gets (NetValidation.AllowedDistance).
    public const float NetMaxIntentEyeDriftBlocks =
        (float)(NetMaxMoveBlocksPerSecond * NetPlayerStateSeconds) + 2f;
    // Edits (break completions, placements, right-click uses, throws) one player may make per
    // second, and how many may come in a burst above that before the server refuses them.
    public const float NetEditIntentsPerSecond = 20f;
    public const float NetEditIntentBurst = 20f;
    // Seconds by which a break completion may beat the server's own count of its hits: the start
    // can reach the server later than the completion, relative to when the client sent them.
    public const double NetBreakSlackSeconds = 0.1;
    // How much longer a server keeps a mined block's damage than its clients do (BlockWear), so a client never counts on
    // from damage the server has already forgotten.
    public const float NetBlockWearGraceSeconds = 1f;
    // How long the others keep seeing a player swing at a block it mines with no completion or abort heard: the
    // break's own time capped at the cap (a refused tool never completes), plus the grace.
    public const double NetBreakSwingCapSeconds = 30.0;
    public const double NetBreakSwingGraceSeconds = 1.0;
    // The same forgiveness for the pace between two attacks.
    public const double NetAttackSlackSeconds = 0.1;
    /// <summary>
    /// The network jitter in seconds the server forgives on a player's cast cooldown
    /// (<see cref="SpellConfig.CastCooldownSeconds"/>; a first guess).
    /// </summary>
    public const double NetCastSlackSeconds = 0.1;

    // A dead client sends a Respawn intent as soon as the server's status says it died, then again
    // this often while the status still reads dead (an earlier one refused, or lost to a race).
    public const double NetRespawnRetrySeconds = 1.0;
    // How long one blocking write (a slice of a frame, NetFraming.WriteFrame) may take before the connection is treated
    // as dead (NetworkStream.WriteTimeout), in milliseconds. The server writes on a thread per connection, a client on
    // its main thread.
    public const int NetSendTimeoutMs = 5000;
    // The streamed world (chunks, columns, far regions) is only queued for a client while fewer bytes than this wait to be
    // written to it, so anything else sent waits behind this much at most, plus the socket's own send buffer. A chunk or
    // column packed later on the writer thread counts as NetPackedFrameBytes.
    public const int NetBulkQueueBytes = 64 * 1024;
    public const int NetSendBufferBytes = 64 * 1024;
    public const int NetPackedFrameBytes = 2048;
    // Chunk and column requests the server holds for one client; one past it is dropped and asked again a second later.
    public const int NetMaxTerrainRequests = 2048;
    // How long a chunk or column sent to a client with a backlog is not sent again, however often it is asked for: the
    // first answer is still in the line.
    public const double NetTerrainRepeatSeconds = 5.0;
    // Chunks a client asks for ahead of their answers.
    public const int NetChunkRequestsInFlight = 256;
    // Station snapshots (every station of the world in one frame, checked every NetEntitySyncSeconds): an unchanged one is
    // repeated this often, and changing ones take at most this many bytes a second of a client's connection.
    public const double NetStationRefreshSeconds = 1.0;
    public const double NetStationBytesPerSecond = 64 * 1024;
    // How many sent chunks the server remembers for a client before it forgets the far ones, and how far (in chunks, from
    // the newest one sent) counts as far: three load radii, where a client can hold nothing past two.
    public const int NetHeldChunksTrim = 32_768;
    public const int NetHeldChunksReach = StreamingConfig.ChunkRadius * 3;
    // The shortest step a world hosted from the game simulates at (HostTickPacer), however fast the game draws...
    public const double HostTickSeconds = 1.0 / 60.0;
    // ...and how much shorter than it a frame still counts as a full step, so vsync or limiter jitter around 60 fps
    // never skips one frame and doubles the next.
    public const double HostTickSlackSeconds = 0.001;
    // How long a stopping server waits for a client's last frames (the kick, the final saves), in milliseconds.
    public const int NetLastFramesMs = 500;
    // A connection (said hello or not) that sent nothing for this long is dropped. Clients send a
    // KeepAlive every NetKeepAliveSeconds and their PlayerState at 20 Hz, so this only fires for a
    // dead or stalled peer.
    public const double NetIdleTimeoutSeconds = 30.0;
    // Far-LOD region requests a client keeps outstanding at once, and how long before an
    // unanswered one is asked again (TCP is reliable: the resend only covers a server that
    // dropped the request, e.g. because its asker disconnected meanwhile).
    public const int NetLodInFlightMax = 64;
    public const double NetLodResendSeconds = 15.0;
    // How long a shutdown signal (SIGTERM, SIGHUP, process exit) waits for the server's main loop
    // to save the world before the handler gives up and lets the process end.
    public const double ServerShutdownWaitSeconds = 30.0;
    // How long a connect attempt may hang before the client gives up and returns to the menu.
    public const double NetConnectTimeoutSeconds = 10.0;
    // Sent roughly this often so an idle connection is not mistaken for a dead one.
    public const double NetKeepAliveSeconds = 5.0;
    // Largest squash/distance a remote player model is drawn from before it is culled.
    public const float NetRemotePlayerReachBlocks = 4000f;

    /// <summary>The longest a remote player's mining swings go on without the break's end arriving (a lost end, a player
    /// who left view mid-break), seconds.</summary>
    public const float NetRemoteMineMaxSeconds = 30f;

    /// <summary>How long a remote player's bandage, wound to its end, holds its last pull for the server's word that
    /// the heal took effect before it is taken as given up, seconds: the slack for the wire's delay.</summary>
    public const float NetRemoteUseLandSeconds = 0.6f;
}
