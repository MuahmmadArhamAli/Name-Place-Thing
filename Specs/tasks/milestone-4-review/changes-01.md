# Review correction 01: keep service identity server-only

The current `ReviewAnswerSnapshot` publishes `AuthorIdentity` in the room-wide `LobbySnapshot.Review`. Existing Match snapshots deliberately keep authenticated service identities off the public wire; review should preserve that boundary.

Keep stable author identity in `LockedReviewAnswer` and the server-only `LockedCategoryResult` for scoring and retained departed players. In the public review answer presentation, use a safe display name and/or the existing round client ID for owner/vote controls. A departed author still needs a readable label and must remain excluded from their own vote denominator by the server's private identity mapping. Do not derive scoring identity from a display name or NGO ID. Adjust serialization and focused checks to verify no service identity is sent in the public review snapshot and own-answer voting remains blocked.
