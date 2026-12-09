# Request 08: rooms, disconnects, and host recovery

- Public rooms remain visible during play, with Ongoing state and current round displayed.
- Kick removes the player immediately, including current answers, votes, and other participation state. Recompute affected current-round decisions and scores. Earlier chat messages remain visible.
- On non-host disconnect, only that client sees a reconnect countdown. The server match clock continues, so a client returning five seconds after seeing 50 seconds remaining resumes at about 45 seconds.
- After a short grace period, an absent client is treated like a kicked player. The user's initial 10-second estimate is provisional and they requested research.
- On host disconnect, all clients see a waiting-for-host countdown and game time pauses. If the host does not return by grace expiry, the longest-present connected player becomes host. Restore the paused match and continue.
- Late joiners may chat. Host settings should include whether vulgar words are allowed. Kicked players' previous chat messages remain visible.

Research: Unity's [session migration documentation](https://docs.unity.com/en-us/mps-sdk/session-host-migration) distinguishes host election from data migration and says the default migration handler is for Netcode for Entities; NGO needs a compatible Distributed Authority design or a custom state-transfer strategy. [Relay documentation](https://docs.unity.com/ugs/en-us/manual/relay/manual/disconnection) says Relay does not itself migrate a departed host. Unity Transport exposes separate connection, heartbeat, and disconnect timeouts; these are distinct from the gameplay grace window. A 20-second grace after confirmed disconnect is a provisional engineering recommendation for Android network switching, to be tuned with device tests rather than treated as a Unity-prescribed value.
