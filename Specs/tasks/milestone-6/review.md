# Milestone 6 lead review

Status: implementation present but end-to-end validation incomplete. [Request 01](request-01.md) selects best-effort SDK election and a clear 20-second failure path.

## Implemented slices

- [Connection](../milestone-6-connection/implementation.md): lead-reviewed client return. Two real client ProtocolTimeouts and one injected scored-client failure recovered through visible 20-second UI and verified identity admission. Three peers agreed on round, revision, and 30/0/0 scores. The initiating WSS drop cause remains unknown.
- [Roster](../milestone-6-roster/implementation.md): source and focused checks pass for retained answers, removed live votes/Done, same-phase grace return, irreversible Writing lock, and service-confirmed kick ban. Primary Editor compiled. Live multiplayer validation after this slice remains pending because MPPM clones initially had stale assemblies.
- [Snapshots](../milestone-6-snapshots/implementation.md): complete Writing and Review checkpoint upload/readback passed with the supported five-second Sessions handler. Payloads were 3,789 and 6,939 bytes under the 10,000,000-byte runtime limit; largest sampled confirmed age was 8.75 seconds. Public peer view hid the host draft. Import rejects state older than 15 seconds at host-loss detection. The installed SDK has no public retry hook after a failed periodic upload, so a stale checkpoint must cause a visible recovery failure.

## Host migration gate

[Task 4 validation](../milestone-6-migration/validation.md) proved explicit host assignment with three MCP peers: successor `Apply` preceded fresh NGO server start; both clients reconnected and received `epoch=2 phase=Writing` on the same room code. Production code now presents a 20-second host-wait/failure state, imports a fresh checkpoint after SDK authority transfer, rebinds verified identities, and supports voluntary transfer with a confirmed final checkpoint. A live voluntary transfer restored epoch 2 and later returned the former host to Entry. The third peer dropped before transfer, so complete Writing/Review gameplay and score equality across survivors remain unverified. Stopping only the host NGO transport did not cause Sessions election inside 20 seconds while its Lobby heartbeat remained alive; the production failure path was observed. This is not a whole-process crash test.

## Integration decision

The user selected best-effort SDK election with a clear 20-second failure outcome. The UI integration task found existing screens sufficient and observed real reconnect UI and restored Waiting identities, but Relay drops during Ready/Start prevented Writing, Review, and scoring. A later storage correction reduced readback pressure and passed a small two-peer checkpoint observation with no rate limit, followed by deterministic receipt checks; the full voluntary flow was not rerun after that correction. The SDK still has no public retry after a failed periodic upload. Do not call the milestone fully validated until a stable light run reaches Writing/Review continuation and matching scores. No desktop UI control or build was used.
