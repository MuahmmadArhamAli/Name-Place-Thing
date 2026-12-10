# Correction 01: remove round participant only after successful kick

During review of `MatchSystem.KickRpc`, the new writing code removes a target from the active round before Session confirms removal. If service removal fails, `CompleteKick(clientId, false)` clears the pending kick but does not restore Done, vote, or participant eligibility. This can change the vote threshold and lock writing while the player remains in the room.

Keep the target in the round participant set until kick removal succeeds. While a kick is pending, reject that sender's new writing commands via the existing pending-kick gate. On successful removal, remove their live round state exactly once; on failure, leave the prior round state and vote denominator intact. Preserve their accepted answers for review. Check both success and failure paths, including a vote near its threshold. Record the correction in the main task spec and report focused verification.
